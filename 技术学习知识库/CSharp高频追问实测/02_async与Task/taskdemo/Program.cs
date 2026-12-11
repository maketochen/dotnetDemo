using System.Diagnostics;

Console.WriteLine($"主线程 ID = {Environment.CurrentManagedThreadId}");

Console.WriteLine("\n=== 1A 直接调用 async 方法 ===");
var a = WorkAsync("直接调用");
Console.WriteLine($"  调用完，主线程还能干活，ID = {Environment.CurrentManagedThreadId}");
await a;

Console.WriteLine("\n=== 1B 用 Task.Run 包裹 ===");
var b = Task.Run(() => WorkAsync("Task.Run"));
Console.WriteLine($"  调用完，主线程还能干活，ID = {Environment.CurrentManagedThreadId}");
await b;

async Task WorkAsync(string label)
{
    Console.WriteLine($"  [{label}] 开始，线程 {Environment.CurrentManagedThreadId}");
    await Task.Delay(50);
    Console.WriteLine($"  [{label}] 恢复，线程 {Environment.CurrentManagedThreadId}");
}

Console.WriteLine("\n=== 2 Task.WhenAll 并发 vs 串行 ===");
var sw = Stopwatch.StartNew();
await Work(1, 150); await Work(2, 150); await Work(3, 150);
Console.WriteLine($"  串行三个 150ms 任务：{sw.ElapsedMilliseconds} ms");
sw.Restart();
var results = await Task.WhenAll(Work(1, 150), Work(2, 150), Work(3, 150));
Console.WriteLine($"  WhenAll 三个 150ms 任务：{sw.ElapsedMilliseconds} ms，结果 {string.Join(",", results)}");

async Task<int> Work(int id, int ms) { await Task.Delay(ms); return id; }

Console.WriteLine("\n=== 3 Task vs ValueTask 分配（10000 次同步完成）===");
long before = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 10000; i++) { Task<int> t = Task.FromResult(i); }
long after = GC.GetAllocatedBytesForCurrentThread();
Console.WriteLine($"  Task.FromResult 分配：{after - before:N0} bytes");
before = GC.GetAllocatedBytesForCurrentThread();
for (int i = 0; i < 10000; i++) { ValueTask<int> v = new(i); }
after = GC.GetAllocatedBytesForCurrentThread();
Console.WriteLine($"  new ValueTask<int> 分配：{after - before:N0} bytes");
