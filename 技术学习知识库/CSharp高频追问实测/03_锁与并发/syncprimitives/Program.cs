// ============================================================
// lock / Monitor / SemaphoreSlim 三者效果与区别实测
// 每个实验都打印可观察的结果：数字、异常、并发峰值
// ============================================================

Console.WriteLine("========== 实验 1：互斥保护效果 —— 四种写法跑同一个累加 ==========");
Console.WriteLine("  4 线程，每线程累加 20 万次，期望 800000\n");
CounterRun("无锁");
CounterRun("lock");
CounterRun("Monitor");
CounterRun("SemaphoreSlim(1,1)");
Console.WriteLine("  >> 三者都能保护共享状态（结果=期望）；无锁丢数据。互斥场景下三者等效。\n");

Console.WriteLine("========== 实验 2：TryEnter 超时 —— lock 做不到（会一直等）==========");
TryEnterTimeout();
Console.WriteLine("  >> lock 没有超时版本：拿不到锁就阻塞到天荒地老；TryEnter 能超时放弃。\n");

Console.WriteLine("========== 实验 3：Wait/Pulse 条件协作 —— 光靠 lock 写不出来 ==========");
WaitPulseDemo();
Console.WriteLine("  >> Wait 会『临时释放锁并挂起』，Pulse 唤醒 —— 这是条件变量协作，");
Console.WriteLine("     lock 语法本身没有这能力，必须显式调 Monitor.Wait/Pulse。\n");

Console.WriteLine("========== 实验 4：SemaphoreSlim 限流 —— 并发上限>1，lock 做不到 ==========");
await ThrottleDemo();
Console.WriteLine("  >> lock / Monitor 是互斥（同时只能 1 个）；SemaphoreSlim 计数可>1，能限流。\n");

Console.WriteLine("========== 实验 5：Monitor 线程绑定 —— 跨线程 Exit 抛异常 ==========");
ThreadAffinityDemo();
Console.WriteLine("  >> Monitor 有 thread affinity：谁 Enter 谁 Exit；SemaphoreSlim 不校验身份。\n");

Console.WriteLine("========== 实验 6：跨 await —— SemaphoreSlim 能，lock/Monitor 不能 ==========");
await AsyncLockDemo();
Console.WriteLine("  >> lock 块里 await 编译报 CS1996（见 lockbad 项目）；Monitor 跨 await 会");
Console.WriteLine("     在别的线程 Exit → SynchronizationLockException（见 concdemo 项目）。");
Console.WriteLine("     SemaphoreSlim 的 WaitAsync() 天生为异步设计，可安全跨 await。\n");

Console.WriteLine("========== 结论速记 ==========");
Console.WriteLine("  lock        = Monitor 的 try/finally 语法糖；进程内短期互斥，首选。");
Console.WriteLine("  Monitor     = 更底层；要超时(TryEnter)、条件协作(Wait/Pulse)时才用。");
Console.WriteLine("  SemaphoreSlim = 计数信号；限流(并发上限>1)或 async 里等锁时用。");


// ---------------- 实验 1：互斥对比 ----------------
static void CounterRun(string mode)
{
    long counter = 0;
    object gate = new();
    using var sem = new SemaphoreSlim(1, 1);
    const int threads = 4, loops = 200_000;

    var arr = new Thread[threads];
    for (int t = 0; t < threads; t++)
    {
        arr[t] = new Thread(() =>
        {
            for (int i = 0; i < loops; i++)
            {
                switch (mode)
                {
                    case "无锁":
                        counter++;
                        break;
                    case "lock":
                        lock (gate) { counter++; }
                        break;
                    case "Monitor":
                        Monitor.Enter(gate);
                        try { counter++; } finally { Monitor.Exit(gate); }
                        break;
                    case "SemaphoreSlim(1,1)":
                        sem.Wait();
                        try { counter++; } finally { sem.Release(); }
                        break;
                }
            }
        });
        arr[t].Start();
    }
    foreach (var th in arr) th.Join();

    long expected = (long)threads * loops;
    string flag = counter == expected ? "正确" : "丢数据 ←";
    Console.WriteLine($"  {mode,-20}：counter = {counter,8}（期望 {expected}）  {flag}");
}


// ---------------- 实验 2：TryEnter 超时 ----------------
static void TryEnterTimeout()
{
    object gate = new();
    using var holderReady = new ManualResetEventSlim(false);
    using var releaseHolder = new ManualResetEventSlim(false);

    // 后台线程持锁不放（注意 Monitor 可重入：必须换一个线程抢锁才能看到超时）
    var holder = new Thread(() =>
    {
        Monitor.Enter(gate);
        holderReady.Set();                     // 通知：锁已被我拿到
        releaseHolder.Wait();                  // 等主线程放行
        Monitor.Exit(gate);
    });
    holder.IsBackground = true;
    holder.Start();
    holderReady.Wait();                        // 确保后台线程已持锁

    Console.WriteLine("  后台线程已持锁，主线程尝试抢这把锁：");
    bool got = Monitor.TryEnter(gate, 150);    // 主线程等 150ms 拿不到就放弃
    Console.WriteLine($"  TryEnter(150ms) → {got}（false=超时放弃，线程没被卡死）");
    if (got) Monitor.Exit(gate);

    releaseHolder.Set();                       // 让后台线程释放锁
    holder.Join();
    Console.WriteLine("  换成 lock 写：{ ... } 会一直阻塞等待这把锁，无法设超时。");
}


// ---------------- 实验 3：Wait / Pulse ----------------
static void WaitPulseDemo()
{
    object box = new();
    bool hasProduct = false;
    string product = "";

    var consumer = new Thread(() =>
    {
        lock (box)
        {
            while (!hasProduct)
            {
                Console.WriteLine("  消费者：箱子空，Wait 释放锁并挂起…");
                Monitor.Wait(box);             // 释放锁 + 挂起，等 Pulse
            }
            Console.WriteLine($"  消费者：被唤醒，取到产品『{product}』");
        }
    });
    consumer.IsBackground = true;
    consumer.Start();
    Thread.Sleep(120);                         // 确保消费者先挂起

    lock (box)
    {
        product = "订单#42";
        hasProduct = true;
        Console.WriteLine("  生产者：放入产品，Pulse 唤醒等待的消费者");
        Monitor.Pulse(box);                    // 唤醒等待队列里的一个线程
    }
    consumer.Join();
}


// ---------------- 实验 4：限流 ----------------
static async Task ThrottleDemo()
{
    using var throttle = new SemaphoreSlim(3, 3);   // 最多 3 个并发
    int current = 0, peak = 0;

    async Task Work(int id)
    {
        await throttle.WaitAsync();           // 拿到名额才继续
        try
        {
            int c = Interlocked.Increment(ref current);
            int p;
            while (c > (p = Volatile.Read(ref peak)))
                Interlocked.CompareExchange(ref peak, c, p);
            Console.WriteLine($"  任务{id,2} 进入，当前并发 = {c}");
            await Task.Delay(120);            // 模拟干活
            Interlocked.Decrement(ref current);
        }
        finally { throttle.Release(); }        // 归还名额
    }

    await Task.WhenAll(Enumerable.Range(1, 10).Select(Work));
    Console.WriteLine($"  10 个任务跑完，实测并发峰值 = {peak}（上限设为 3）");
}


// ---------------- 实验 5：Monitor 线程绑定 ----------------
static void ThreadAffinityDemo()
{
    object gate = new();
    Monitor.Enter(gate);                       // 主线程获得锁
    Console.WriteLine("  主线程 Monitor.Enter 获得锁");

    Exception? captured = null;
    var other = new Thread(() =>
    {
        try { Monitor.Exit(gate); }            // 试图在别的线程释放
        catch (Exception ex) { captured = ex; }
    });
    other.Start();
    other.Join();

    Console.WriteLine($"  另一线程调用 Exit → {(captured is null ? "成功" : captured.GetType().Name)}");
    if (captured is not null)
        Console.WriteLine($"    消息：{captured.Message}");

    Monitor.Exit(gate);                        // 必须由主线程自己释放
    Console.WriteLine("  主线程自己 Exit → 成功");
}


// ---------------- 实验 6：异步等待 ----------------
static async Task AsyncLockDemo()
{
    using var sem = new SemaphoreSlim(1, 1);
    int counter = 0;

    async Task AddAsync(int id)
    {
        await sem.WaitAsync();                 // 异步等待，不占线程
        try
        {
            int old = counter;
            await Task.Delay(5);               // await 期间『持锁』也没事
            counter = old + 1;
            Console.WriteLine($"  异步任务{id} 完成累加");
        }
        finally { sem.Release(); }
    }

    await Task.WhenAll(Enumerable.Range(1, 6).Select(AddAsync));
    Console.WriteLine($"  异步累加结果 = {counter}（期望 6）—— SemaphoreSlim 安全跨 await");
}
