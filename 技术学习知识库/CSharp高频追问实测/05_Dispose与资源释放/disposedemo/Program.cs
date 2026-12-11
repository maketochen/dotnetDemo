using Microsoft.Data.Sqlite;

Console.WriteLine("========== 实验 1：using 是不是 try/finally 的语法糖 ==========");
using (var t = new Tracer("正常路径"))
{
    Console.WriteLine("  正常执行中...");
}
Console.WriteLine("  ↑ 离开 using 块，Dispose 立刻被调用");

try
{
    using (var t = new Tracer("异常路径"))
    {
        Console.WriteLine("  执行中抛异常...");
        throw new InvalidOperationException("boom");
    }
}
catch (InvalidOperationException)
{
    Console.WriteLine("  异常被 catch 了 —— 注意 Dispose 日志在 catch 之前就打印了");
}
Console.WriteLine();

Console.WriteLine("========== 实验 2：Dispose 会不会释放托管内存 ==========");
var weak = CreateHolderAndDispose();   // 方法返回后，holder 的强引用自然消失
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();
Console.WriteLine($"  方法返回 + GC 之后 → IsAlive = {weak.IsAlive}  ← 这时对象才被回收");
Console.WriteLine("  结论：Dispose 只清理非托管资源；托管对象的内存始终由 GC 在对象不可达时回收");
Console.WriteLine();

Console.WriteLine("========== 实验 3：数据库连接不释放的真实后果 ==========");
string dbPath = Path.Combine(Path.GetTempPath(), "pooltest.db");
string cs = $"Data Source={dbPath};Pooling=True;Default Timeout=1";
if (File.Exists(dbPath)) File.Delete(dbPath);

// A：一个连接拿住写锁，用 using 正常释放 → 锁随之释放
using (var c = new SqliteConnection(cs))
{
    c.Open();
    var cmdA = c.CreateCommand();
    cmdA.CommandText = "CREATE TABLE IF NOT EXISTS T(X INT); BEGIN EXCLUSIVE; INSERT INTO T VALUES(1);";
    cmdA.ExecuteNonQuery();
}
Console.WriteLine("  A 用 using：退出作用域后，写锁随 Rollback 释放");

using (var c2 = new SqliteConnection(cs))
{
    c2.Open();
    var cmd2 = c2.CreateCommand();
    cmd2.CommandText = "INSERT INTO T VALUES(2);";
    try
    {
        cmd2.ExecuteNonQuery();
        Console.WriteLine("  A 之后第二个连接写入 → 成功（锁已释放）");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  A 之后第二个连接写入 → 💥 {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
    }
}

// B：连接开事务但不 Dispose、不提交 → 写锁一直占着
// 用全新的独立文件 + Pooling=False，避免与 A 的残留状态互相干扰
string dbPath2 = Path.Combine(Path.GetTempPath(), "pooltest2.db");
if (File.Exists(dbPath2)) File.Delete(dbPath2);
string csNoPool = $"Data Source={dbPath2};Pooling=False;Default Timeout=1";
using (var init = new SqliteConnection(csNoPool))
{
    init.Open();
    var cmdInit = init.CreateCommand();
    cmdInit.CommandText = "CREATE TABLE T(X INT);";
    cmdInit.ExecuteNonQuery();
}
var leaked = new SqliteConnection(csNoPool);
leaked.Open();
var cmdHold = leaked.CreateCommand();
cmdHold.CommandText = "BEGIN EXCLUSIVE; INSERT INTO T VALUES(3);";
cmdHold.ExecuteNonQuery();   // 拿到写锁，故意不释放

using (var c3 = new SqliteConnection(csNoPool))
{
    c3.Open();
    var cmd3 = c3.CreateCommand();
    cmd3.CommandText = "INSERT INTO T VALUES(4);";
    try
    {
        cmd3.ExecuteNonQuery();
        Console.WriteLine("  B 不释放：第二个连接写入 → 成功（没锁住）");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  B 不释放：第二个连接写入 → 💥 {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
    }
}
leaked.Close();     // 归还连接，事务回滚，锁释放
leaked.Dispose();
Console.WriteLine("  B 归还连接后，锁才释放");
Console.WriteLine("  结论：连接对象看似只是个壳，背后占着物理连接、文件句柄、事务锁 —— 不及时归还，别人就被阻塞");
Console.WriteLine();

Console.WriteLine("========== 实验 4：Dispose 与 GC/终结器的配合 ==========");
TestDispose(dispose: true);
Console.WriteLine("  A 上面没有「终结器执行」日志 → SuppressFinalize 生效，不重复清理");
TestDispose(dispose: false);
Console.WriteLine("  B 上面出现了「终结器执行」日志 → 兜底成功，但时间点完全由 GC 决定");

// ---------- 辅助方法 / 类型 ----------
static WeakReference CreateHolderAndDispose()
{
    var holder = new ResourceHolder();
    var weak = new WeakReference(holder);
    holder.Dispose();
    Console.WriteLine($"  Dispose 之后，强引用还在 → IsAlive = {weak.IsAlive}  ← 对象还活着，10MB 还在");
    return weak;
}

static void TestDispose(bool dispose)
{
    var r = new FinalizableResource(dispose ? "调用Dispose" : "忘记Dispose");
    if (dispose) r.Dispose();
    // 方法返回，r 的强引用消失
}

class Tracer(string name) : IDisposable
{
    public void Dispose() => Console.WriteLine($"  [{name}] Dispose 被调用，线程 {Environment.CurrentManagedThreadId}");
}

class ResourceHolder : IDisposable
{
    public byte[] Buffer = new byte[10_000_000];
    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // 模拟释放非托管资源：只做清理标记，Buffer 是托管内存，不归我管
        Console.WriteLine("  Dispose：非托管资源已释放（模拟），Buffer 这 10MB 仍由 GC 管");
    }
}

class FinalizableResource(string name) : IDisposable
{
    public void Dispose()
    {
        Console.WriteLine($"  [{name}] Dispose 执行 —— 确定性清理");
        GC.SuppressFinalize(this);
    }

    ~FinalizableResource()
    {
        Console.WriteLine($"  [{name}] 终结器执行 —— 非确定性兜底清理");
    }
}
