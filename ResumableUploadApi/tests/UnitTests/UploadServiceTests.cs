using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ResumableUploadApi;

// ============================================================================
// 第 8 站 · 单元测试：UploadService（核心业务）
// ============================================================================
// 【测的是谁】第 4 站那个 UploadService，一个方法一个方法地钉死行为。
// 【怎么测】每个测试 new 一个真实 UploadService，配真实文件存储 + 独立临时目录
//   （GUID 命名，Dispose 里删掉）。故意不 mock：分片读写、JSON 序列化、合并
//   这些最容易藏 bug 的细节，mock 掉就测不到了——事实上有两个真 bug 就是
//   补这些测试时抓出来的（hash 只校验长度、幂等返回空 fileId）。
// 【怎么读】测试按业务方法分组，每组对应核心服务的一个公开方法：
//   Init 校验 → 秒传与续传 → UploadChunk → Status → Complete → Abort → 路径安全。
//   每个用例名是"方法_场景_预期"，看名字就知道它守住哪条规则。
//   断言旁的行内注释解释"为什么是这个数"（比如 ceil(10/4)=3）。
// 【配套】另一套端到端测试在 tests/SelfTest，真发 HTTP、真起两个实例。
// ============================================================================

namespace UnitTests;

/// <summary>
/// UploadService 的单元测试。用真实文件存储 + 隔离临时目录，不 mock——
/// 这样连分片读写、JSON 序列化、合并这类容易出 bug 的细节一并测到。
/// </summary>
public sealed class UploadServiceTests : IDisposable
{
    private readonly string _root;
    private readonly UploadOptions _options;
    private readonly UploadService _service;
    private readonly IUploadSessionStore _sessions;
    private readonly IChunkStore _chunks;

    public UploadServiceTests()
    {
        _root = Path.Combine(Directory.GetCurrentDirectory(), ".runtime", "unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _options = new UploadOptions
        {
            StorageRoot = _root,
            ChunkSize = 4,
            MaxChunkSize = 16,
            MaxChunks = 100,
            MaxFileSize = 1000,
            SessionTtlHours = 24,
            InstantUploadEnabled = true
        };
        var opts = Options.Create(_options);
        _sessions = new FileUploadSessionStore(opts);
        _chunks = new LocalChunkStore(opts);
        _service = new UploadService(_sessions, _chunks, opts);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // ---------- 辅助 ----------

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static MemoryStream Stream(byte[] data) => new(data);
    private static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private Task<InitUploadResponse> Init(string name, int size, long chunk = 4, string? hash = null) =>
        _service.InitAsync(new InitUploadRequest(name, size, chunk, hash));

    /// <summary>把 data 按 chunk 大小切成若干片依次上传。</summary>
    private async Task<string> UploadAll(byte[] data, long chunk, string? hash = null)
    {
        var init = await Init("f.bin", data.Length, chunk, hash);
        var count = (int)Math.Ceiling((double)data.Length / chunk);
        for (var i = 0; i < count; i++)
        {
            var offset = (int)(i * chunk);
            var piece = data.Skip(offset).Take((int)Math.Min(chunk, data.Length - offset)).ToArray();
            await _service.UploadChunkAsync(init.UploadId, i, Stream(piece));
        }
        return init.UploadId;
    }

    // ---------- Init 校验 ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    // 意图：文件名为空要拒绝，否则会建出无法定位的会话
    public async Task Init_EmptyFileName_Throws(string name)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init(name, 10));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    // 意图：文件大小必须为正数（0 和负数都非法）
    public async Task Init_NonPositiveFileSize_Throws(int size)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init("f.bin", size));
    }

    [Fact]
    // 意图：超过 MaxFileSize 上限要拒绝，防超大文件打满存储
    public async Task Init_FileSizeOverLimit_Throws()
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init("f.bin", 1001));
    }

    [Fact]
    // 意图：单片大小不能超过 MaxChunkSize 上限
    public async Task Init_ChunkSizeOverLimit_Throws()
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init("f.bin", 100, chunk: 17));
    }

    [Fact]
    // 意图：片数超过 MaxChunks 要拒绝（对齐 S3 的 10000 片上限）
    public async Task Init_TooManyChunks_Throws()
    {
        // 1000 字节 / 1 字节每片 = 1000 片 > MaxChunks(100)
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init("f.bin", 1000, chunk: 1));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    // 意图：hash 必须是 64 位十六进制，不能只查长度——只查长度曾放过非十六进制串，导致传完却下载不了
    public async Task Init_InvalidHash_Throws(string hash)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() => Init("f.bin", 10, hash: hash));
    }

    [Fact]
    // 意图：正常请求拿到 GUID 会话号和正确的片数（ceil(10/4)=3）
    public async Task Init_ValidRequest_ReturnsGuidAndChunkCount()
    {
        var r = await Init("f.bin", 10, chunk: 4);
        Assert.False(r.InstantComplete);
        Assert.Equal(4, r.ChunkSize);
        Assert.Equal(3, r.TotalChunks);          // ceil(10/4) = 3
        Assert.True(Guid.TryParseExact(r.UploadId, "N", out _));
        Assert.Empty(r.UploadedChunks);
    }

    [Fact]
    // 意图：客户端不指定片大小时用配置默认值
    public async Task Init_ZeroChunkSize_UsesDefault()
    {
        var r = await Init("f.bin", 10, chunk: 0);
        Assert.Equal(_options.ChunkSize, r.ChunkSize);
    }

    // ---------- 秒传与续传 ----------

    [Fact]
    // 意图：相同文件已存在 → 秒传，不再创建会话
    public async Task Init_SameHashAfterComplete_InstantComplete()
    {
        var data = Bytes("hello resumable upload");
        var hash = Sha256(data);
        var id = await UploadAll(data, 4, hash);
        await _service.CompleteAsync(id);   // 秒传的前提是最终文件已经存在

        var r = await Init("copy.bin", data.Length, 4, hash);
        Assert.True(r.InstantComplete);
        Assert.Equal(hash, r.FileId);
    }

    [Fact]
    // 意图：传一半重来 → 按 hash 找回原会话和已传片，这才是真正的跨进程断点
    public async Task Init_SameHashWhileUploading_ResumesSameSession()
    {
        var data = Bytes("0123456789");
        var hash = Sha256(data);
        var first = await Init("f.bin", data.Length, 4, hash);
        await _service.UploadChunkAsync(first.UploadId, 0, Stream(Bytes("0123")));
        await _service.UploadChunkAsync(first.UploadId, 1, Stream(Bytes("4567")));

        var again = await Init("f.bin", data.Length, 4, hash);

        Assert.Equal(first.UploadId, again.UploadId);       // 同一个会话
        Assert.False(again.InstantComplete);
        Assert.Equal(new[] { 0, 1 }, again.UploadedChunks); // 已传片被带回
    }

    [Fact]
    // 意图：hash 相同但分片参数变了 → 不能复用，重新建会话
    public async Task Init_SameHashDifferentChunkSize_StartsFresh()
    {
        var data = Bytes("0123456789");
        var hash = Sha256(data);
        var first = await Init("f.bin", data.Length, 4, hash);

        var again = await Init("f.bin", data.Length, 5, hash);
        Assert.NotEqual(first.UploadId, again.UploadId);    // 分片参数不同，不能复用
    }

    // ---------- UploadChunk ----------

    [Fact]
    // 意图：传一片返回进度回执：收到字节数、已传片数、总片数
    public async Task UploadChunk_UpdatesProgress()
    {
        var init = await Init("f.bin", 10);
        var r = await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));
        Assert.Equal(0, r.Index);
        Assert.Equal(4, r.Received);
        Assert.Equal(1, r.UploadedCount);
        Assert.Equal(3, r.TotalChunks);
    }

    [Fact]
    // 意图：最后一片允许小于标准片大小（10 字节分 3 片，末片 2 字节）
    public async Task UploadChunk_LastChunkCanBeSmaller()
    {
        var init = await Init("f.bin", 10);
        var r = await _service.UploadChunkAsync(init.UploadId, 2, Stream(Bytes("ab")));
        Assert.Equal(2, r.Received);
    }

    [Fact]
    // 意图：同一片传两次只记一次（HashSet 去重），网络重试安全
    public async Task UploadChunk_Duplicate_IsIdempotent()
    {
        var init = await Init("f.bin", 10);
        await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));
        var again = await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));
        Assert.Equal(1, again.UploadedCount);   // HashSet 去重
    }

    [Fact]
    // 意图：片大小不符 → 拒绝且不记账：先落盘后记账，尺寸校验失败不写进度
    public async Task UploadChunk_WrongSize_ThrowsAndDoesNotCount()
    {
        var init = await Init("f.bin", 10);
        await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abc"))));  // 期望 4 收到 3

        var status = await _service.GetStatusAsync(init.UploadId);
        Assert.Empty(status.UploadedChunks);    // 尺寸不对不记账
    }

    [Theory]
    [InlineData(-1)]
    // 意图：片序号不能为负
    public async Task UploadChunk_NegativeIndex_Throws(int index)
    {
        var init = await Init("f.bin", 10);
        await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.UploadChunkAsync(init.UploadId, index, Stream(Bytes("abcd"))));
    }

    [Fact]
    // 意图：片序号超出总片数要拒绝
    public async Task UploadChunk_IndexOutOfRange_Throws()
    {
        var init = await Init("f.bin", 10);
        await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.UploadChunkAsync(init.UploadId, 99, Stream(Bytes("abcd"))));
    }

    [Fact]
    // 意图：会话不存在 → KeyNotFound（端点层会映射成 404）
    public async Task UploadChunk_UnknownSession_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.UploadChunkAsync(Guid.NewGuid().ToString("N"), 0, Stream(Bytes("abcd"))));
    }

    [Fact]
    // 意图：合并完成后不能再传片
    public async Task UploadChunk_AfterComplete_Throws()
    {
        var id = await UploadAll(Bytes("abcd"), 4);
        await _service.CompleteAsync(id);
        await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.UploadChunkAsync(id, 0, Stream(Bytes("abcd"))));
    }

    // ---------- Status ----------

    [Fact]
    // 意图：断点查询：已传片 [0,2]、缺失片 [1]、进度 2/3=0.6667 三者都要算对
    public async Task Status_ReportsUploadedMissingAndProgress()
    {
        var init = await Init("f.bin", 10);                       // 3 片
        await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));
        await _service.UploadChunkAsync(init.UploadId, 2, Stream(Bytes("ab")));

        var s = await _service.GetStatusAsync(init.UploadId);

        Assert.Equal(new[] { 0, 2 }, s.UploadedChunks);
        Assert.Equal(new[] { 1 }, s.MissingChunks);
        Assert.Equal(0.6667, s.Progress);
        Assert.Equal("Uploading", s.State);
        Assert.Equal(10, s.FileSize);
    }

    [Fact]
    // 意图：查不存在的会话抛 KeyNotFound
    public async Task Status_UnknownSession_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.GetStatusAsync(Guid.NewGuid().ToString("N")));
    }

    // ---------- Complete ----------

    [Fact]
    // 意图：全片到齐 → 合并结果逐字节等于原文件，且用声明 hash 作为 fileId
    public async Task Complete_AllChunks_MergesAndVerifiesHash()
    {
        var data = Bytes("0123456789");
        var hash = Sha256(data);
        var id = await UploadAll(data, 4, hash);

        var r = await _service.CompleteAsync(id);

        Assert.Equal(hash, r.FileId);
        Assert.Equal(hash, r.Hash);
        Assert.Equal(data.Length, r.FileSize);

        var merged = await File.ReadAllBytesAsync(_chunks.GetFinalPath(hash));
        Assert.Equal(data, merged);
    }

    [Fact]
    // 意图：没声明 hash 时用 uploadId 当文件 ID
    public async Task Complete_WithoutHash_UsesUploadIdAsFileId()
    {
        var id = await UploadAll(Bytes("0123456789"), 4);
        var r = await _service.CompleteAsync(id);
        Assert.Equal(id, r.FileId);
        Assert.True(File.Exists(_chunks.GetFinalPath(id)));
    }

    [Fact]
    // 意图：片不齐不能合并，错误信息要列出缺哪几片
    public async Task Complete_MissingChunks_Throws()
    {
        var init = await Init("f.bin", 10);
        await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));

        var ex = await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.CompleteAsync(init.UploadId));
        Assert.Contains("missing chunks", ex.Message);
        Assert.Contains("1", ex.Message);
        Assert.Contains("2", ex.Message);
    }

    [Fact]
    // 意图：哈希对不上 → 丢弃合并产物，坏文件不外泄
    public async Task Complete_HashMismatch_DiscardsFile()
    {
        var data = Bytes("0123456789");
        var wrongHash = new string('a', 64);
        var id = await UploadAll(data, 4, wrongHash);

        var ex = await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.CompleteAsync(id));
        Assert.Contains("hash mismatch", ex.Message);
        Assert.False(File.Exists(_chunks.GetFinalPath(wrongHash)));  // 坏文件被删掉
    }

    [Fact]
    // 意图：重复 complete 返回同样结果，客户端重试安全
    public async Task Complete_CalledTwice_IsIdempotent()
    {
        var data = Bytes("0123456789");
        var hash = Sha256(data);
        var id = await UploadAll(data, 4, hash);

        var first = await _service.CompleteAsync(id);
        var second = await _service.CompleteAsync(id);

        Assert.Equal(first.FileId, second.FileId);
        Assert.Equal(first.Hash, second.Hash);
    }

    [Fact]
    // 意图：已完成会话重试时 fileId/hash 兜底链要正确——曾因 ?? 不对空串回退导致幂等返回空 fileId
    public async Task Complete_AlreadyCompleted_FallsBackToFileHashThenUploadId()
    {
        // 覆盖 BuildCompleteResponse 的两条 null-coalescing 兜底路径
        var hash = Sha256(Bytes("data"));
        var id1 = Guid.NewGuid().ToString("N");
        await _sessions.SaveAsync(new UploadSession
        {
            UploadId = id1, FileName = "f.bin", FileSize = 4, ChunkSize = 4, TotalChunks = 1,
            FileHash = hash, State = UploadState.Completed,
            UploadedChunks = new HashSet<int> { 0 }
        });
        var r1 = await _service.CompleteAsync(id1);
        Assert.Equal(hash, r1.FileId);   // FinalFileId 空 → 回退到 FileHash
        Assert.Equal(hash, r1.Hash);

        var id2 = Guid.NewGuid().ToString("N");
        await _sessions.SaveAsync(new UploadSession
        {
            UploadId = id2, FileName = "f.bin", FileSize = 4, ChunkSize = 4, TotalChunks = 1,
            FileHash = "", State = UploadState.Completed,
            UploadedChunks = new HashSet<int> { 0 }
        });
        var r2 = await _service.CompleteAsync(id2);
        Assert.Equal(id2, r2.FileId);    // FileHash 也空 → 回退到 UploadId
        Assert.Equal("", r2.Hash);

        // FinalFileId 有值 + 外层传入 hash：两条三元都走第一分支
        var hash3 = Sha256(Bytes("data3"));
        await _sessions.SaveAsync(new UploadSession
        {
            UploadId = id2, FileName = "f.bin", FileSize = 4, ChunkSize = 4, TotalChunks = 1,
            FileHash = hash3, FinalFileId = hash3, State = UploadState.Completed,
            UploadedChunks = new HashSet<int> { 0 }
        });
        // 直接测私有兜底方法，覆盖"全都有值"的分支组合
        var method = typeof(UploadService).GetMethod("BuildCompleteResponse",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var session = (await _sessions.GetAsync(id2))!;
        var r3 = (CompleteUploadResponse)method.Invoke(_service, new object?[] { session, hash3 })!;
        Assert.Equal(hash3, r3.FileId);
        Assert.Equal(hash3, r3.Hash);
    }

    [Fact]
    // 意图：合并成功后分片目录被清掉，不白占磁盘
    public async Task Complete_CleansUpChunkFiles()
    {
        var data = Bytes("0123456789");
        var id = await UploadAll(data, 4);
        await _service.CompleteAsync(id);

        Assert.False(Directory.Exists(Path.Combine(_root, "chunks", id)));
    }

    // ---------- Abort ----------

    [Fact]
    // 意图：取消 → 会话和分片目录都清掉
    public async Task Abort_RemovesSessionAndChunks()
    {
        var init = await Init("f.bin", 10);
        await _service.UploadChunkAsync(init.UploadId, 0, Stream(Bytes("abcd")));

        await _service.AbortAsync(init.UploadId);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.GetStatusAsync(init.UploadId));
        Assert.False(Directory.Exists(Path.Combine(_root, "chunks", init.UploadId)));
    }

    [Fact]
    // 意图：已完成的上传不能取消
    public async Task Abort_CompletedSession_Throws()
    {
        var id = await UploadAll(Bytes("abcd"), 4);
        await _service.CompleteAsync(id);
        await Assert.ThrowsAsync<BadHttpRequestException>(() => _service.AbortAsync(id));
    }

    // ---------- 路径安全 ----------

    [Theory]
    [InlineData("")]
    [InlineData("../evil")]
    [InlineData("not-a-valid-id")]
    // 意图：非法 ID（空、路径穿越、乱写）一律拒绝，防目录穿越攻击
    public async Task InvalidId_Throws(string badId)
    {
        await Assert.ThrowsAsync<BadHttpRequestException>(() =>
            _service.GetStatusAsync(badId));
        Assert.Throws<BadHttpRequestException>(() => _service.GetDownloadPath(badId));
    }

    [Fact]
    // 意图：合法 hash → 拼出 files 目录下的安全路径
    public void GetDownloadPath_ValidHash_ReturnsPathUnderFiles()
    {
        var hash = new string('a', 64);
        var path = _service.GetDownloadPath(hash);
        Assert.Equal(Path.Combine(_root, "files", hash), path);
    }
}
