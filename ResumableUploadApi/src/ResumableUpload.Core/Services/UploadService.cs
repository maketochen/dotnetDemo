using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

// ============================================================================
// 第 4 站 · ★ 核心业务层（整个项目最重要的文件，慢慢读）
// ============================================================================
// 五个公开方法 = 断点续传的五个动作，按上传流程顺序排列：
//   ① InitAsync          建会话 / 命中秒传 / 按哈希找回旧会话（崩溃后继续传）
//   ② UploadChunkAsync   收一片，先落盘再记账，重复传同一片不会重复计数
//   ③ GetStatusAsync     返回 uploadedChunks / missingChunks / progress —— 这就是"断点"
//   ④ CompleteAsync      校验齐全 → 合并 → 哈希校验 → 清理分片（有跨进程互斥锁）
//   ⑤ AbortAsync         取消并清理
// 三个贯穿全文的设计思想，看到相关注释别跳过：
//   · 无实例状态：进度全在 Store 里 → 任意副本都能续传（微服务的根本）
//   · 幂等：重复调 init/complete/chunk 都安全 → 网络重试不会搞坏数据
//   · 先落盘后记账 + 原子 Move：任何时刻都不会把"半截数据"当成完成
// 往下一站：Stores/UploadSessionStore.cs 和 ChunkStore.cs（数据到底存哪）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 断点续传的核心业务层。
/// 设计要点：本类不持有任何"某次上传进行到哪"的实例状态——状态全部在 IUploadSessionStore / IChunkStore 里。
/// 因此 API 可以多副本水平扩展，请求打到任意实例都能续传（自检里有双实例验证）。
/// </summary>
public sealed class UploadService
{
    private readonly IUploadSessionStore _sessions;
    private readonly IChunkStore _chunks;
    private readonly UploadOptions _options;

    // 进程内串行化"读会话→改会话→存会话"，避免同一实例内并发分片更新丢失。
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _sessionGates = new();

    public UploadService(IUploadSessionStore sessions, IChunkStore chunks, IOptions<UploadOptions> options)
    {
        _sessions = sessions;
        _chunks = chunks;
        _options = options.Value;
    }

    // ---------------- 1. Init ----------------

    public async Task<InitUploadResponse> InitAsync(InitUploadRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FileName))
            throw new BadHttpRequestException("fileName is required");
        if (request.FileSize <= 0)
            throw new BadHttpRequestException("fileSize must be positive");
        if (request.FileSize > _options.MaxFileSize)
            throw new BadHttpRequestException($"fileSize exceeds limit {_options.MaxFileSize}");
        // 必须校验字符而不只是长度：非十六进制的 hash 会在合并后
        // 被 GetDownloadPath 的 NormalizeId 拒绝，导致文件传完却下载不了。
        if (request.FileHash is not null && !IsHexHash(request.FileHash))
            throw new BadHttpRequestException("fileHash must be a 64-char SHA-256 hex string");

        var chunkSize = request.ChunkSize > 0 ? request.ChunkSize : _options.ChunkSize;
        if (chunkSize > _options.MaxChunkSize)
            throw new BadHttpRequestException($"chunkSize exceeds limit {_options.MaxChunkSize}");

        var totalChunks = (int)Math.Ceiling(request.FileSize / (double)chunkSize);
        if (totalChunks > _options.MaxChunks)
            throw new BadHttpRequestException($"too many chunks ({totalChunks} > {_options.MaxChunks})");

        if (!string.IsNullOrEmpty(request.FileHash))
        {
            // 秒传：整个文件的 SHA-256 已存在 → 直接返回既有文件，不创建会话。
            if (_options.InstantUploadEnabled && await _chunks.FinalExistsAsync(request.FileHash, ct))
            {
                return new InitUploadResponse(
                    UploadId: "", ChunkSize: chunkSize, TotalChunks: totalChunks,
                    InstantComplete: true, FileId: request.FileHash,
                    UploadedChunks: Array.Empty<int>());
            }

            // 续传：客户端崩溃/刷新后重新 init，按哈希找回上一次的会话和已传分片。
            var resumable = await _sessions.FindResumableByHashAsync(request.FileHash, ct);
            if (resumable is not null &&
                resumable.ChunkSize == chunkSize && resumable.TotalChunks == totalChunks)
            {
                return new InitUploadResponse(
                    resumable.UploadId, resumable.ChunkSize, resumable.TotalChunks,
                    InstantComplete: false, FileId: null,
                    UploadedChunks: resumable.UploadedChunks.OrderBy(i => i).ToArray());
            }
        }

        var session = new UploadSession
        {
            UploadId = Guid.NewGuid().ToString("N"),
            FileName = request.FileName,
            FileSize = request.FileSize,
            ChunkSize = chunkSize,
            TotalChunks = totalChunks,
            FileHash = request.FileHash ?? "",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        await _sessions.SaveAsync(session, ct);

        return new InitUploadResponse(
            session.UploadId, chunkSize, totalChunks,
            InstantComplete: false, FileId: null, UploadedChunks: Array.Empty<int>());
    }

    // ---------------- 2. Upload chunk ----------------

    public async Task<ChunkUploadResponse> UploadChunkAsync(string uploadId, int index, Stream body,
        CancellationToken ct = default)
    {
        uploadId = NormalizeId(uploadId);
        if (index < 0) throw new BadHttpRequestException("index must be non-negative");

        var session = await RequireSessionAsync(uploadId, ct);
        if (session.State != UploadState.Uploading)
            throw new BadHttpRequestException($"session state is {session.State}, not accepting chunks");
        if (index >= session.TotalChunks)
            throw new BadHttpRequestException($"index {index} out of range (total={session.TotalChunks})");

        var expected = Math.Min(session.ChunkSize, session.FileSize - (long)index * session.ChunkSize);

        // 先落盘再记账。写失败不影响会话；记账失败下次重传覆盖同一片即可（幂等）。
        var written = await _chunks.SaveChunkAsync(uploadId, index, body, ct);
        if (written != expected)
            throw new BadHttpRequestException($"chunk {index} size mismatch: expected {expected}, got {written}");

        var gate = _sessionGates.GetOrAdd(uploadId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            session = await RequireSessionAsync(uploadId, ct);
            session.UploadedChunks.Add(index); // HashSet：重复上传同一片不会重复计数
            session.UpdatedAt = DateTimeOffset.UtcNow;
            await _sessions.SaveAsync(session, ct);

            return new ChunkUploadResponse(index, written, session.UploadedChunks.Count, session.TotalChunks);
        }
        finally
        {
            gate.Release();
        }
    }

    // ---------------- 3. Status（断点查询）----------------

    public async Task<UploadStatusResponse> GetStatusAsync(string uploadId, CancellationToken ct = default)
    {
        uploadId = NormalizeId(uploadId);
        var s = await RequireSessionAsync(uploadId, ct);

        var uploaded = s.UploadedChunks.OrderBy(i => i).ToArray();
        var missing = Enumerable.Range(0, s.TotalChunks).Except(s.UploadedChunks).ToArray();
        var progress = s.TotalChunks == 0 ? 0d : Math.Round((double)uploaded.Length / s.TotalChunks, 4);

        return new UploadStatusResponse(
            s.UploadId, s.FileName, s.FileSize, s.ChunkSize, s.TotalChunks,
            uploaded, missing, progress, s.State.ToString(), s.FinalFileId);
    }

    // ---------------- 4. Complete（合并）----------------

    public async Task<CompleteUploadResponse> CompleteAsync(string uploadId, CancellationToken ct = default)
    {
        uploadId = NormalizeId(uploadId);
        var s = await RequireSessionAsync(uploadId, ct);

        // 幂等：已经合并过就直接返回同样结果（客户端重试不会出错）。
        if (s.State == UploadState.Completed) return BuildCompleteResponse(s);

        var missing = Enumerable.Range(0, s.TotalChunks).Except(s.UploadedChunks).ToArray();
        if (missing.Length > 0)
            throw new BadHttpRequestException($"cannot complete: missing chunks [{string.Join(",", missing)}]");

        // 跨进程互斥：FileMode.CreateNew 在多个实例/进程同时完成时只有一个能创建成功。
        // 本地演示用它模拟分布式锁；生产换 Redis 分布式锁（RedLock）即可。
        var lockDir = Path.Combine(_options.StorageRoot, "locks");
        Directory.CreateDirectory(lockDir);
        var lockPath = Path.Combine(lockDir, uploadId + ".lock");
        FileStream? fileLock;
        try
        {
            fileLock = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (IOException)
        {
            throw new InvalidOperationException("another instance is completing this upload, retry shortly");
        }

        try
        {
            s = await RequireSessionAsync(uploadId, ct);
            if (s.State == UploadState.Completed) return BuildCompleteResponse(s);

            var fileId = string.IsNullOrEmpty(s.FileHash) ? s.UploadId : s.FileHash;
            var finalPath = _chunks.GetFinalPath(fileId);

            await _chunks.MergeAsync(uploadId, Enumerable.Range(0, s.TotalChunks), finalPath, ct);

            // 合并后校验完整性：有客户端声明的哈希就比对，没有也算一个返回给客户端。
            var actualHash = await _chunks.ComputeSha256Async(finalPath, ct);
            if (!string.IsNullOrEmpty(s.FileHash) &&
                !actualHash.Equals(s.FileHash, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(finalPath); // 损坏的合并结果不能留出去
                throw new BadHttpRequestException(
                    $"hash mismatch: expected {s.FileHash}, got {actualHash}; merged file discarded");
            }

            await _chunks.DeleteChunksAsync(uploadId, ct);

            s.State = UploadState.Completed;
            s.FinalFileId = fileId;
            s.UpdatedAt = DateTimeOffset.UtcNow;
            await _sessions.SaveAsync(s, ct);

            return BuildCompleteResponse(s, actualHash);
        }
        finally
        {
            await fileLock.DisposeAsync();
            if (File.Exists(lockPath)) File.Delete(lockPath);
        }
    }

    // ---------------- 5. Abort ----------------

    public async Task AbortAsync(string uploadId, CancellationToken ct = default)
    {
        uploadId = NormalizeId(uploadId);
        var s = await RequireSessionAsync(uploadId, ct);
        if (s.State == UploadState.Completed)
            throw new BadHttpRequestException("completed upload cannot be aborted");

        await _chunks.DeleteChunksAsync(uploadId, ct);
        await _sessions.DeleteAsync(uploadId, ct);
    }

    // ---------------- 下载路径 ----------------

    public string GetDownloadPath(string fileId)
    {
        fileId = NormalizeId(fileId);
        return _chunks.GetFinalPath(fileId);
    }

    // ---------------- 内部辅助 ----------------

    private CompleteUploadResponse BuildCompleteResponse(UploadSession s, string? hash = null)
    {
        // 注意用 IsNullOrEmpty 而不是 ??：?? 只在 null 时回退，
        // 但空字符串哈希会让 fileId 变成空，导致幂等重试时下载链接坏掉。
        var fileId = !string.IsNullOrEmpty(s.FinalFileId) ? s.FinalFileId
                   : !string.IsNullOrEmpty(s.FileHash) ? s.FileHash
                   : s.UploadId;
        return new CompleteUploadResponse(
            fileId, s.FileName, s.FileSize,
            !string.IsNullOrEmpty(hash) ? hash : s.FileHash,
            $"/api/files/{fileId}");
    }

    private async Task<UploadSession> RequireSessionAsync(string uploadId, CancellationToken ct)
    {
        var session = await _sessions.GetAsync(uploadId, ct);
        if (session is null) throw new KeyNotFoundException($"upload session '{uploadId}' not found or expired");
        return session;
    }

    /// <summary>ID 只能是 GUID 或 64 位十六进制哈希，并统一成存储用的规范形式，防止路径穿越。</summary>
    private static string NormalizeId(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new BadHttpRequestException("id is required");
        if (Guid.TryParse(id, out var guid)) return guid.ToString("N");
        if (IsHexHash(id)) return id.ToLowerInvariant();
        throw new BadHttpRequestException("invalid id format");
    }

    private static bool IsHexHash(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);
}
