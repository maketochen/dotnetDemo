using System.Text.Json;
using Microsoft.Extensions.Options;

// ============================================================================
// 第 5 站 · 会话状态存储（微服务可替换点 ①）
// ============================================================================
// 存的是"上传到哪了"——UploadSession 的 JSON（进度、片数、文件大小、状态）。
// 接口的每个实现必须"跨实例共享"：默认给本地文件版可直接跑，
// 生产换 Redis / 数据库实现，UploadService 一行都不用改。
// 两个值得看的细节：
//   · SaveAsync 用"临时文件 + 原子 Move"，读者永远看不到半个 JSON
//   · FindResumableByHashAsync 按哈希找回旧会话 —— 客户端崩溃重启靠它续传
// 往下一站：ChunkStore.cs（分片字节本身存哪）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 上传会话的持久化抽象。
/// 微服务关键：这个接口的实现必须是"跨实例共享"的——
/// 默认给本地文件版方便直接跑，生产换成 Redis / 数据库版即可，API 层一行不用改。
/// </summary>
public interface IUploadSessionStore
{
    Task<UploadSession?> GetAsync(string uploadId, CancellationToken ct = default);
    Task SaveAsync(UploadSession session, CancellationToken ct = default);
    Task DeleteAsync(string uploadId, CancellationToken ct = default);
    Task<IReadOnlyList<UploadSession>> ListAsync(CancellationToken ct = default);

    /// <summary>按文件哈希找回未完成的会话——客户端崩溃重启后靠它续传。</summary>
    Task<UploadSession?> FindResumableByHashAsync(string fileHash, CancellationToken ct = default);
}

/// <summary>
/// 本地文件版会话存储：每个会话一个 JSON 文件。
/// 写用"临时文件 + 原子 Move"避免读到半个 JSON；进程内用 SemaphoreSlim 串行化读-改-写。
/// 多个 API 实例指向同一个共享目录时即可共享会话（自检里双实例就是这么验证的）。
/// </summary>
public sealed class FileUploadSessionStore : IUploadSessionStore
{
    private readonly string _sessionsDir;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public FileUploadSessionStore(IOptions<UploadOptions> options)
    {
        _sessionsDir = Path.Combine(options.Value.StorageRoot, "sessions");
        Directory.CreateDirectory(_sessionsDir);
    }

    private string PathOf(string uploadId) => Path.Combine(_sessionsDir, uploadId + ".json");

    public async Task<UploadSession?> GetAsync(string uploadId, CancellationToken ct = default)
    {
        var path = PathOf(uploadId);
        if (!File.Exists(path)) return null;

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 4096, useAsync: true);
        return await JsonSerializer.DeserializeAsync<UploadSession>(stream, JsonOptions, ct);
    }

    public async Task SaveAsync(UploadSession session, CancellationToken ct = default)
    {
        var target = PathOf(session.UploadId);
        var temp = target + ".tmp";

        await _gate.WaitAsync(ct);
        try
        {
            await using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None,
                             bufferSize: 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, session, JsonOptions, ct);
            }

            // 原子替换：任何时刻读者看到的都是完整的旧文件或完整的新文件。
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task DeleteAsync(string uploadId, CancellationToken ct = default)
    {
        var path = PathOf(uploadId);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public async Task<UploadSession?> FindResumableByHashAsync(string fileHash, CancellationToken ct = default)
    {
        UploadSession? best = null;
        foreach (var file in Directory.EnumerateFiles(_sessionsDir, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 4096, useAsync: true);
            var session = await JsonSerializer.DeserializeAsync<UploadSession>(stream, JsonOptions, ct);
            if (session is null || session.State != UploadState.Uploading) continue;
            if (!string.Equals(session.FileHash, fileHash, StringComparison.OrdinalIgnoreCase)) continue;
            if (best is null || session.UpdatedAt > best.UpdatedAt) best = session;
        }
        return best;
    }

    public async Task<IReadOnlyList<UploadSession>> ListAsync(CancellationToken ct = default)
    {
        var result = new List<UploadSession>();
        foreach (var file in Directory.EnumerateFiles(_sessionsDir, "*.json"))
        {
            ct.ThrowIfCancellationRequested();
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 4096, useAsync: true);
            var session = await JsonSerializer.DeserializeAsync<UploadSession>(stream, JsonOptions, ct);
            if (session is not null) result.Add(session);
        }
        return result;
    }
}
