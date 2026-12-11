using System.Diagnostics;

const int n = 4;
const int delayMs = 200;
long sink = 0;

Console.WriteLine($"CPU 逻辑核心数：{Environment.ProcessorCount}");
Console.WriteLine($"配置：{n} 个任务，I/O 模拟每个延迟 {delayMs}ms，CPU 每个约千万次循环");
Console.WriteLine("每场景跑 5 轮，丢弃第 1 轮预热，取后 4 轮平均（Release 模式）\n");

// ---------- 被测操作 ----------
async Task<long> IoAsync(int id) { await Task.Delay(delayMs); return id; }

static long CpuWork(int seed)
{
    long sum = 0;
    for (long i = 0; i < 300_000_000; i++) sum += (i ^ seed) & 0xF;
    return sum;
}

static async Task<double> MeasureAsync(Func<Task> action, int rounds = 5)
{
    var times = new List<double>();
    for (int i = 0; i < rounds; i++)
    {
        var sw = Stopwatch.StartNew();
        await action();
        sw.Stop();
        times.Add(sw.Elapsed.TotalMilliseconds);
    }
    return times.Skip(1).Average();
}

// ---------- I/O 密集型（等待为主）----------
var ioSerial = await MeasureAsync(async () =>
{
    for (int i = 0; i < n; i++) await IoAsync(i);
});

var ioWhenAll = await MeasureAsync(async () =>
{
    var tasks = Enumerable.Range(0, n).Select(IoAsync).ToArray();
    var r = await Task.WhenAll(tasks);
});

var ioTaskRun = await MeasureAsync(async () =>
{
    var tasks = Enumerable.Range(0, n).Select(i => Task.Run(() => IoAsync(i))).ToArray();
    await Task.WhenAll(tasks);
});

// ---------- CPU 密集型（真在算）----------
var cpuSync = await MeasureAsync(() =>
{
    for (int i = 0; i < n; i++) sink += CpuWork(i);
    return Task.CompletedTask;
});

var cpuRunSerial = await MeasureAsync(async () =>
{
    for (int i = 0; i < n; i++) sink += await Task.Run(() => CpuWork(i));
});

var cpuRunParallel = await MeasureAsync(async () =>
{
    var tasks = Enumerable.Range(0, n).Select(i => Task.Run(() => CpuWork(i))).ToArray();
    var r = await Task.WhenAll(tasks);
    sink += r.Sum();
});

// ---------- 输出 ----------
void Line(string name, double ms, string note) =>
    Console.WriteLine($"{name,-28} {ms,9:N0} ms   {note}");

Console.WriteLine("【I/O 密集型】等 4 个 200ms 的异步操作");
Line("串行 await ×4", ioSerial, "≈ 4×200 = 800ms");
Line("WhenAll 并发", ioWhenAll, "≈ 最慢那个 200ms");
Line("Task.Run 包 I/O + WhenAll", ioTaskRun, "多绕一层线程池，无收益");

Console.WriteLine("\n【CPU 密集型】4 个各算 3 亿次");
Line("同步串行", cpuSync, "全部压在调用线程");
Line("Task.Run 串行 await", cpuRunSerial, "换线程但仍一个算");
Line("Task.Run + WhenAll", cpuRunParallel, "分散到多核并行");

Console.WriteLine($"\n校验和（防止被优化掉）：{sink}");
