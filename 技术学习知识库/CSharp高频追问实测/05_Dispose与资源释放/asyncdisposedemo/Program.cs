// ============================================================
// IDisposable vs IAsyncDisposable 实测
// 用真实输出看到：签名差异、using/await using 展开、异步清理不阻塞、双接口官方模式
// ============================================================

using System.Diagnostics;

Console.WriteLine("========== 实验 1：两个接口的方法签名 ==========");
Console.WriteLine($"  IDisposable        → void   {nameof(IDisposable.Dispose)}()");
Console.WriteLine($"  IAsyncDisposable   → ValueTask {nameof(IAsyncDisposable.DisposeAsync)}()");
Console.WriteLine("  >> 官方：Dispose() 返回 void；DisposeAsync() 返回 ValueTask（非 Task）。\n");

Console.WriteLine("========== 实验 2：using / await using 各调谁 ==========");
using (var sync = new SyncTracer("同步资源"))
{
    Console.WriteLine("  在 using 块内干活...");
}
Console.WriteLine("  >> 离开 using → 调 Dispose()（同步）\n");

await using (var asyncRes = new AsyncTracer("异步资源"))
{
    Console.WriteLine("  在 await using 块内干活...");
}
Console.WriteLine("  >> 离开 await using → 调 DisposeAsync() 并 await 它（异步）\n");

Console.WriteLine("========== 实验 3：异步清理到底『异步』在哪 —— 不占主线程 ==========");
Console.WriteLine($"  主线程 ID = {Environment.CurrentManagedThreadId}");
var sw = Stopwatch.StartNew();
await using (var slow = new SlowAsyncCleanup("慢连接"))
{
    Console.WriteLine("  干活中（清理会花 200ms 异步刷缓冲区）...");
}
sw.Stop();
Console.WriteLine($"  主线程未被阻塞：await 期间回去干别的；端到端耗时 {sw.ElapsedMilliseconds}ms\n");

Console.WriteLine("========== 实验 4：同步 Dispose 里强行等异步清理 → 阻塞线程 ==========");
Console.WriteLine($"  主线程 ID = {Environment.CurrentManagedThreadId}");
var sw2 = Stopwatch.StartNew();
using (var blocker = new SyncOverAsync("假装同步清理"))
{
    Console.WriteLine("  干活中...");
}
sw2.Stop();
Console.WriteLine($"  退出 using 卡了 {sw2.ElapsedMilliseconds}ms —— Dispose() 里 .GetAwaiter().GetResult() 把线程堵住了");
Console.WriteLine("  >> 控制台无 SynchronizationContext，只『阻塞』；UI 线程/老 ASP.NET 有上下文时会『死锁』。");
Console.WriteLine("  >> 注意：官方 using-objects / implementing-disposeasync 文档并未写『同步 Dispose 会死锁』，");
Console.WriteLine("     这是 sync-over-async 的通用原则，别当成这两个接口的官方原话。\n");

Console.WriteLine("========== 实验 5：同时实现两个接口的官方模式 ==========");
Console.WriteLine("--- 走同步路径：using ---");
using (var dual = new DualResource("两条路"))
{
    Console.WriteLine("  同步用法干活...");
}
Console.WriteLine("--- 走异步路径：await using ---");
await using (var dual = new DualResource("两条路"))
{
    Console.WriteLine("  异步用法干活...");
}
Console.WriteLine("  >> 官方模式：Dispose() → Dispose(true)+SuppressFinalize");
Console.WriteLine("             DisposeAsync() → await DisposeAsyncCore()+Dispose(false)+SuppressFinalize");
Console.WriteLine("  >> 关键：异步路径传 false，避免把 Core 里已异步清掉的托管资源再同步清一遍（重复释放）。\n");

Console.WriteLine("========== 实验 6：只实现 IAsyncDisposable 的坑 ==========");
var only = new AsyncOnly();
Console.WriteLine($"  对象是 IDisposable 吗：{only is IDisposable}  / 是 IAsyncDisposable 吗：{only is IAsyncDisposable}");
ConsumeAsIDisposable(only);
await ConsumeAsAsyncDisposable(only);
Console.WriteLine("  >> 官方警告：只实现 IAsyncDisposable 不实现 IDisposable，消费者若只调 Dispose 会导致资源泄漏。\n");

Console.WriteLine("========== 结论速记 ==========");
Console.WriteLine("  IDisposable      = void Dispose()          + using / using var");
Console.WriteLine("  IAsyncDisposable = ValueTask DisposeAsync()+ await using / await using var");
Console.WriteLine("  清理本身要异步 I/O（刷缓冲/优雅关连接/提交事务）→ 用 IAsyncDisposable");
Console.WriteLine("  两类需求都有 → 两个接口都实现，按官方模式复用 DisposeAsyncCore + Dispose(false)");
Console.WriteLine("  using = try/finally（官方：编译器发出等价 IL）；await using = try/finally + await DisposeAsync");


// ---------------- 本地函数（必须在类型声明之前，否则 CS8803）----------------
static void ConsumeAsIDisposable(object obj)
{
    if (obj is IDisposable d)
    {
        d.Dispose();
        Console.WriteLine("  消费者只认 IDisposable → 调到 Dispose() 了");
    }
    else
    {
        Console.WriteLine("  消费者只认 IDisposable → 不是 IDisposable，Dispose 根本不会被调用（泄漏风险）");
    }
}

static async Task ConsumeAsAsyncDisposable(object obj)
{
    if (obj is IAsyncDisposable ad)
    {
        await ad.DisposeAsync();
        Console.WriteLine("  消费者认 IAsyncDisposable → 调到 DisposeAsync() 了，清理成功");
    }
}


// ---------------- 类型定义 ----------------
class SyncTracer(string name) : IDisposable
{
    public void Dispose() => Console.WriteLine($"  [{name}] Dispose() 被调用");
}

class AsyncTracer(string name) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await Task.Delay(20);
        Console.WriteLine($"  [{name}] DisposeAsync() 被调用（异步，耗时 20ms）");
    }
}

class SlowAsyncCleanup(string name) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        Console.WriteLine($"  [{name}] DisposeAsync 开始：await 刷缓冲区（200ms），主线程已让出");
        await Task.Delay(200);
        Console.WriteLine($"  [{name}] DisposeAsync 完成");
    }
}

class SyncOverAsync(string name) : IDisposable
{
    public void Dispose()
    {
        // 反模式：同步方法里强行等异步清理
        FlushAsync().GetAwaiter().GetResult();
        Console.WriteLine($"  [{name}] Dispose 结束（线程被堵了 150ms）");
    }

    private async Task FlushAsync()
    {
        await Task.Delay(150);
    }
}

// 官方「同时实现两个接口」模式
class DualResource(string name) : IDisposable, IAsyncDisposable
{
    private bool _disposed;

    public void Dispose()
    {
        Console.WriteLine($"  [{name}] Dispose() → Dispose(true)");
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        Console.WriteLine($"  [{name}] DisposeAsync() → await DisposeAsyncCore()");
        await DisposeAsyncCore().ConfigureAwait(false);
        Console.WriteLine($"  [{name}] 然后 Dispose(false)");
        Dispose(disposing: false);          // 关键：传 false
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;
        _disposed = true;
        if (disposing)
        {
            Console.WriteLine($"  [{name}]   Dispose(true)：同步释放托管资源");
        }
        else
        {
            Console.WriteLine($"  [{name}]   Dispose(false)：非托管/兜底，托管资源已由 Core 异步清掉");
        }
    }

    protected virtual async ValueTask DisposeAsyncCore()
    {
        await Task.Delay(30);
        Console.WriteLine($"  [{name}]   DisposeAsyncCore()：异步释放托管资源完成");
    }
}

class AsyncOnly : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await Task.Delay(10);
        Console.WriteLine("  [AsyncOnly] DisposeAsync() 清理完成");
    }
}
