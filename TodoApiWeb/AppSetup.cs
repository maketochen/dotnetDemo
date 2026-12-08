// 只读：应用的"组装车间"。Program 和 SelfTest 共用这套配置，保证自检 = 真实运行环境。
// 这里展示阶段 3 的两个框架核心：依赖注入（DI）和 OpenAPI。

using Scalar.AspNetCore;
using TodoApi.Services;

namespace TodoApiWeb;

public static class AppSetup
{
    public static WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder();

        // ★ 依赖注入（DI）：把接口 ITodoService 绑定到具体实现 TodoService。
        //   之后所有端点写参数 ITodoService service，框架自动"送"一个进来——不用自己 new。
        //   AddSingleton = 整个程序只有一份实例。
        //   为什么不用 AddTransient？因为内存版 TodoService 的数据存在实例字段里，
        //   每次请求都 new 一个的话，数据就丢了。Singleton 才能让数据跨请求保留。
        //   （生命周期的取舍后面会专门练；这里先记住：有状态的服务不能随便 Transient。）
        builder.Services.AddSingleton<ITodoService, TodoService>();

        // ★ 配置与 Options：先确保 IOptions<T> 基础设施已注册，
        //   再调用你在 ConfigSetup.cs 里写的 AddTodoConfig（把配置节绑定到你定义的类）。
        //   和学生练习文件接线是 AppSetup 的职责——你只改 ConfigSetup.cs 就行。
        builder.Services.AddOptions();
        builder.Services.AddTodoConfig(builder.Configuration);

        // .NET 9+ 内置 OpenAPI 文档生成：框架会读你的端点签名，自动生成 API 说明书。
        // Swagger（Swashbuckle）已不是默认，现在用这个。
        builder.Services.AddOpenApi();

        var app = builder.Build();

        // /openapi/v1.json —— 机器可读的 API 说明书（JSON）
        app.MapOpenApi();

        // /scalar —— 浏览器打开它，能像 Postman 一样点按钮调 API（Scalar UI）
        app.MapScalarApiReference();

        // ★ 默认地址：访问根路径 / 时自动跳转到 /scalar。
        //   为什么写在这里？launchSettings.json 的 applicationUrl 只能配"主机+端口"，
        //   没法带路径（比如 http://localhost:5285/scalar 是无效的）。
        //   所以用一行 Minimal API 端点做 302 重定向——这也是 Results.Redirect 的用法。
        //   效果：VS 按 F5 / dotnet run 打开浏览器后，直接看到 API 文档。
        app.MapGet("/", () => Results.Redirect("/scalar"));

        return app;
    }
}
