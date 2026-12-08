# .NET 学习计划 · 执行手册

> 配套 [ROADMAP.md](ROADMAP.md) 使用。**ROADMAP 管「学什么」，PLAN 管「何时学、怎么算过关、学完留下什么」。**
> 制定：2026-11-26 | 基准投入：**每周 3–5 小时**（按每周 4 小时估算排期）
> 大C 是「点一下问题就能自己改对」型学习者，因此节奏偏「给方向、少代劳」。

---

## 一、三条核心机制

这套计划只有三条规则，其余都是它的展开：

1. **毕业线驱动** —— 每个阶段有明确的「过关标准」，达标就往下走，不达标就补。不看日历看能力。
2. **一个项目贯穿全程** —— 从阶段 2 起，所有知识都往同一个 `TodoApi` 项目上叠加。学完手上是一个完整作品，不是一堆零件。
3. **每 3 课一次无提示复习** —— 清空 TODO 重写，不看答案不看 Demo。把短期记忆压成长期记忆。

---

## 二、时间预算与节奏

| 项 | 设定 |
|---|---|
| 周投入 | 3–5 小时（中值 4 小时） |
| 单次时长 | 60–90 分钟（低于 60 分钟容易断线，超过 90 分钟效率下降） |
| 每周频次 | 3–4 次 |
| 一课耗时 | 约 2–3 小时（读 Demo 30min + 写 Exercise 1h + 跑自检/改错 30min） |
| 复习耗时 | 每次约 1 小时 |

**建议节奏**：工作日晚上各 1 小时（2–3 次），周末一次 90 分钟做「写 + 跑 + 提交」。
状态差的日子只做一件事：把上次的 `dotnet run` 再跑一遍，保住连续性和手感，不算偷懒。

---

## 三、里程碑排期（目标时间 ≠ 硬性 deadline）

按每周 4 小时估算。**日期是锚点，毕业线才是真标准**——提前达标就提前走，没达标就按能力延后，别为了追日期跳过验收。

| 阶段 | 内容 | 目标时间 | 毕业线（可检验） |
|---|---|---|---|
| 0 | .NET 生态认知 | 本周内 | 能用自己的话讲清 Framework/Core/10 的区别、LTS vs STS、CLR/CIL/JIT 是什么 |
| 1 | async/await + 泛型委托 + 通用技能导入 | 2026-12 | 第四、五课自检全绿；能解释 await 为什么不阻塞线程；能说出 SOLID 至少 3 条 |
| 2 | 工具链 + FreeDemo + TodoApi 控制台版 | 2027-01 | 能逐行讲清 FreeDemo 的 Polly 和 SQLite；TodoApi 控制台版能增删改查并持久化 |
| 3 | Web API + DI + JWT | 2027-02 | 独立写出一个带 JWT 登录的待办 API，POST/GET 跑通，OpenAPI 文档可见 |
| 4 | 数据持久化（SQL + EF Core） | 2027-03 | TodoApi 数据层换成 EF Core + 迁移；能手写 JOIN / GROUP BY / 事务 |
| 5 | 测试与工程质量 | 2027-04 | 给 TodoApi 写出单测 + 集成测试（WebApplicationFactory），全绿 |
| 6 | 工程化与云部署 | 2027-05 | TodoApi 有 Dockerfile，GitHub Actions 自动 build+test，部署到云免费层可访问 |
| 7 | 缓存 / 通信 / 后台任务 | 2027-06 | TodoApi 接入 Redis 缓存 + 一个后台任务（如过期待办自动归档） |
| 8 | 架构 / 性能 / 安全 + Aspire | 2027-07 | TodoApi 用 Aspire 一键编排启动，Dashboard 能看到日志和追踪；能画出架构图 |
| 9 | AI 集成与前沿 | 不设期限 | 有余力再做；目标是用 MEAI 给待办自动分类或生成摘要 |

> 全程约 8–9 个月到阶段 8（就业核心 + 进阶主干）。阶段 9 是加分项，不排进主线。

---

## 四、贯穿项目：TodoApi 的九次进化

这是整套计划的骨架。**每学完一个阶段，就给同一个项目加一层**——知识有落点，学完有作品。

项目位置：`TodoApi/`（阶段 2 从零创建，后续只增不改推倒）

| 阶段 | 给 TodoApi 加什么 | 这一版的产出 |
|---|---|---|
| 2 | 控制台待办管理器：内存集合 → SQLite 持久化 → Polly 重试 | `TodoCli`：命令行增删改查 |
| 3 | 改成 Web API：Minimal API + DI + 中间件 + Options + JWT 登录 | HTTP 服务，带 OpenAPI 文档 |
| 4 | 数据层换 EF Core + 迁移 + 原生 SQL 查询 | 带 migrations 的真实数据层 |
| 5 | 单元测试 + 集成测试（WebApplicationFactory） | 一套能跑的测试，红灯变绿灯 |
| 6 | Dockerfile + GitHub Actions CI/CD + 云免费层部署 | 一个线上可访问的待办 API |
| 7 | Redis 缓存 + 消息队列 + 后台任务（过期归档） | 扛得住并发的异步版本 |
| 8 | Aspire 编排所有服务 + OpenTelemetry 可观测性 | 一键启动的云原生系统 + 架构图 |
| 9（选做） | MEAI 智能分类 / RAG 摘要 | 带 AI 能力的加分作品 |

**每次进化后必做两件事**：① `git commit -m "TodoApi 阶段N：加了什么"` ② 在项目 README 记一句「这次学到了什么」。一年后回头看，这就是一条清晰的能力增长曲线。

---

## 五、复习机制（每 3 课一次，专治「看完就忘」）

**触发点**：第 4、7、10… 课完成后，以及每个大阶段结束时。

**做法**：
1. 小d 把对应课程的 `Exercise.cs` 还原成空白 TODO，并备份你写好的答案到 `Solutions/Review/`；
2. 你在**不看 Demo、不看参考答案**的前提下重写一遍；
3. 跑 `dotnet run` 自检，全绿才算过；
4. 没过就隔 3 天再来一次（间隔重复），不要当天死磕。

**阶段综合测验**：每个阶段结束，小d 会把该阶段的知识点混起来出 5 道题（不按原顺序），检查的是「能不能在陌生组合里认出熟悉的知识点」——这是从「会做练习」到「会干活」的关键一步。

**第一次复习**：第四课（async/await + 泛型委托）完成后，回头重写第 1–3 课。

---

## 六、每次学习的标准动作

```
1. git pull                          # 开工前同步（尤其在家/公司切换时）
2. 进课程目录，读 Demo.cs + README   # 30 分钟
3. 打开 Exercise.cs 写代码           # 60 分钟，卡住先看提示，别急着翻答案
4. dotnet run 跑自检                  # 看批改结果
5. 改错，直到全绿                     # 30 分钟
6. git add -A && git commit -m "..." && git push   # 收工存档
```

卡住超过 20 分钟就停下来问我，别硬耗——**问问题不是打断学习，是学习的一部分**。

---

## 七、进度记录规则

- 每完成一课 / 一个阶段，小d 会更新 `.workbuddy/memory/` 里的进度，并同步到 GitHub。
- `ROADMAP.md` 勾选框反映「学什么已完成」，`PLAN.md` 的里程碑表反映「实际时间 vs 目标时间」。
- 计划是地图不是枷锁：遇到工作里的真实需求（比如项目里正好要用 Redis），可以临时插队，回头再补原顺序。

---

## 当前进度（2026-12-08）

- **阶段 1（C# 语言基础）已毕业**：四课共 36 检查点全绿，第四课 async/await + 泛型委托 10/10 通过。
- **第一次复习已通过**（2026-12-08）：前三课凭记忆重写，26 检查点全绿，0 警告 0 错误。第一课曾踩「循环变量污染上界」坑（SumTo 里改 n），已修正为独立 sum。答案备份在 `Solutions/Review/`（.txt 格式）。
- **阶段 2 进行中**（2026-12-08）：核查发现 FreeDemo 的 Polly 是空壳、SQLite 代码全在注释里，不是可拆的教材。调整策略：以贯穿项目 TodoApi 为主线从零写干净代码，FreeDemo 留作原始实验记录。TodoApi 第 1 版（控制台待办·内存版）**已通过：7/7 全绿、0 警告**（大C 作答，Remove 里 CS8604 空值警告已用 `is not null &&` 自行修正）。补建了 `TodoApi.sln`（传统格式）。
- 贯穿项目：`TodoApi/` 阶段 2 第 1 版 = 内存版 CRUD 已完成；**EF Core 持久化版（第二版）已就绪待作答**——新增 `TodoDbContext.cs`（已写好）+ `SqliteTodoService.cs`（7 TODO，用 DbSet/LINQ/SaveChanges），`Program.cs` 加 `--sqlite` 参数切换实现，`Microsoft.EntityFrameworkCore.Sqlite 10.0.15` 已引入。已验证数据跨进程持久化。
- **教学设计调整**（大C 指出）：原方案用手写 ADO.NET，但现代 .NET 项目都用 ORM，已改为 EF Core。ADO.NET 降为了解层（ROADMAP 阶段 4 的 Dapper/ADO.NET 替代方案），不作为练习。选包版本时注意 EF Core 11 需要 .NET 11，本项目 net10.0 要用 10.x；10.0.0 依赖的 SQLitePCLRaw 有漏洞（NU1903），升到 10.0.15 消除。`Pooling=False` 仍需保留防删库 IOException。
- **阶段 2 已毕业**：EF Core 持久化版 7/7 全绿、0 警告（2026-12-08）。排查两次报错：① VS 改代码没保存（磁盘时间戳没变）；② 运行中的控制台窗口锁住 exe 导致 MSB3027 编译失败——关掉进程即可。教学提醒已记入当日 memory。
- **阶段 3 已启动**（2026-12-08）：新建 `TodoApiWeb/`（Web SDK），通过 csproj `<Compile Include="../TodoApi/...">` **链接复用**阶段 2 的业务层源文件（不复制，改一处两边同步）。第 1 课：7 个 Minimal API 端点（`TodoEndpoints.cs` 待作答），只读 `AppSetup.cs` 展示 DI 注册（`AddSingleton<ITodoService, TodoService>`）+ 内置 OpenAPI + Scalar UI。`SelfTest.cs` 用真实 HttpClient 在随机端口测试，501 = 未完成。双向验证通过：空答案 7 条全未完成、填对 7/7 全绿 0 警告。参考答案 `Solutions/Lesson7_TodoEndpoints.cs.txt`。
- **Web 技术选型对标 2026**：OpenAPI 用 .NET 9+ 内置方案 + Scalar UI（Swagger 已非默认）；包版本同样注意 net10.0 只能用 10.x（`Microsoft.AspNetCore.OpenApi 10.0.15`），Scalar.AspNetCore 3.4.3 有 net10.0 目标。
- **阶段 3 第 1 课已通过**（2026-12-08）：大C 作答 7 个 Minimal API 端点，7/7 全绿 0 警告。写法点评：练习 5/6 用 `FindById` 判空再调 `MarkDone/Remove`，逻辑正确但多查一次 + 忽略返回值；参考答案的 `service.MarkDone(id) ? NoContent() : NotFound()` 更简洁——可作为「复用方法返回值」的讲解点。真实服务器实测：`/scalar` 302 跳转正常、`/openapi/v1.json` 生成 5 条路径、增删改查 HTTP 状态码（200/201/204/404）全对。
- 补建 `TodoApiWeb.sln`（传统格式，大C 再次提醒缺解决方案）。测试服务器残留进程会占用 5000 端口——`dotnet run` 传端口要用 `ASPNETCORE_URLS` 环境变量（`--urls` 会被 `dotnet run` 吃掉），且测完务必 `Stop-Process` 清理。
- **阶段 3 第 2 课（配置与 Options）环境就绪**（2026-12-08）：新练习文件 `ConfigSetup.cs`（6 个 501 端点 + Options 类 + Configure 注册 = 8 检查点），只读 `AppSetup.cs` 加 `AddOptions()` + `builder.Services.AddTodoConfig(builder.Configuration)` 接线，`appsettings.json` 加 `TodoSettings` 节。`SelfTest.cs` 改为累计覆盖两课（第 1 课 7 条回归 + 第 2 课 8 条），共 15 项；环境变量覆盖用进程级 `SetEnvironmentVariable` + 另起 app 验证（finally 清除防污染）。双向验证通过：空答案 7 通过/8 未完成、填对 15/15 全绿 0 警告。讲解文档 `TodoApiWeb/CONFIGURE.md`，参考答案 `Solutions/Lesson8_ConfigSetup.cs.txt`。
- **设计模式**：贯穿项目同一课程目录下，自检应累计覆盖所有已学课（回归检查），不要因加新课而覆盖掉旧课的检查——这次就把第 1 课 7 条保留在第 2 课自检里了。
