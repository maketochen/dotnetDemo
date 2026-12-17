// ============================================================================
// 第 1 站 · 数据模型
// ============================================================================
// 读项目先认清数据：一个"上传会话"（UploadSession，服务端的记忆）+
// 五个流程步骤的请求/响应 DTO。常量与默认值都在 UploadOptions。
// 记住这条主线：init 建会话 → chunk 收分片 → status 查断点 → complete 合并。
// 往下一站：UploadApp.cs（看这些数据怎么被组装进应用）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>上传服务的配置（Options 模式，绑定 appsettings.json 的 Upload 节）。</summary>
public sealed class UploadOptions
{
    public const string SectionName = "Upload";

    /// <summary>客户端没指定 chunkSize 时使用的默认分片大小（字节）。</summary>
    public long ChunkSize { get; set; } = 5L * 1024 * 1024;

    /// <summary>单片上限，防止客户端声明超大分片打满内存/磁盘。</summary>
    public long MaxChunkSize { get; set; } = 100L * 1024 * 1024;

    /// <summary>单文件最多多少片（对齐 S3 的 10,000 parts 限制）。</summary>
    public int MaxChunks { get; set; } = 10_000;

    /// <summary>单文件总大小上限。</summary>
    public long MaxFileSize { get; set; } = 1L * 1024 * 1024 * 1024 * 1024;

    /// <summary>未完成会话的存活时间，超时后后台任务清理会话与残留分片。</summary>
    public int SessionTtlHours { get; set; } = 24;

    /// <summary>存储根目录。生产环境改成共享卷 / 对象存储挂载点。</summary>
    public string StorageRoot { get; set; } = "./upload-store";

    /// <summary>是否开启秒传（相同 SHA-256 已存在则跳过上传）。</summary>
    public bool InstantUploadEnabled { get; set; } = true;
}

/// <summary>
/// 一次上传会话的状态。这是断点续传的"服务端记忆"：
/// 记录文件元信息 + 哪些分片已经确认收到。
/// </summary>
public sealed class UploadSession
{
    public string UploadId { get; set; } = "";
    public string FileName { get; set; } = "";
    public long FileSize { get; set; }
    public long ChunkSize { get; set; }
    public int TotalChunks { get; set; }

    /// <summary>整个文件的 SHA-256（十六进制），用于秒传与合并后完整性校验。</summary>
    public string FileHash { get; set; } = "";

    /// <summary>已确认收到的分片序号（0-based）。</summary>
    public HashSet<int> UploadedChunks { get; set; } = new();

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public UploadState State { get; set; } = UploadState.Uploading;
    public string? FinalFileId { get; set; }
}

public enum UploadState
{
    Uploading,
    Completed,
    Aborted
}

// ---------------- DTO ----------------

/// <summary>第一步：声明我要传一个什么文件。</summary>
public sealed record InitUploadRequest(
    string FileName,
    long FileSize,
    long ChunkSize,
    string? FileHash);

/// <summary>init 的响应：拿到 uploadId；若命中秒传则 instantComplete=true。</summary>
public sealed record InitUploadResponse(
    string UploadId,
    long ChunkSize,
    int TotalChunks,
    bool InstantComplete,
    string? FileId,
    IReadOnlyList<int> UploadedChunks);

/// <summary>单片上传完成后的进度回执。</summary>
public sealed record ChunkUploadResponse(
    int Index,
    long Received,
    int UploadedCount,
    int TotalChunks);

/// <summary>断点查询：客户端据此只补传 missingChunks。</summary>
public sealed record UploadStatusResponse(
    string UploadId,
    string FileName,
    long FileSize,
    long ChunkSize,
    int TotalChunks,
    IReadOnlyList<int> UploadedChunks,
    IReadOnlyList<int> MissingChunks,
    double Progress,
    string State,
    string? FileId);

/// <summary>合并完成后的结果。</summary>
public sealed record CompleteUploadResponse(
    string FileId,
    string FileName,
    long FileSize,
    string Hash,
    string DownloadUrl);
