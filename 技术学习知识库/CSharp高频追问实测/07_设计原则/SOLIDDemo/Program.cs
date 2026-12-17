Console.WriteLine("========== 实验 1：违反 DIP —— 硬编码 new，换实现要改业务类 ==========");
var bad = new BadOrderService();
Console.WriteLine($"  当前用 MySQL：{bad.SaveOrder("ORD-1")}");
Console.WriteLine("  需求变了：要改用 PostgreSQL → 必须打开 BadOrderService 源码改 new 那一行，重新编译");
Console.WriteLine("  业务类被『钉死』在具体实现上 —— 这就是编译期依赖指向了实现细节");
Console.WriteLine();

Console.WriteLine("========== 实验 2：遵守 DIP —— 依赖抽象，实现可插拔 ==========");
// 同一个 GoodOrderService，注入不同的实现，业务代码一行不改
var good1 = new GoodOrderService(new MySqlRepository());
var good2 = new GoodOrderService(new PostgreSqlRepository());
Console.WriteLine($"  注入 MySQL：    {good1.SaveOrder("ORD-2")}");
Console.WriteLine($"  注入 PostgreSQL：{good2.SaveOrder("ORD-2")}");
Console.WriteLine("  业务类只认 IOrderRepository 接口，不关心背后是哪种数据库");
Console.WriteLine("  —— 这正是 DIP：编译期依赖指向抽象，运行时才决定具体实现");
Console.WriteLine();

Console.WriteLine("========== 实验 3：DIP 不等于 DI —— 两个都做/只做一半会怎样 ==========");
// 情形A：只遵守 DIP（依赖接口），但自己 new —— 是抽象但没有注入
var dipOnly = new DipOnlyService();
Console.WriteLine($"  只 DIP 不 DI（内部 new 实现）：{dipOnly.Save("X")}  ← 能换接口但换起来仍要改代码");
// 情形B：注入了具体实现，不是接口 —— 是 DI 但没 DIP
var diOnly = new DiOnlyService(new MySqlRepository());
Console.WriteLine($"  只 DI 不 DIP（注入具体类）：  {diOnly.Save("X")}  ← 注入了，但仍绑死在 MySql");
// 情形C：两个都做 —— 构造函数注入接口
var both = new BothService(new PostgreSqlRepository());
Console.WriteLine($"  DIP + DI 都做（构造注入接口）：{both.Save("X")}  ← 松耦合、可替换、可测试");
Console.WriteLine();

Console.WriteLine("========== 实验 4：违反 SRP —— 一个『上帝类』身兼数职 ==========");
var god = new GodClass();
god.ProcessOrder("ORD-3");   // 业务 + 校验 + 持久化 + 发邮件 + 记日志挤在一个类里
Console.WriteLine("  变更理由数一数：改金额规则、改邮箱格式、改数据库、改日志格式……都会动到同一个类");
Console.WriteLine("  → 一个类有多个『变更理由』= 违反 SRP 的信号");
Console.WriteLine();

Console.WriteLine("========== 实验 5：按 SRP 拆分 —— 每个类只有一个变更理由 ==========");
var validator = new OrderValidator();
var repository = new MySqlRepository();
var notifier = new EmailNotifier();
var logger = new ConsoleLogger();
var clean = new CleanOrderService(validator, repository, notifier, logger);
clean.ProcessOrder("ORD-3");
Console.WriteLine("  拆成：校验 / 仓储 / 通知 / 日志 / 编排，各自独立，改一个不影响其他");
Console.WriteLine("  注：构造函数 4 个参数已是『代码气味』预警——再多就该考虑是否还有职责没拆");
Console.WriteLine();

Console.WriteLine("========== 实验 6：构造函数参数是 SRP 的探测器 ==========");
Console.WriteLine("  GodClass：0 个参数，但 5 个职责藏在内部 new —— 参数少不代表职责少！");
Console.WriteLine("  CleanOrderService：4 个参数，看着多，但职责单一（编排）");
Console.WriteLine("  结论：参数多是信号，但不是唯一信号；要看『变更理由』而非数参数");
Console.WriteLine();

// ---------------- 实验 1、2：DIP ----------------
interface IOrderRepository { string Save(string orderId); }

class MySqlRepository : IOrderRepository
{
    public string Save(string orderId) => $"[MySQL] 已保存 {orderId}";
}

class PostgreSqlRepository : IOrderRepository
{
    public string Save(string orderId) => $"[PostgreSQL] 已保存 {orderId}";
}

// 违反 DIP：高层业务类直接依赖低层具体实现
class BadOrderService
{
    private readonly MySqlRepository _repo = new();   // 编译期钉死在 MySql
    public string SaveOrder(string id) => _repo.Save(id);
}

// 遵守 DIP：依赖抽象接口，具体实现从外面注入
class GoodOrderService(IOrderRepository repo)
{
    public string SaveOrder(string id) => repo.Save(id);
}

// ---------------- 实验 3：DIP 与 DI 的四种组合 ----------------
// 只 DIP 不 DI：依赖接口，但自己在内部 new
class DipOnlyService
{
    private readonly IOrderRepository _repo = new MySqlRepository();
    public string Save(string id) => _repo.Save(id);
}

// 只 DI 不 DIP：注入了，但注入的是具体类
class DiOnlyService(MySqlRepository repo)
{
    public string Save(string id) => repo.Save(id);
}

// DIP + DI 都做：构造函数注入接口（现代标准写法）
class BothService(IOrderRepository repo)
{
    public string Save(string id) => repo.Save(id);
}

// ---------------- 实验 4：违反 SRP 的上帝类 ----------------
class GodClass
{
    public string ProcessOrder(string id)
    {
        // 校验
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("订单号为空");
        // 持久化
        string saved = new MySqlRepository().Save(id);
        // 发邮件
        var email = $"订单 {id} 已处理";
        // 记日志
        Console.WriteLine($"  [LOG] 处理订单 {id}");
        return $"{saved}；邮件：{email}";
    }
}

// ---------------- 实验 5：按 SRP 拆分 ----------------
interface IValidator { void Validate(string id); }
class OrderValidator : IValidator
{
    public void Validate(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("订单号为空");
    }
}

interface INotifier { string Notify(string id); }
class EmailNotifier : INotifier
{
    public string Notify(string id) => $"邮件：订单 {id} 已处理";
}

interface ILogger { void Log(string msg); }
class ConsoleLogger : ILogger
{
    public void Log(string msg) => Console.WriteLine($"  [LOG] {msg}");
}

// 编排者：只负责「按流程调用」，只有一个变更理由（流程本身变了）
class CleanOrderService(
    IValidator validator,
    IOrderRepository repo,
    INotifier notifier,
    ILogger logger)
{
    public string ProcessOrder(string id)
    {
        validator.Validate(id);
        string saved = repo.Save(id);
        string notice = notifier.Notify(id);
        logger.Log($"订单 {id} 处理完成");
        return $"{saved}；{notice}";
    }
}
