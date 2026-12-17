using System.Text;
using Microsoft.Extensions.Options;
using ResumableUploadApi;

namespace UnitTests;

/// <summary>两个存储实现的独立单元测试：原子落盘、按哈希找回、合并与清理。</summary>
public sealed class StoreTests : IDisposable
{
    private readonly string _root;
    private readonly UploadOptions _options;
    private readonly FileUploadSessionStore _sessions;
    private readonly LocalChunkStore _chunks;

    public StoreTests()
    {
        _root = Path.Combine(Directory.GetCurrentDirectory(), ".runtime", "store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _options = new UploadOptions { StorageRoot = _root };
        var opts = Options.Create(_options);
        _sessions = new FileUploadSessionStore(opts);
        _chunks = new LocalChunkStore(opts);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static UploadSession NewSession(string id, string hash, UploadState state = UploadState.Uploading) => new()
    {
        UploadId = id,
        FileName = "f.bin",
        FileSize = 10,
        ChunkSize = 4,
        TotalChunks = 3,
        FileHash = hash,
        State = state,
        UploadedChunks = new HashSet<int> { 0 },
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    [Fact]
    // 意图：存进去读出来所有字段无损，验证 JSON 序列化正确
    public async Task SessionStore_SaveThenGet_RoundTripsAllFields()
    {
        var session = NewSession("session1", new string('a', 64));
        await _sessions.SaveAsync(session);

        var got = await _sessions.GetAsync("session1");

        Assert.NotNull(got);
        Assert.Equal(session.UploadId, got.UploadId);
        Assert.Equal(session.FileName, got.FileName);
        Assert.Equal(session.FileSize, got.FileSize);
        Assert.Equal(session.ChunkSize, got.ChunkSize);
        Assert.Equal(session.TotalChunks, got.TotalChunks);
        Assert.Equal(session.FileHash, got.FileHash);
        Assert.Equal(new[] { 0 }, got.UploadedChunks);
    }

    [Fact]
    // 意图：覆盖写后读到最新的（片数变 3），且 .tmp 临时文件被清掉
    public async Task SessionStore_Overwrite_ReadsLatest()
    {
        var session = NewSession("session2", new string('b', 64));
        await _sessions.SaveAsync(session);
        session.UploadedChunks.Add(1);
        session.UploadedChunks.Add(2);
        await _sessions.SaveAsync(session);

        var got = await _sessions.GetAsync("session2");
        Assert.Equal(3, got!.UploadedChunks.Count);
        Assert.False(File.Exists(Path.Combine(_root, "sessions", "session2.json.tmp"))); // 临时文件已清
    }

    [Fact]
    // 意图：不存在的会话返回 null 而不是抛异常，让上层自己决定 404
    public async Task SessionStore_GetMissing_ReturnsNull()
    {
        Assert.Null(await _sessions.GetAsync("nope"));
    }

    [Fact]
    // 意图：删除后读不到
    public async Task SessionStore_Delete_RemovesFile()
    {
        await _sessions.SaveAsync(NewSession("session3", new string('c', 64)));
        await _sessions.DeleteAsync("session3");
        Assert.Null(await _sessions.GetAsync("session3"));
    }

    [Fact]
    // 意图：按 hash 找回时，有多个未完成会话取 UpdatedAt 最新的那个
    public async Task SessionStore_FindByHash_ReturnsNewestUploading()
    {
        var hash = new string('d', 64);
        await _sessions.SaveAsync(NewSession("old", hash));
        var newer = NewSession("new", hash);
        newer.UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(5);
        await _sessions.SaveAsync(newer);

        var found = await _sessions.FindResumableByHashAsync(hash);
        Assert.Equal("new", found!.UploadId);
    }

    [Fact]
    // 意图：已完成的、hash 不同的都要排除——只找回可续传的会话
    public async Task SessionStore_FindByHash_IgnoresCompletedAndDifferentHash()
    {
        var hash = new string('e', 64);
        await _sessions.SaveAsync(NewSession("completed", hash, UploadState.Completed));
        await _sessions.SaveAsync(NewSession("other", new string('f', 64)));

        Assert.Null(await _sessions.FindResumableByHashAsync(hash));
    }

    [Fact]
    // 意图：列出全部会话，后台清理要用
    public async Task SessionStore_List_ReturnsAll()
    {
        await _sessions.SaveAsync(NewSession("s1", new string('1', 64)));
        await _sessions.SaveAsync(NewSession("s2", new string('2', 64)));
        var all = await _sessions.ListAsync();
        Assert.Equal(2, all.Count);
    }

    [Fact]
    // 意图：存一片返回真实字节数，文件名按 5 位序号（00000.part）
    public async Task ChunkStore_SaveChunk_ReturnsByteCount()
    {
        var data = Encoding.UTF8.GetBytes("1234");
        var written = await _chunks.SaveChunkAsync("u1", 0, new MemoryStream(data));
        Assert.Equal(4, written);
        Assert.True(File.Exists(Path.Combine(_root, "chunks", "u1", "00000.part")));
    }

    [Fact]
    // 意图：严格按传入序号顺序拼接：故意乱序传 [1,0]，结果应是 bbbaaa
    public async Task ChunkStore_Merge_ConcatenatesInIndexOrder()
    {
        await _chunks.SaveChunkAsync("u2", 0, new MemoryStream(Encoding.UTF8.GetBytes("aaa")));
        await _chunks.SaveChunkAsync("u2", 1, new MemoryStream(Encoding.UTF8.GetBytes("bbb")));
        var target = _chunks.GetFinalPath("merged");

        await _chunks.MergeAsync("u2", new[] { 1, 0 }, target); // 故意乱序传入，应按给定顺序拼

        Assert.Equal("bbbaaa", await File.ReadAllTextAsync(target));
    }

    [Fact]
    // 意图：缺片时抛异常，且不留 .merging 半成品冒充成品
    public async Task ChunkStore_Merge_MissingChunk_ThrowsAndLeavesNoTemp()
    {
        await _chunks.SaveChunkAsync("u3", 0, new MemoryStream(Encoding.UTF8.GetBytes("aaa")));
        var target = _chunks.GetFinalPath("never");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _chunks.MergeAsync("u3", new[] { 0, 1 }, target));

        Assert.False(File.Exists(target));
        Assert.False(File.Exists(target + ".merging"));
    }

    [Fact]
    // 意图：哈希算法正确（对已知内容算出标准 SHA-256）
    public async Task ChunkStore_ComputeSha256_MatchesKnownValue()
    {
        var path = Path.Combine(_root, "hashme.bin");
        await File.WriteAllTextAsync(path, "abc");
        // SHA-256("abc") 的标准值
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            await _chunks.ComputeSha256Async(path));
    }

    [Fact]
    // 意图：秒传的判断依据：最终文件是否已在磁盘上
    public async Task ChunkStore_FinalExists_ReflectsDisk()
    {
        Assert.False(await _chunks.FinalExistsAsync("gone"));
        await File.WriteAllTextAsync(_chunks.GetFinalPath("here"), "x");
        Assert.True(await _chunks.FinalExistsAsync("here"));
    }

    [Fact]
    // 意图：清理时整个分片目录删掉
    public async Task ChunkStore_DeleteChunks_RemovesDirectory()
    {
        await _chunks.SaveChunkAsync("u4", 0, new MemoryStream(Encoding.UTF8.GetBytes("aaa")));
        await _chunks.DeleteChunksAsync("u4");
        Assert.False(Directory.Exists(Path.Combine(_root, "chunks", "u4")));
    }
}
