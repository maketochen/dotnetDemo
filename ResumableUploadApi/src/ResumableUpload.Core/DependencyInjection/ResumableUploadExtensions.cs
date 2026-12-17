using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// ============================================================================
// 第 2 站（续）· 一行注册的实现
// 这里是外部项目复用本类库的入口：两行代码挂上整套断点续传。
// 注册的四个东西：配置(UploadOptions)、会话存储、分片存储、核心业务(UploadService)，
// 外加一个后台清理服务。泛型重载是"换 Redis + S3"的开关，业务层零改动。
// 往下一站：Endpoints/UploadEndpoints.cs（端点怎么映射）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 一行注册断点上传所需的全部服务。
/// 外部项目用法：
///   builder.Services.AddResumableUpload(builder.Configuration);
///   app.MapUploadEndpoints();
/// 生产替换存储：
///   builder.Services.AddResumableUpload&lt;RedisSessionStore, S3ChunkStore&gt;(builder.Configuration);
/// </summary>
public static class ResumableUploadServiceCollectionExtensions
{
    /// <summary>默认本地文件实现（开箱即用）。</summary>
    public static IServiceCollection AddResumableUpload(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<UploadOptions>? configure = null)
        => services.AddResumableUpload<FileUploadSessionStore, LocalChunkStore>(configuration, configure);

    /// <summary>
    /// 自定义存储实现：传入自己的 IUploadSessionStore / IChunkStore（如 Redis + S3），
    /// 业务层与端点层无需任何改动。
    /// </summary>
    public static IServiceCollection AddResumableUpload<TSessionStore, TChunkStore>(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<UploadOptions>? configure = null)
        where TSessionStore : class, IUploadSessionStore
        where TChunkStore : class, IChunkStore
    {
        services.Configure<UploadOptions>(configuration.GetSection(UploadOptions.SectionName));
        if (configure is not null) services.Configure(configure);

        services.AddSingleton<IUploadSessionStore, TSessionStore>();
        services.AddSingleton<IChunkStore, TChunkStore>();
        services.AddSingleton<UploadService>();
        services.AddHostedService<ExpiredSessionCleaner>();
        return services;
    }
}
