using TodoApi.Services;

// 两种运行方式：
//   dotnet run --test          → 只跑自动批改（写代码时用这个，秒出结果）
//   dotnet run                 → 内存版待办管理器（关掉程序数据就没了）
//   dotnet run --sqlite        → SQLite 版待办管理器（关掉程序数据还在 ★）

if (args.Contains("--test"))
{
    SelfTest.Run();
    return;
}

// ★ 这一行是唯一的区别：换一个实现，界面代码一个字都不用改。
// 上一课：ITodoService service = new TodoService();
// 这一课：ITodoService service = new SqliteTodoService();
ITodoService service = args.Contains("--sqlite")
    ? new SqliteTodoService()
    : new TodoService();

string mode = args.Contains("--sqlite") ? "SQLite 持久化版" : "内存版";
Console.WriteLine($"===== TodoCli 待办管理器（{mode}）=====");
if (args.Contains("--sqlite"))
    Console.WriteLine("数据存在 todos.db，关掉程序再打开还在。");
Console.WriteLine("输入 help 查看可用命令，quit 退出。\n");

while (true)
{
    Console.Write("> ");
    var line = Console.ReadLine();
    if (line is null) break;

    var parts = line.Split(' ', 2);
    var cmd = parts[0].ToLower();
    var arg = parts.Length > 1 ? parts[1].Trim() : "";

    switch (cmd)
    {
        case "help":
            Console.WriteLine("  add <内容>   新增待办");
            Console.WriteLine("  list         列出全部");
            Console.WriteLine("  pending      只看未完成");
            Console.WriteLine("  done <id>    标记完成");
            Console.WriteLine("  rm <id>      删除");
            Console.WriteLine("  count        总数");
            Console.WriteLine("  quit         退出");
            break;

        case "add" when arg.Length > 0:
            var item = service.Add(arg);
            Console.WriteLine($"  已新增 [{item.Id}] {item.Title}");
            break;

        case "list":
            foreach (var t in service.GetAll())
                Console.WriteLine($"  [{(t.IsDone ? "x" : " ")}] {t.Id}. {t.Title}");
            break;

        case "pending":
            foreach (var t in service.GetPending())
                Console.WriteLine($"  [ ] {t.Id}. {t.Title}");
            break;

        case "done" when int.TryParse(arg, out var doneId):
            Console.WriteLine(service.MarkDone(doneId) ? "  已标记完成" : "  没找到这个 Id");
            break;

        case "rm" when int.TryParse(arg, out var rmId):
            Console.WriteLine(service.Remove(rmId) ? "  已删除" : "  没找到这个 Id");
            break;

        case "count":
            Console.WriteLine($"  共 {service.Count()} 条待办");
            break;

        case "quit":
            Console.WriteLine("  再见！");
            return;

        default:
            Console.WriteLine("  不认识的命令，输入 help 看看。");
            break;
    }
}
