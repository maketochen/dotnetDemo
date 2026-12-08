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

        // .NET 9+ 内置 OpenAPI 文档生成：框架会读你的端点签名，自动生成 API 说明书。
        // Swagger（Swashbuckle）已不是默认，现在用这个。
        builder.Services.AddOpenApi();

        var app = builder.Build();

        // /openapi/v1.json —— 机器可读的 API 说明书（JSON）
        app.MapOpenApi();

        // /scalar —— 浏览器打开它，能像 Postman 一样点按钮调 API（Scalar UI）
        app.MapScalarApiReference();

        return app;
    }
}
