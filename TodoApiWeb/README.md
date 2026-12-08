# 阶段 3 · 第 1 课：把 TodoApi 变成 Web API

> 前两课我们写了一个控制台待办管理器。这一课把它"搬上网"——从命令行输入命令，变成浏览器/客户端发 HTTP 请求。
> 核心思想：**业务代码一行不用改**。阶段 2 写的 `ITodoService` / `TodoService` 通过 csproj 链接进来，我们只加一层"HTTP 外壳"。

---

## 一、先搞懂：控制台和 Web API 到底差在哪？

| | 控制台版（阶段 2） | Web API（这一课） |
|---|---|---|
| 谁调用你的代码 | 你在黑窗口敲 `add 买菜` | 客户端发 `POST /todos?title=买菜` |
| 入口 | `switch (cmd)` 分支 | `app.MapGet/MapPost(...)` 注册路由 |
| 结果去哪 | `Console.WriteLine` 打印 | `Results.Ok(...)` 变成 HTTP 响应 |
| 能并发吗 | 一个人用 | 全世界的客户端同时调用 |

一句话：**Web API 就是"把函数调用变成 HTTP 请求"的一层映射表**。

```
客户端 (浏览器/手机/Postman)
        │  GET /todos
        ▼
┌───────────────────────────────┐
│  ASP.NET Core 中间件管道       │   ← AppSetup.cs 里配好的（只读）
│  路由匹配 → 模型绑定 → DI 注入 │
└───────────────┬───────────────┘
                ▼
┌───────────────────────────────┐
│  TodoEndpoints.cs（你写的）    │   ← 这一层就是"HTTP 外壳"
│  app.MapGet("/todos", ...)    │
└───────────────┬───────────────┘
                ▼
┌───────────────────────────────┐
│  ITodoService（阶段 2 写的）   │   ← 完全不用改
│  GetAll() / Add() / ...       │
└───────────────┬───────────────┘
                ▼
       内存 List（阶段 4 再换数据库）
```

**分层的价值在这一课会看得最清楚**：换一种"调用方式"（命令行 → HTTP），业务层一个字没动。

---

## 二、HTTP 基础（够用就行）

一次 HTTP 请求，你只要关心三件事：

1. **方法（动词）**：想干什么
   - `GET` 查（读数据，不该有副作用）
   - `POST` 新增
   - `PUT` 整体改
   - `DELETE` 删
2. **路径（URL）**：操作哪个资源
   - `/todos` = 全部待办
   - `/todos/3` = 第 3 条
   - `/todos/pending` = 未完成的
3. **状态码**：结果怎么样
   - `200 OK` 成功，带数据
   - `201 Created` 新建成功
   - `204 No Content` 成功，但没数据返回（删/改常用）
   - `404 Not Found` 找不到
   - `501 Not Implemented` 还没写（我们用来标记空答案）

RESTful 就是把"增删改查"映射到这四组动词 + 状态码上。不用死记，写多了自然就顺了。

---

## 三、这一课的三个新概念

### 1. Minimal API（.NET 10 首选）

以前的 ASP.NET Core 要写 Controller 类 + 特性，样板代码一大堆。
**.NET 6 起推荐 Minimal API**：一个 `app.MapGet(...)` 就是一个接口，几行搞定。

```csharp
app.MapGet("/todos", (ITodoService service) => Results.Ok(service.GetAll()));
//  ↑ 动词+路径   ↑ 参数（框架自动注入）  ↑ 返回值（自动变 HTTP 响应）
```

### 2. 模型绑定（参数从哪来）

你在 lambda 里写的参数，框架会自动填：

| 参数写法 | 值从哪来 | 例子 |
|---|---|---|
| `(int id, ...)` | URL 路径里的 `{id}` | `GET /todos/3` → id = 3 |
| `(string title, ...)` | 查询字符串 `?title=` | `POST /todos?title=买菜` |
| `(ITodoService service, ...)` | DI 容器（你不用 new） | 见下面 DI 讲解 |

### 3. 依赖注入 DI（框架核心）

`AppSetup.cs` 里这一行是关键：

```csharp
builder.Services.AddSingleton<ITodoService, TodoService>();
```

意思是：**"谁要 ITodoService，就给它一个 TodoService 实例"**。

之后任何端点只要写参数 `(ITodoService service)`，框架自动送进来。好处：
- 不用在每个地方 `new TodoService()`
- 想换成 `SqliteTodoService`？只改这一行，端点代码一个字不动（阶段 4 会真这么做）

`AddSingleton` 的意思是"整个程序只有一份实例"。为什么不用一次请求建一份？因为内存版数据存在实例字段里，每请求一份的话数据就丢了。生命周期的取舍后面会专门练。

---

## 四、OpenAPI + Scalar（现代文档方案）

`AppSetup.cs` 里还配了：

- `builder.Services.AddOpenApi()` —— .NET 9+ 内置，**Swagger 已经不是默认**
- `app.MapOpenApi()` —— 生成 `/openapi/v1.json`（机器读的 API 说明书）
- `app.MapScalarApiReference()` —— 生成 `/scalar`（人看的交互式网页，能直接点按钮调 API）

等你把练习写完，`dotnet run` 启动服务器，浏览器打开终端显示的地址即可——根路径 `/` 已配置自动跳转到 `/scalar`，直接看到漂亮的 API 文档（配置在 `AppSetup.cs`，一行 `Results.Redirect("/scalar")`）。想直接访问文档也可以手动打开 `/scalar`。

---

## 五、动手步骤

0. 用 VS 打开 `TodoApiWeb.sln`（传统 `.sln` 格式），就有完整的"生成/重新生成"菜单；
   学习期仍推荐命令行 `dotnet run` / `dotnet run --test`，绕开 VS 的差异。
1. 打开 `TodoEndpoints.cs`，你会看到 7 个端点，每个都是 `return Results.StatusCode(501);`
2. 按注释提示，把每个 501 换成正确的 `Results.xxx(...)`
3. 跑自检：

```bash
cd TodoApiWeb
dotnet run --test
```

- 空答案 → 7 条全报"未完成"
- 写对一条 → 那条变"[通过]"
- 全对 → 7/7 全绿

4. 全部通过后，启动服务器玩真的：

```bash
dotnet run
```

终端会显示 `Now listening on: http://localhost:xxxx`，浏览器打开 `http://localhost:xxxx/scalar`。

---

## 六、常见坑（提前提醒）

- **501 不是错误**：那是空答案标记，自检专门认它。
- **路由冲突**：`/todos/{id}` 和 `/todos/pending` 看起来会撞车，但 ASP.NET Core 会优先匹配字面量路径（`pending`），所以没问题。
- **改完不生效**：记得保存文件（VS 标签页有小圆点就是没存）。上次踩过这个坑。
- **编译报"文件被锁定"**：先关掉正在运行的服务器窗口（`Ctrl+C`），再重新编译。
- **端口冲突**：自检用端口 0（系统随机分配），不会冲突。`dotnet run` 用 launchSettings 里配的端口。

---

## 七、这一课的毕业线

- [ ] 7/7 自检全绿，0 警告
- [ ] 能说清：`GET/POST/PUT/DELETE` 分别对应什么操作
- [ ] 能说清：`(int id)` 参数的值从哪来（模型绑定）
- [ ] 能说清：为什么端点里能直接用 `ITodoService service` 而不用 `new`（DI）

参考答案在 `Solutions/Lesson7_TodoEndpoints.cs.txt`，卡住超过 20 分钟再看。
