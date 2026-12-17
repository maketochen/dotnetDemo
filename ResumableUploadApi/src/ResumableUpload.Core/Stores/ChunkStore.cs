using System.Security.Cryptography;
using Microsoft.Extensions.Options;

// ============================================================================
// 第 5 站（续）· 分片字节存储（微服务可替换点 ②）
// ============================================================================
// 存的是"文件内容的字节"——每片一个 .part 文件，合并后一个最终文件。
// 和上一站 SessionStore 的区别：这里管字节，那里管进度。
// 生产可换 S3 Multipart Upload / MinIO / Azure Blob，上层完全不感知。
// 三处"完整落盘"的写法贯穿全文件：写分片、合并、失败清理——
// 目的都是不让半截文件冒充成成品。
// 往下一站：ExpiredSessionCleaner.cs（传了一半不传了的会话怎么回收）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 分片字节的存储抽象。
/// 本地文件版只是默认实现；生产可换成 S3 Multipart Upload / MinIO / Azure Blob 的实现，
/// 上层 UploadService 完全不感知存的是文件还是对象。
/// </summary>
public interface IChunkStore
{
    /// <summary>把请求体流式写入第 index 片，返回实际写入字节数。</summary>
    Task<long> SaveChunkAsync(string uploadId, int index, Stream body, CancellationToken ct = default);

    /// <summary>合并后最终文件的路径（本地实现），或对象键的抽象。</summary>
    string GetFinalPath(string fileId);

    Task<bool> FinalExistsAsync(string fileId, CancellationToken ct = default);

    /// <summary>按分片序号顺序合并成最终文件。</summary>
    Task MergeAsync(string uploadId, IEnumerable<int> orderedIndices, string targetPath, CancellationToken ct = default);

    Task<string> ComputeSha256Async(string path, CancellationToken ct = default);

    Task DeleteChunksAsync(string uploadId, CancellationToken ct = default);
}

public sealed class LocalChunkStore : IChunkStore
{
    private readonly string _chunksRoot;
    private readonly string _filesRoot;

    public LocalChunkStore(IOptions<UploadOptions> options)
    {
        var root = options.Value.StorageRoot;
        _chunksRoot = Path.Combine(root, "chunks");
        _filesRoot = Path.Combine(root, "files");
        Directory.CreateDirectory(_chunksRoot);
        Directory.CreateDirectory(_filesRoot);
    }

    private string ChunkDir(string uploadId) => Path.Combine(_chunksRoot, uploadId);

    private string ChunkPath(string uploadId, int index) =>
        Path.Combine(ChunkDir(uploadId), $"{index:D5}.part");

    public string GetFinalPath(string fileId) => Path.Combine(_filesRoot, fileId);

    public Task<bool> FinalExistsAsync(string fileId, CancellationToken ct = default) =>
        Task.FromResult(File.Exists(GetFinalPath(fileId)));

    public async Task<long> SaveChunkAsync(string uploadId, int index, Stream body, CancellationToken ct = default)
    {
        Directory.CreateDirectory(ChunkDir(uploadId));
        var target = ChunkPath(uploadId, index);
        var temp = target + ".tmp";

        await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None,
                         bufferSize: 64 * 1024, useAsync: true))
        {
            await body.CopyToAsync(output, ct);
        }

        // 分片本身也要原子落盘：半截文件绝不能被当成"已收到"。
        File.Move(temp, target, overwrite: true);
        return new FileInfo(target).Length;
    }

    public async Task MergeAsync(string uploadId, IEnumerable<int> orderedIndices, string targetPath,
        CancellationToken ct = default)
    {
        var temp = targetPath + ".merging";
        try
        {
            await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None,
                             bufferSize: 64 * 1024, useAsync: true))
            {
                foreach (var index in orderedIndices)
                {
                    ct.ThrowIfCancellationRequested();
                    var chunkPath = ChunkPath(uploadId, index);
                    if (!File.Exists(chunkPath))
                        throw new InvalidOperationException($"chunk {index} is missing on disk");

                    await using var input = new FileStream(chunkPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                        bufferSize: 64 * 1024, useAsync: true);
                    await input.CopyToAsync(output, ct);
                }
                await output.FlushAsync(ct);
            }

            File.Move(temp, targetPath, overwrite: true);
        }
        catch
        {
            // 合并失败不能留下半截文件冒充成品。
            if (File.Exists(temp)) File.Delete(temp);
            throw;
        }
    }

    public async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, useAsync: true);
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public Task DeleteChunksAsync(string uploadId, CancellationToken ct = default)
    {
        var dir = ChunkDir(uploadId);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        return Task.CompletedTask;
    }
}
