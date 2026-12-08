// 自动批改：dotnet run --test 时调用。只读，不用改。
// 用真实的 HttpClient 发 HTTP 请求——和你浏览器/Postman 里做的事一模一样。

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using TodoApi.Models;
using TodoApi.Services;
using TodoApiWeb;

static class SelfTest
{
    private static int _passed;
    private static int _failed;
    private static int _notDone;

    // 空答案的端点返回 501 —— 抛这个异常让 Check 统一报"未完成"。
    private sealed class NotDoneException : Exception;

    private static void Expect(HttpResponseMessage r, HttpStatusCode code)
    {
        if ((int)r.StatusCode == 501) throw new NotDoneException();
        if (r.StatusCode != code)
            throw new Exception($"期望 {(int)code}，实际 {(int)r.StatusCode}");
    }

    public static async Task Run()
    {
        Console.WriteLine("===== 练习批改结果（Web API 版）=====");

        // 起一个真实的 Web 服务器，端口 0 = 让系统挑一个空闲端口（永远不会冲突）。
        var app = AppSetup.Build();
        app.MapTodoEndpoints();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };

        await Check("练习1 GET /todos 返回全部", async () =>
        {
            Reset(app);
            var svc = Svc(app);
            svc.Add("A"); svc.Add("B");
            var r = await client.GetAsync("/todos");
            Expect(r, HttpStatusCode.OK);
            var list = await r.Content.ReadFromJsonAsync<List<TodoItem>>();
            return list is { Count: 2 } && list[0].Title == "A" && list[1].Title == "B";
        });

        await Check("练习2 POST /todos?title=xxx 新增（201）", async () =>
        {
            Reset(app);
            var r = await client.PostAsync("/todos?title=%E4%B9%B0%E8%8F%9C", null);
            Expect(r, HttpStatusCode.Created);
            var item = await r.Content.ReadFromJsonAsync<TodoItem>();
            return item is { Id: > 0, Title: "买菜" } && !item.IsDone;
        });

        await Check("练习3 GET /todos/{id} 找到/找不到", async () =>
        {
            Reset(app);
            var id = Svc(app).Add("X").Id;
            var ok = await client.GetAsync($"/todos/{id}");
            Expect(ok, HttpStatusCode.OK);
            var found = await ok.Content.ReadFromJsonAsync<TodoItem>();
            var missing = await client.GetAsync("/todos/9999");
            Expect(missing, HttpStatusCode.NotFound);
            return found?.Title == "X";
        });

        await Check("练习4 GET /todos/pending 只返回未完成", async () =>
        {
            Reset(app);
            var svc = Svc(app);
            svc.Add("A"); var done = svc.Add("B"); svc.MarkDone(done.Id);
            var r = await client.GetAsync("/todos/pending");
            Expect(r, HttpStatusCode.OK);
            var list = await r.Content.ReadFromJsonAsync<List<TodoItem>>();
            return list is { Count: 1 } && list[0].Title == "A";
        });

        await Check("练习5 PUT /todos/{id}/done 标记完成", async () =>
        {
            Reset(app);
            var id = Svc(app).Add("A").Id;
            var ok = await client.PutAsync($"/todos/{id}/done", null);
            Expect(ok, HttpStatusCode.NoContent);
            var missing = await client.PutAsync("/todos/9999/done", null);
            Expect(missing, HttpStatusCode.NotFound);
            return Svc(app).FindById(id)!.IsDone;
        });

        await Check("练习6 DELETE /todos/{id} 删除", async () =>
        {
            Reset(app);
            var id = Svc(app).Add("A").Id;
            var ok = await client.DeleteAsync($"/todos/{id}");
            Expect(ok, HttpStatusCode.NoContent);
            var missing = await client.DeleteAsync("/todos/9999");
            Expect(missing, HttpStatusCode.NotFound);
            return Svc(app).Count() == 0;
        });

        await Check("练习7 GET /todos/count 返回总数", async () =>
        {
            Reset(app);
            var svc = Svc(app);
            svc.Add("A"); svc.Add("B"); svc.Add("C");
            var r = await client.GetAsync("/todos/count");
            Expect(r, HttpStatusCode.OK);
            return await r.Content.ReadFromJsonAsync<int>() == 3;
        });

        await app.StopAsync();

        Console.WriteLine($"\n总计：通过 {_passed}，未完成 {_notDone}，失败 {_failed}");
        if (_failed == 0 && _notDone == 0)
            Console.WriteLine("全部通过！dotnet run 启动服务器，浏览器打开 /scalar 玩真的 API 文档。");
        else if (_notDone > 0)
            Console.WriteLine("有题还没写：把 TODO 里的 501 换成正确实现，再跑一次。");
        else
            Console.WriteLine("有题做错了：看上面的提示，改完再跑一次。");
    }

    private static ITodoService Svc(WebApplication app) =>
        app.Services.GetRequiredService<ITodoService>();

    private static void Reset(WebApplication app)
    {
        // 每个测试用干净的数据，避免互相污染。
        // 先 ToList() 复制一份再删：GetAll() 返回的可能是内部列表本身，
        // 边遍历边删会抛 "Collection was modified"。
        var svc = Svc(app);
        foreach (var t in svc.GetAll().ToList()) svc.Remove(t.Id);
    }

    private static async Task Check(string name, Func<Task<bool>> test)
    {
        try
        {
            if (await test())
            {
                _passed++;
                Console.WriteLine($"  [通过] {name}");
            }
            else
            {
                _failed++;
                Console.WriteLine($"  [失败] {name}");
            }
        }
        catch (NotDoneException)
        {
            _notDone++;
            Console.WriteLine($"  [未完成] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  [失败] {name} → {ex.GetType().Name}: {ex.Message}");
        }
    }
}
