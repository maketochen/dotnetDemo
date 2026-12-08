// ★★★ 这是你的练习文件，只改这里 ★★★
// 主题：配置与 Options —— 把"会变的值"从代码里搬出去。
//
// 对照 appsettings.json 看，里面已经加好了这一段（只读，不用改）：
//   "TodoSettings": {
//     "SiteTitle": "小d的待办",
//     "MaxItems": 8
//   }
//
// ★ 空答案标记：没写的端点返回 501，自检会报"未完成"；
//   写错了但不为 501，自检报"失败"并告诉你期望值。

using Microsoft.Extensions.Options;

namespace TodoApiWeb;

// ============================================================
// 练习 1：定义 Options 类（"模具"）
// 提示：属性名要和 appsettings.json 的键一致（大小写不敏感）：
//   SiteTitle → string
//   MaxItems  → int
// 记住：属性名写错了编译器不报错，但绑定后是默认值——这是最常见的坑。
// ============================================================
public class TodoOptions
{
    // TODO 1：public string SiteTitle { get; set; } = "";
    // TODO 2：public int MaxItems { get; set; }
}

// ============================================================
// 练习 2：注册 Options（把配置节"倒进"模具）
// ============================================================
public static class ConfigSetup
{
    // 这个方法由 AppSetup.cs 调用（只读区已接好线）。
    public static void AddTodoConfig(this IServiceCollection services, IConfiguration config)
    {
        // TODO 3：services.Configure<TodoOptions>(config.GetSection("TodoSettings"));
        //
        // 大白话：GetSection("TodoSettings") = 把 JSON 里那段挖出来；
        //         Configure<TodoOptions> = 把挖出来的值灌进 TodoOptions 对象。
    }

    // ========================================================
    // 练习 3~8：把配置暴露成 HTTP 端点，方便用浏览器/自检看效果。
    // 两种读法都要练：
    //   强类型：注入 IOptions<TodoOptions>，用 options.Value.属性
    //   字符串：注入 IConfiguration，用 config["节:键"]
    // ========================================================
    public static void MapConfigEndpoints(this WebApplication app)
    {
        // 练习 3：GET /config/title —— 用强类型读 SiteTitle。
        // 期望返回："小d的待办"
        // 提示：(IOptions<TodoOptions> options) => Results.Ok(options.Value.SiteTitle)
        app.MapGet("/config/title", () =>
        {
            return Results.StatusCode(501);
        });

        // 练习 4：GET /config/max —— 用强类型读 MaxItems。
        // 期望返回：8（JSON 数字，不是字符串）；直接做运算不用 int.Parse。
        app.MapGet("/config/max", () =>
        {
            return Results.StatusCode(501);
        });

        // 练习 5：GET /config/all —— 返回整个 IOptions<TodoOptions>.Value 对象。
        // 期望返回：{"siteTitle":"小d的待办","maxItems":8}
        // 注意 ASP.NET Core 默认把属性名转成 camelCase。
        app.MapGet("/config/all", () =>
        {
            return Results.StatusCode(501);
        });

        // 练习 6：GET /config/raw —— 用"老办法" IConfiguration 字符串键读同一个值。
        // 期望返回："小d的待办"
        // 提示：config["TodoSettings:SiteTitle"]（注意中间是冒号，不是点）
        app.MapGet("/config/raw", (IConfiguration config) =>
        {
            return Results.StatusCode(501);
        });

        // 练习 7：GET /config/missing —— 读一个根本不存在的键，给个兜底默认值。
        // 期望返回："默认值"
        // 提示：config["TodoSettings:不存在"] ?? "默认值"
        app.MapGet("/config/missing", (IConfiguration config) =>
        {
            return Results.StatusCode(501);
        });

        // 练习 8：GET /config/env —— 读 MaxItems 的字符串原值。
        // 正常启动期望返回："8"
        // ★ 自检会做一件你不用管的事：另起一个进程，设置环境变量
        //   TodoSettings__MaxItems=99（双下划线 = 冒号），再请求这个端点，
        //   期望变成 "99"。代码一行没改，值就变了——这就是配置的意义。
        app.MapGet("/config/env", (IConfiguration config) =>
        {
            return Results.StatusCode(501);
        });
    }
}
