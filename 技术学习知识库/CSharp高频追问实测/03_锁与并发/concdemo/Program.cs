using System.Collections.Concurrent;

Console.WriteLine($"主线程 ID = {Environment.CurrentManagedThreadId}\n");

// ---------- 实验 1：Monitor 锁跨 await ----------
Console.WriteLine("=== 实验1：Monitor 锁跨 await（模拟 lock 块里 await）===");
object gate = new();
Console.WriteLine($"  获得锁的线程：{Environment.CurrentManagedThreadId}");
Monitor.Enter(gate);
await Task.Yield();   // 强制让出，续体通常会换线程
Console.WriteLine($"  准备释放锁的线程：{Environment.CurrentManagedThreadId}");
try { Monitor.Exit(gate); Console.WriteLine("  释放成功（碰巧没换线程）"); }
catch (SynchronizationLockException ex)
{
    Console.WriteLine($"  💥 {ex.GetType().Name}: {ex.Message}");
}

// ---------- 实验 2：SemaphoreSlim 异步锁 ----------
Console.WriteLine("\n=== 实验2：10 个任务并发改共享计数 ===");
await CounterDemo(useGate: false);
await CounterDemo(useGate: true);

// ---------- 实验 3：Dictionary 并发写 ----------
Console.WriteLine("\n=== 实验3：并发写 Dictionary vs ConcurrentDictionary（各 8 轮，每轮 5000 次）===");
await DictDemo(concurrent: false);
await DictDemo(concurrent: true);

static async Task CounterDemo(bool useGate)
{
    int counter = 0;
    using var gate = new SemaphoreSlim(1, 1);
    var tasks = Enumerable.Range(0, 10).Select(_ => Task.Run(async () =>
    {
        if (useGate) await gate.WaitAsync();
        try
        {
            int before = counter;
            await Task.Delay(10);     // 制造线程切换，放大竞态
            counter = before + 1;
        }
        finally { if (useGate) gate.Release(); }
    }));
    await Task.WhenAll(tasks);
    Console.WriteLine($"  {(useGate ? "SemaphoreSlim 锁" : "无锁            ")}：counter = {counter}（期望 10）");
}

static async Task DictDemo(bool concurrent)
{
    const int n = 5000;
    int ok = 0, threw = 0, lost = 0;
    string? firstEx = null;
    for (int round = 0; round < 8; round++)
    {
        try
        {
            if (concurrent)
            {
                var d = new ConcurrentDictionary<int, int>();
                await Task.WhenAll(Enumerable.Range(0, n).Select(i => Task.Run(() => d[i] = i)));
                if (d.Count == n) ok++; else lost++;
            }
            else
            {
                var d = new Dictionary<int, int>();
                await Task.WhenAll(Enumerable.Range(0, n).Select(i => Task.Run(() => d[i] = i)));
                // TODO 
                //var gate = new object();
                //await Task.WhenAll(Enumerable.Range(0, n).Select(i => Task.Run(() =>
                //{
                //    lock (gate)
                //    {
                //        d[i] = i;
                //    }
                //})));
                if (d.Count == n) ok++; else lost++;
            }
        }
        catch (Exception ex)
        {
            threw++;
            firstEx ??= ex.GetType().Name;
        }
    }
    string name = concurrent ? "ConcurrentDictionary" : "Dictionary         ";
    Console.WriteLine($"  {name}：完整 {ok} 轮 / 抛异常 {threw} 轮 / 静默丢失 {lost} 轮" + (firstEx is null ? "" : $" （首个异常：{firstEx}）"));
}
