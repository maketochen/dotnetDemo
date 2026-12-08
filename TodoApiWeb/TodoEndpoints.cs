// ★★★ 这是你的练习文件，只改这里 ★★★
// 任务：用 Minimal API 把 ITodoService 的 7 个方法暴露成 HTTP 接口。
//
// ★ 写法套路（对照阶段 2 的 Program.cs 看）：
//   app.MapGet("/路径", (参数) => Results.Ok(数据));     → 查询，200
//   app.MapPost("/路径", (参数) => Results.Created(...)); → 新增，201
//   app.MapPut / MapDelete                              → 修改/删除，204
//   找不到就 return Results.NotFound();                  → 404
//
// ★ 参数从哪来？框架自动帮你"绑定"：
//   (int id, ...)      → 从 URL 里的 {id} 取（路由参数）
//   (string title, ...) → 从 ?title=xxx 取（查询参数）
//   (ITodoService service) → 从 DI 容器取（你在 AppSetup.cs 里看到的注册）
//
// ★ 空答案标记：现在每个端点都返回 501（Not Implemented）。
//   自检看到 501 就知道"这题没写"，不会出现误导性的失败提示。

using TodoApi.Models;
using TodoApi.Services;

namespace TodoApiWeb;

public static class TodoEndpoints
{
    public static void MapTodoEndpoints(this WebApplication app)
    {
        // 练习 1：GET /todos —— 列出全部。
        // 提示：Results.Ok(service.GetAll()) 会返回 200 + JSON 数组。
        app.MapGet("/todos", (ITodoService service) =>
        {
            return Results.Ok(service.GetAll());  
        });

        // 练习 2：POST /todos?title=买菜 —— 新增一条。
        // 提示：service.Add(title) 返回带 Id 的对象；
        //       用 Results.Created($"/todos/{item.Id}", item) 返回 201 + 对象。
        app.MapPost("/todos", (string title, ITodoService service) =>
        {
            var item = service.Add(title);
            return Results.Created($"/todos/{item.Id}", item);  
        });

        // 练习 3：GET /todos/{id} —— 按 Id 查一条。
        // 提示：找到 → Results.Ok(item)；找不到 → Results.NotFound()（404）。
        app.MapGet("/todos/{id}", (int id, ITodoService service) =>
        {
            var item = service.FindById(id);
            if (item == null)
            {
                return Results.NotFound();
            }
            return Results.Ok(item);  
        });

        // 练习 4：GET /todos/pending —— 只列未完成的。
        // 提示：和练习 1 一样，只是换成 service.GetPending()。
        app.MapGet("/todos/pending", (ITodoService service) =>
        {
            return Results.Ok(service.GetPending());  
        });

        // 练习 5：PUT /todos/{id}/done —— 标记完成。
        // 成功 → Results.NoContent()（204，没有响应体）；失败 → NotFound()。
        //
        // ★ 优化标注（修改前 → 修改后）：
        //   修改前：先 FindById(id) 判空，再调 MarkDone(id)，最后写死 NoContent()。
        //           问题：查了两次（FindById 一次、MarkDone 内部又查一次），
        //                 而且 MarkDone 返回的 true/false 被丢掉了——它本来就是"是否成功"。
        //   修改后：直接用 MarkDone(id) 的 bool 返回值决定状态码，只查一次。
        app.MapPut("/todos/{id}/done", (int id, ITodoService service) =>
        {
            return service.MarkDone(id) ? Results.NoContent() : Results.NotFound();
        });

        // 练习 6：DELETE /todos/{id} —— 删除一条。
        // 成功 → Results.NoContent()（204）；失败 → NotFound()。
        //
        // ★ 优化标注（修改前 → 修改后）：
        //   修改前：FindById 判空 → Remove(id) → 写死 NoContent()，同样是查两次 + 丢返回值。
        //   修改后：Remove(id) 返回 bool（删掉 true / 找不到 false），直接拿它决定状态码。
        app.MapDelete("/todos/{id}", (int id, ITodoService service) =>
        {
            return service.Remove(id) ? Results.NoContent() : Results.NotFound();
        });

        // 练习 7：GET /todos/count —— 返回总数。
        // 提示：Results.Ok(service.Count()) 返回 200 + 一个数字。
        app.MapGet("/todos/count", (ITodoService service) =>
        {
            return Results.Ok(service.Count());  
        });
    }
}
