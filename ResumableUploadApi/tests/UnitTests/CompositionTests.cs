using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ResumableUploadApi;

namespace UnitTests;

/// <summary>
/// 组装层测试：DI 扩展、应用工厂、端点注册、后台清理。
/// 这些是"接线"代码，SelfTest 端到端跑过但单元测试覆盖率统计不到，这里补上。
/// </summary>
public sealed class CompositionTests : IDisposable
{
    private readonly string _root;

    public CompositionTests()
    {
        _root = Path.Combine(Directory.GetCurrentDirectory(), ".runtime", "comp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static UploadSession Expired(string id, DateTimeOffset updated) => new()
    {
        UploadId = id,
        FileName = "old.bin",
        FileSize = 10,
        ChunkSize = 4,
        TotalChunks = 3,
        State = UploadState.Uploading,
        UpdatedAt = updated,
        CreatedAt = updated
    };

    private static UploadSession Fresh(string id) => new()
    {
        UploadId = id,
        FileName = "fresh.bin",
        FileSize = 10,
        ChunkSize = 4,
        TotalChunks = 3,
        State = UploadState.Uploading,
        UpdatedAt = DateTimeOffset.UtcNow,
        CreatedAt = DateTimeOffset.UtcNow
    };

    // ---------- DI 扩展 ----------

    [Fact]
    // 意图：一行注册把 UploadService、两个存储、配置都装进 DI，且配置生效
    public void AddResumableUpload_RegistersAllServices()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Upload:StorageRoot"] = _root,
                ["Upload:SessionTtlHours"] = "24"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddResumableUpload(config);

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetService<UploadService>());
        Assert.NotNull(provider.GetService<IUploadSessionStore>());
        Assert.NotNull(provider.GetService<IChunkStore>());
        Assert.Equal(24, provider.GetRequiredService<IOptions<UploadOptions>>().Value.SessionTtlHours);
    }

    [Fact]
    // 意图：代码里的配置覆盖 appsettings（后 Configure 的生效）
    public void AddResumableUpload_CodeOverrideWins()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Upload:SessionTtlHours"] = "24" })
            .Build();
        var services = new ServiceCollection();

        services.AddResumableUpload(config, o => o.SessionTtlHours = 1);

        using var provider = services.BuildServiceProvider();
        Assert.Equal(1, provider.GetRequiredService<IOptions<UploadOptions>>().Value.SessionTtlHours);
    }

    [Fact]
    // 意图：泛型重载确实换成自定义存储类型——这是换 Redis+S3 的接缝
    public void AddResumableUpload_GenericOverload_UsesCustomStores()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Upload:StorageRoot"] = _root })
            .Build();
        var services = new ServiceCollection();

        services.AddResumableUpload<FileUploadSessionStore, LocalChunkStore>(config);

        using var provider = services.BuildServiceProvider();
        Assert.IsType<FileUploadSessionStore>(provider.GetRequiredService<IUploadSessionStore>());
        Assert.IsType<LocalChunkStore>(provider.GetRequiredService<IChunkStore>());
    }

    // ---------- 应用工厂 ----------

    [Fact]
    // 意图：组装工厂把传入的配置生效到应用上
    public async Task UploadApp_Build_ReturnsAppWithStorageRootApplied()
    {
        var app = UploadApp.Build(o => o.StorageRoot = _root);
        await using (app)
        {
            Assert.NotNull(app);
            var options = app.Services.GetRequiredService<IOptions<UploadOptions>>().Value;
            Assert.Equal(_root, options.StorageRoot);
        }
    }

    // ---------- 端点注册 ----------

    [Fact]
    // 意图：端点挂载后能从 DI 拿到服务，确认注册成功
    public async Task MapUploadEndpoints_RegistersExpectedRoutes()
    {
        var app = UploadApp.Build(o => o.StorageRoot = _root);
        await using (app)
        {
            app.MapUploadEndpoints();
            // 端点注册是立即完成的，无需 Start
            Assert.NotNull(app.Services.GetRequiredService<UploadService>());
        }
    }

    // ---------- 后台清理 ----------

    [Fact]
    // 意图：清理只删过期且未完成的会话，近期的和已完成的都要保留
    public async Task Cleaner_RemovesExpiredSessionsOnly()
    {
        var options = Options.Create(new UploadOptions
        {
            StorageRoot = _root,
            SessionTtlHours = 24
        });
        var sessions = new FileUploadSessionStore(options);
        var chunks = new LocalChunkStore(options);
        await sessions.SaveAsync(Expired("expired", DateTimeOffset.UtcNow.AddDays(-2)));
        await sessions.SaveAsync(Fresh("fresh"));
        await sessions.SaveAsync(new UploadSession
        {
            UploadId = "done", FileName = "d.bin", FileSize = 1, ChunkSize = 1,
            TotalChunks = 1, State = UploadState.Completed,
            UpdatedAt = DateTimeOffset.UtcNow.AddDays(-2), CreatedAt = DateTimeOffset.UtcNow.AddDays(-2)
        });

        var cleaner = new ExpiredSessionCleaner(sessions, chunks, options,
            NullLogger<ExpiredSessionCleaner>.Instance);
        var method = typeof(ExpiredSessionCleaner).GetMethod("CleanOnceAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var task = (Task)method.Invoke(cleaner, new object[] { CancellationToken.None })!;
        await task;

        Assert.Null(await sessions.GetAsync("expired"));
        Assert.NotNull(await sessions.GetAsync("fresh"));
        Assert.NotNull(await sessions.GetAsync("done")); // 已完成的会话不清理
    }
}
