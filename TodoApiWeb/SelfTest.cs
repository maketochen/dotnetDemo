// 自动批改：dotnet run --test 时调用。只读，不用改。
// 用真实的 HttpClient 发 HTTP 请求——和你浏览器/Postman 里做的事一模一样。
// 累计覆盖本项目的所有课：第 1 课 Todo 端点 + 第 2 课 配置与 Options。

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
        Console.WriteLine("===== 练习批改结果（TodoApiWeb）=====");

        // 起一个真实的 Web 服务器，端口 0 = 让系统挑一个空闲端口（永远不会冲突）。
        var app = AppSetup.Build();
        app.MapTodoEndpoints();      // 第 1 课：7 个 Todo 端点
        app.MapConfigEndpoints();    // 第 2 课：配置与 Options
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };

        Console.WriteLine("\n--- 第 1 课 · Todo 端点（上节课，回归检查）---");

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

        Console.WriteLine("\n--- 第 2 课 · 配置与 Options（本节课）---");

        // 练习 1、2 用反射检查"模具"和"注册"，不涉及 HTTP。
        await Check("配置1 定义 TodoOptions 的 SiteTitle/MaxItems 属性", () =>
        {
            var t = typeof(TodoOptions);
            var title = t.GetProperty("SiteTitle");
            var max = t.GetProperty("MaxItems");
            if (title is null || max is null) throw new NotDoneException();
            return title.PropertyType == typeof(string) && max.PropertyType == typeof(int);
        });

        await Check("配置2 AddTodoConfig 注册并把配置节绑定进 Options", () =>
        {
            var titleProp = typeof(TodoOptions).GetProperty("SiteTitle");
            var maxProp = typeof(TodoOptions).GetProperty("MaxItems");
            if (titleProp is null || maxProp is null) throw new NotDoneException();
            var value = app.Services.GetRequiredService<IOptions<TodoOptions>>().Value;
            var title = titleProp.GetValue(value) as string;
            var max = maxProp.GetValue(value);
            if (title is null && (max is null || max is int m0 && m0 == 0))
                throw new NotDoneException();
            return title == "小d的待办" && max is int m && m == 8;
        });

        await Check("配置3 GET /config/title 强类型读 SiteTitle", async () =>
        {
            var r = await client.GetAsync("/config/title");
            Expect(r, HttpStatusCode.OK);
            return await r.Content.ReadFromJsonAsync<string>() == "小d的待办";
        });

        await Check("配置4 GET /config/max 强类型读 int MaxItems", async () =>
        {
            var r = await client.GetAsync("/config/max");
            Expect(r, HttpStatusCode.OK);
            return await r.Content.ReadFromJsonAsync<int>() == 8;
        });

        await Check("配置5 GET /config/all 返回整个 Options 对象", async () =>
        {
            var r = await client.GetAsync("/config/all");
            Expect(r, HttpStatusCode.OK);
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("siteTitle", out var t) && t.GetString() == "小d的待办"
                && root.TryGetProperty("maxItems", out var m) && m.GetInt32() == 8;
        });

        await Check("配置6 GET /config/raw 字符串键读法", async () =>
        {
            var r = await client.GetAsync("/config/raw");
            Expect(r, HttpStatusCode.OK);
            return await r.Content.ReadFromJsonAsync<string>() == "小d的待办";
        });

        await Check("配置7 GET /config/missing 缺键给默认值", async () =>
        {
            var r = await client.GetAsync("/config/missing");
            Expect(r, HttpStatusCode.OK);
            return await r.Content.ReadFromJsonAsync<string>() == "默认值";
        });

        // 配置 8：先读原值，再设置环境变量另起一个 app，验证覆盖生效。
        // 环境变量是进程级的，所以放最后，且用 finally 清除，不污染其它检查。
        await Check("配置8 GET /config/env 原值 8 + 环境变量覆盖为 99", async () =>
        {
            var r = await client.GetAsync("/config/env");
            Expect(r, HttpStatusCode.OK);
            var normal = await r.Content.ReadFromJsonAsync<string>();
            if (normal != "8") return false;

            Environment.SetEnvironmentVariable("TodoSettings__MaxItems", "99");
            WebApplication? app2 = null;
            try
            {
                app2 = AppSetup.Build();
                app2.MapTodoEndpoints();
                app2.MapConfigEndpoints();
                app2.Urls.Add("http://127.0.0.1:0");
                await app2.StartAsync();
                var addr2 = app2.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!.Addresses.First();
                using var c2 = new HttpClient { BaseAddress = new Uri(addr2) };
                var r2 = await c2.GetAsync("/config/env");
                Expect(r2, HttpStatusCode.OK);
                return await r2.Content.ReadFromJsonAsync<string>() == "99";
            }
            finally
            {
                if (app2 is not null) await app2.StopAsync();
                Environment.SetEnvironmentVariable("TodoSettings__MaxItems", null);
            }
        });

        await app.StopAsync();

        Console.WriteLine($"\n总计：通过 {_passed}，未完成 {_notDone}，失败 {_failed}");
        if (_failed == 0 && _notDone == 0)
            Console.WriteLine("全部通过！dotnet run 启动服务器，浏览器打开 /scalar 看 API 文档。");
        else if (_notDone > 0)
            Console.WriteLine("有题还没写：把 ConfigSetup.cs 里的 TODO / 501 换成正确代码，再跑一次。");
        else
            Console.WriteLine("有题做错了：看上面的期望值，改完再跑一次。");
    }

    private static ITodoService Svc(WebApplication app) =>
        app.Services.GetRequiredService<ITodoService>();

    private static void Reset(WebApplication app)
    {
        var svc = Svc(app);
        foreach (var t in svc.GetAll().ToList()) svc.Remove(t.Id);
    }

    private static async Task Check(string name, Func<bool> test) =>
        await Check(name, () => Task.FromResult(test()));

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
