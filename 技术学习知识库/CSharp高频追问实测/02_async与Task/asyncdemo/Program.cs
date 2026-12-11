Console.WriteLine($"主线程 ID = {Environment.CurrentManagedThreadId}");

Console.WriteLine("\n=== 1. async 方法 await 一个已完成的 Task ===");
var t1 = NoAwaitAsync();
Console.WriteLine($"  调用返回时 IsCompleted = {t1.IsCompleted}  ← 已跑完，没有异步");

Console.WriteLine("\n=== 2. async 方法 await 一个真会等的 Task ===");
var t2 = WithAwaitAsync();
Console.WriteLine($"  调用返回时 IsCompleted = {t2.IsCompleted}  ← 还没跑完，调用者没被卡住");
Console.WriteLine($"  主线程此刻还能继续干活，ID = {Environment.CurrentManagedThreadId}");
await t2;

async Task NoAwaitAsync()
{
    Console.WriteLine($"  开始，线程 {Environment.CurrentManagedThreadId}");
    await Task.CompletedTask;
    Console.WriteLine($"  结束，线程 {Environment.CurrentManagedThreadId}");
}

async Task WithAwaitAsync()
{
    Console.WriteLine($"  开始，线程 {Environment.CurrentManagedThreadId}");
    await Task.Delay(100);
    Console.WriteLine($"  恢复，线程 {Environment.CurrentManagedThreadId}");
}
