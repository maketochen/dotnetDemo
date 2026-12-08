using TodoApiWeb;

// 两种运行方式：
//   dotnet run --test   → 只跑自动批改（写代码时用这个，秒出结果）
//   dotnet run          → 启动真正的 Web 服务器，浏览器访问 https://localhost:xxxx/scalar 看文档

if (args.Contains("--test"))
{
    await SelfTest.Run();
    return;
}

var app = AppSetup.Build();

// ★ 这一行把练习文件里的 7 个端点"挂"到服务器上。
//   和内层的 ITodoService 一样：换另一个 Map 方法，主程序不用改。
app.MapTodoEndpoints();

// ★ 配置与 Options 这一课的 6 个端点（/config/*）。
app.MapConfigEndpoints();

app.Run();
