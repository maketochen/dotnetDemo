// ============================================================================
// 第 2 站 · 应用组装
// ============================================================================
// 宿主入口（Program.cs）只调这一个 Build()，它就干两件事：
//   ① AddResumableUpload() —— 把所有服务注册进 DI（下一站看实现）
//   ② MapUploadEndpoints() —— 把 HTTP 端点挂到应用（第 3 站看实现）
// 之所以单独抽个工厂，是为了让自检能在同一进程启动多个实例、
// 共享同一个 StorageRoot，验证"请求落到任意副本都能续传"。
// 往下一站：DependencyInjection/ResumableUploadExtensions.cs（① 的实现）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 应用组装工厂。抽出来是为了让自检能在同一个进程里启动多个实例，
/// 共享同一个 StorageRoot 来验证"请求落到任意副本都能续传"。
/// </summary>
public static class UploadApp
{
    public static WebApplication Build(Action<UploadOptions>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddResumableUpload(builder.Configuration, configure);

        var app = builder.Build();
        app.MapUploadEndpoints();
        return app;
    }
}
