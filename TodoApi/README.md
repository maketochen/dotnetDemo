# 阶段 2 · 第一课：控制台待办管理器（内存版 / EF Core 版）

这是贯穿项目 `TodoApi` 的**第 1 版**。从这里开始，你不再是做孤立的语法练习题，而是写一个会"长大"的真实项目——后面每一阶段都给它加一层。

**这一版分两步走：**
- **第一步（已完成）**：内存版 `TodoService`，数据存在 `List<T>` 里，关掉程序就没了。
- **第二步（当前）**：EF Core 版 `SqliteTodoService`，数据存在 `todos.db` 文件里，关掉程序还在。

## 这一课学什么

| 新概念 | 说明 |
|---|---|
| **项目分层** | 界面（Program）、业务（Service）、数据（Model）各管各的 |
| **接口与实现分离** | `ITodoService` 定契约，两个实现各写各的 |
| **★ 换实现不换接口** | 界面和接口一个字不改，只换底层——分层的价值亲眼可见 |
| **★ EF Core（ORM）** | 现代 .NET 访问数据库的标准方式，不手写 SQL |
| **DbContext / DbSet** | `DbContext` 是数据库会话，`DbSet<T>` 对应一张表 |
| **变更跟踪 + SaveChanges** | 改对象属性，EF Core 自动生成 UPDATE/DELETE |
| **LINQ 变 SQL** | 你第二课学的 LINQ，在这里直接翻译成数据库查询 |
| **NuGet 包** | `dotnet add package` 引入第三方库 |

> 为什么用 EF Core 而不是手写 ADO.NET？因为**现代项目都这么写**。ADO.NET 是底层原理（了解即可），EF Core 才是日常工具。这一课用现代写法，把你已掌握的 LINQ 直接迁移过来。

## 文件结构

```
TodoApi/
├── TodoApi.sln             ← 解决方案（给 VS 用的容器）
├── TodoApi.csproj          ← 项目文件（含 EF Core.Sqlite 包引用）
├── Program.cs              ← 界面层：菜单 + 输入（已写好，只读）
├── Models/
│   ├── TodoItem.cs         ← 数据实体：一条待办的形状（已写好，只读）
│   └── TodoDbContext.cs    ← ★ EF Core 核心：数据库会话 + 表（已写好，只读）
├── Services/
│   ├── ITodoService.cs     ← 接口：契约（已写好，只读）
│   ├── TodoService.cs      ← 内存版实现（第一步已完成，作对照）
│   └── SqliteTodoService.cs ← ★ 你写代码的地方（7 个 TODO，EF Core 版）
├── SelfTest.cs             ← 自动批改（只读）
└── README.md               ← 本文档
```

## 怎么学

1. 打开 `Services/SqliteTodoService.cs`，在 7 个 TODO 处用 EF Core 写实现。文件顶部有写法套路。
2. 项目根目录运行：

   ```
   dotnet run --test
   ```

   底部显示 7 条批改结果（测的是 EF Core 版）。测试会用临时数据库，测完清掉。

3. 全绿后，玩真的持久化管理器：

   ```
   dotnet run --sqlite
   ```

   试试 `add 买菜` → `list`，然后 **quit 退出，再运行一次 `dotnet run --sqlite`** 敲 `list`——数据还在！这就是持久化。

   （对比：`dotnet run` 是内存版，退出数据就没了。两种实现同用一个界面。）

4. 卡住了看 `../Solutions/Lesson6_SqliteTodoService.cs.txt` 的参考答案（建议先自己想 20 分钟）。

## 关键知识点

### EF Core 写法套路（每个方法都这样）
```csharp
using var db = new TodoDbContext();   // 打开一次数据库会话
var items = db.Todos.Where(...).ToList();  // 用 LINQ 查询（翻译成 SQL）
db.Todos.Add(item);                   // 增
db.SaveChanges();                     // ★ 增/改/删后必须保存，查询不用
```

### 变更跟踪（EF Core 的魔法）
```csharp
var item = db.Todos.FirstOrDefault(t => t.Id == id);
item.IsDone = true;        // 你只是改了对象属性
db.SaveChanges();          // EF Core 记得你改过，自动生成 UPDATE ... WHERE Id = @id
```
不需要手写 SQL，也不需要 `ExecuteNonQuery`——EF Core 替你做了。

### LINQ 直接变 SQL（你第二课的技能复用）
| 你写的 C# | EF Core 翻译成 |
|---|---|
| `db.Todos.ToList()` | `SELECT * FROM Todos` |
| `db.Todos.Where(t => !t.IsDone)` | `SELECT ... WHERE IsDone = 0` |
| `db.Todos.FirstOrDefault(t => t.Id == 1)` | `SELECT ... WHERE Id = 1 LIMIT 1` |
| `db.Todos.Count()` | `SELECT COUNT(*) FROM Todos` |

### 关于连接池和建表
- `TodoDbContext` 里 `Data Source=todos.db;Pooling=False`：`Pooling=False` 防止连接句柄占用导致 `SelfTest` 删库时报 `IOException`。
- 构造函数里的 `db.Database.EnsureCreated()`：表不存在就自动建，不用手写 `CREATE TABLE`。

## 为什么要分层（这一课会亲眼看到）

`Program.cs` 里只有一行区别：
```csharp
ITodoService service = args.Contains("--sqlite")
    ? new SqliteTodoService()   // EF Core + 数据库
    : new TodoService();        // 内存 List
```

界面代码、接口定义、数据实体——**一个字都没改**，只换了实现。以后换 PostgreSQL、换 SQL Server，还是这个套路：改 `DbContext` 配置，Service 的业务代码不动。

## 本次毕业线

- [ ] `dotnet run --test` 显示 7/7 全绿，0 警告
- [ ] `dotnet run --sqlite` 能增删改查
- [ ] **退出程序再启动，数据还在**（持久化的核心证据）
- [ ] 能说清"EF Core 相比手写 ADO.NET 好在哪"

过了这一关，下一课进入 **Web API**——把这个命令行待办管理器变成真正的 HTTP 服务（阶段 3）。
