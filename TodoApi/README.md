# 阶段 2 · 第一课：控制台待办管理器（内存版 / SQLite 版）

这是贯穿项目 `TodoApi` 的**第 1 版**。从这里开始，你不再是做孤立的语法练习题，而是写一个会"长大"的真实项目——后面每一阶段都给它加一层。

**这一版分两步走：**
- **第一步（已完成）**：内存版 `TodoService`，数据存在 `List<T>` 里，关掉程序就没了。
- **第二步（当前）**：SQLite 版 `SqliteTodoService`，数据存在 `todos.db` 文件里，关掉程序还在。

## 这一课学什么

| 新概念 | 说明 |
|---|---|
| **项目分层** | 界面（Program）、业务（Service）、数据（Model）各管各的 |
| **接口与实现分离** | `ITodoService` 定契约，两个实现各写各的 |
| **★ 换实现不换接口** | 界面和接口一个字不改，只换底层——分层的价值亲眼可见 |
| **NuGet 包** | 第一次 `dotnet add package` 引入第三方库（`Microsoft.Data.Sqlite`） |
| **原生 SQL** | CREATE / INSERT / SELECT / UPDATE / DELETE / COUNT |
| **参数化查询** | `@id` 占位符防 SQL 注入，后端安全基本功 |
| **ADO.NET 五步曲** | 建连接 → 打开 → 建命令 → 设 SQL → 执行 |
| **持久化** | 数据从内存搬到数据库文件，跨进程存活 |

> 语法用的还是前四课的东西，新的是**真实项目的工具链和组织方式**。

## 文件结构

```
TodoApi/
├── TodoApi.sln             ← 解决方案（给 VS 用的容器）
├── TodoApi.csproj          ← 项目文件（含 Microsoft.Data.Sqlite 包引用）
├── Program.cs              ← 界面层：菜单 + 输入（已写好，只读）
├── Models/
│   └── TodoItem.cs         ← 数据层：一条待办的形状（已写好，只读）
├── Services/
│   ├── ITodoService.cs     ← 接口：契约（已写好，只读）
│   ├── TodoService.cs      ← 内存版实现（第一步已完成，作对照）
│   └── SqliteTodoService.cs ← ★ 你写代码的地方（7 个 TODO，SQLite 版）
├── SelfTest.cs             ← 自动批改（只读）
└── README.md               ← 本文档
```

## 怎么学

1. 打开 `Services/SqliteTodoService.cs`，在 7 个 TODO 处写 SQL 实现。文件顶部有「ADO.NET 五步曲」模板，照着套。
2. 项目根目录运行：

   ```
   dotnet run --test
   ```

   底部显示 7 条批改结果（测的是 SQLite 版）。测试会自动建一个临时数据库，测完清掉，不污染你的数据。

3. 全绿后，玩真的持久化管理器：

   ```
   dotnet run --sqlite
   ```

   试试 `add 买菜` → `list`，然后 **quit 退出，再运行一次 `dotnet run --sqlite`** 敲 `list`——数据还在！这就是持久化。

   （对比：`dotnet run` 是内存版，退出数据就没了。两种实现同用一个界面。）

4. 卡住了看 `../Solutions/Lesson5_SqliteTodoService.cs.txt` 的参考答案（建议先自己想 20 分钟）。

## 关键知识点

### 连接字符串与连接池
```
Data Source=todos.db;Pooling=False
```
- `Data Source` 指向数据库文件，不存在时 SQLite 自动创建。
- `Pooling=False` 关掉连接池——否则连接 `Dispose()` 后句柄还留在池里，文件被占用，`SelfTest` 想删库重来会报 `IOException`。这是实战中真实会踩的坑。

### ADO.NET 五步曲（每个方法都这个套路）
```csharp
using var conn = new SqliteConnection(ConnectionString);  // 1. 连接
conn.Open();                                              // 2. 打开
using var cmd = conn.CreateCommand();                     // 3. 命令
cmd.CommandText = "SELECT ... WHERE Id = @id;";           // 4. SQL
cmd.Parameters.AddWithValue("@id", id);                   //    （参数化）
using var reader = cmd.ExecuteReader();                   // 5. 执行
```

### 三种执行方式
| 方法 | 用在 | 返回 |
|---|---|---|
| `ExecuteNonQuery()` | INSERT / UPDATE / DELETE | 受影响行数（`>0` 表示成功） |
| `ExecuteReader()` | SELECT 多行 | `SqliteDataReader`，逐行读 |
| `ExecuteScalar()` | SELECT 单个值（COUNT、last_insert_rowid） | `object`，需转型 |

### 参数化查询（安全重点）
```csharp
// ❌ 千万别这样——SQL 注入
cmd.CommandText = $"SELECT * FROM Todos WHERE Id = {id}";

// ✅ 正确——占位符 + 参数
cmd.CommandText = "SELECT * FROM Todos WHERE Id = @id;";
cmd.Parameters.AddWithValue("@id", id);
```

## 为什么要分层（这一课会亲眼看到）

`Program.cs` 里只有一行区别：
```csharp
ITodoService service = args.Contains("--sqlite")
    ? new SqliteTodoService()   // 数据库
    : new TodoService();        // 内存
```

界面代码、接口定义、数据模型——**一个字都没改**，只换了实现。以后换 EF Core、换 PostgreSQL，还是这个套路。这就是分层的价值。

## 本次毕业线

- [ ] `dotnet run --test` 显示 7/7 全绿，0 警告
- [ ] `dotnet run --sqlite` 能增删改查
- [ ] **退出程序再启动，数据还在**（持久化的核心证据）
- [ ] 能说清"参数化查询为什么防注入"

过了这一关，下一课进入 **Web API**——把这个命令行待办管理器变成真正的 HTTP 服务（阶段 3）。
