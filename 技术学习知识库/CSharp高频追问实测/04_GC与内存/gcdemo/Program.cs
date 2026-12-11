using System.Diagnostics;

var resident = new List<byte[]>();
for (int i = 0; i < 25; i++) resident.Add(new byte[1_000_000]);  // 25MB 常驻 → Gen2
GC.Collect();
Console.WriteLine($"基线：Gen0={GC.CollectionCount(0)}, Gen1={GC.CollectionCount(1)}, Gen2={GC.CollectionCount(2)}");

const int rounds = 10;
const int perRound = 20;

// A：自然分配，不主动 GC
long t0 = Stopwatch.GetTimestamp();
int a2Before = GC.CollectionCount(2), a0Before = GC.CollectionCount(0);
for (int r = 0; r < rounds; r++) Allocate(perRound, false);
long usA = (Stopwatch.GetTimestamp() - t0) * 1_000_000 / Stopwatch.Frequency / rounds;
int a2 = GC.CollectionCount(2) - a2Before, a0 = GC.CollectionCount(0) - a0Before;

// B：每次分配都 GC.Collect()
t0 = Stopwatch.GetTimestamp();
int b2Before = GC.CollectionCount(2), b0Before = GC.CollectionCount(0);
for (int r = 0; r < rounds; r++) Allocate(perRound, true);
long usB = (Stopwatch.GetTimestamp() - t0) * 1_000_000 / Stopwatch.Frequency / rounds;
int b2 = GC.CollectionCount(2) - b2Before, b0 = GC.CollectionCount(0) - b0Before;

Console.WriteLine("\n=== 每轮分配 20MB，跑 10 轮取平均 ===");
Console.WriteLine($"自然分配（不主动 GC）：{usA,7} µs/轮  |  Gen0 回收 {a0,3} 次  Gen2 回收 {a2,3} 次");
Console.WriteLine($"每次都 GC.Collect() ：{usB,7} µs/轮  |  Gen0 回收 {b0,3} 次  Gen2 回收 {b2,3} 次");
Console.WriteLine($"→ 慢 {usB / Math.Max(1, usA)} 倍，且把 {b2} 次昂贵的 Gen2 全堆回收强加给了程序");
GC.KeepAlive(resident);

static void Allocate(int n, bool collect)
{
    for (int i = 0; i < n; i++)
    {
        var chunk = new byte[1_000_000];
        chunk[0] = 1;
        if (collect) GC.Collect();
    }
}
