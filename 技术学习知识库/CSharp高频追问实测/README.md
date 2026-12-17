# C# 高频追问实测笔记

> 大C 在对话里连续追问的 C# 底层问题，全部用**官方文档核实 + 可运行实验**验证过。
> 每组结论都是「先查微软 Learn 确认术语，再写控制台程序跑出真实输出」。
> 实验代码原在临时目录，2026-12-11 归档进本目录，避免被系统清理丢失。

## 怎么用

每个子目录是一个独立的 .NET 10 控制台项目，**各带一个传统格式 `.sln`**（和主课程项目一致，VS 打开有完整生成菜单）。两种跑法：

```bash
# 命令行：进目录直接跑
cd <某个实验目录>
dotnet run -c Release

# VS：打开该目录下的 .sln，F5 运行 / 生成菜单重新生成
dotnet build <某个实验目录>/xxx.sln
```

> 注意：`lockbad` 是**故意编译失败**的反面教材（`lock` 块里 `await` → CS1996），跑 `dotnet build` 看编译器报错即可，别指望它能运行。`ifaceconflict` 能正常运行（演示类引用调不到默认方法、强转接口可区分）。

> 注：`perfcompare` / `gcdemo` 耗时数字受机器核数影响，重点看**相对倍数**而非绝对值。

---

## 目录索引

| 目录 | 对应主题 | 实验内容 |
|---|---|---|
| `01_LINQ延迟执行/linqdemo` | 延迟执行 vs 物化 | `yield return` 模拟 SQL，打印执行次数与源数据变化 |
| `02_async与Task/asyncdemo` | async 是否异步、await 是否阻塞 | 线程 ID 证明方法暂停、线程不阻塞、续体换线程 |
| `02_async与Task/taskdemo` | Task.Run / WhenAll / ValueTask | 线程起点差异、并发耗时、内存分配字节数 |
| `02_async与Task/perfcompare` | WhenAll 压测 | I/O 与 CPU 两类场景，Release 多轮取平均 |
| `03_锁与并发/concdemo` | lock / SemaphoreSlim / Dictionary | 锁跨线程抛异常、无锁累加丢数据、并发字典对比 |
| `03_锁与并发/lockbad` | lock + await | 编译错误 CS1996（反面教材） |
| `03_锁与并发/syncprimitives` | lock / Monitor / SemaphoreSlim 三者对比 | 六组实测：互斥累加数字、TryEnter 超时、Wait/Pulse 协作、限流峰值=3、跨线程 Exit 异常、跨 await |
| `04_GC与内存/gcdemo` | 分代 / LOH / GC.Collect / 泄漏 | 对象晋升、85,000 字节阈值、强加 Gen2 回收、静态集合泄漏 |
| `05_Dispose与资源释放/disposedemo` | using / Dispose / 连接池 / finalizer | using 展开 try/finally、Dispose 不释放托管内存、写锁阻塞、兜底清理 |
| `05_Dispose与资源释放/asyncdisposedemo` | IDisposable vs IAsyncDisposable | 签名对比、using/await using 各调谁、异步不阻塞、sync-over-async 阻塞、双接口官方模式、只实现异步接口的风险 |
| `06_面向对象/oopdemo` | 继承 / 组合 / 多态 vs 重载 | 企鹅被迫会飞、编译期重载 vs 运行期重写的经典陷阱 |
| `06_面向对象/ifacedemo` | 多接口 / 抽象类 / 接口默认实现 | 一个对象多视角、抽象类混装成员、默认方法只能通过接口引用调 |
| `06_面向对象/ifaceconflict` | 接口默认方法冲突 | 两个接口同名默认方法，类引用调用 CS1061，强转接口可区分 |
| `07_设计原则/SOLIDDemo` | DIP / SRP | DIP 违反与遵守、DI+DIP 四种组合、上帝类与 SRP 拆分 |
| `08_DI与IoC/DIDemo` | IoC vs DI / 构造注入 vs 属性注入 | 真实容器跑三种注入方式、多构造函数选择规则、Service Locator 反模式 |

---

## 一、ref / out / in 与 ref 返回

- 三者都能和别的修饰符共用在**同一个方法的不同参数**上。
- 口诀：**ref 可进可出、out 进来时空出去必满、in 只读不碰**。
- `in` 适合大型 struct：传地址不复制，避开值类型复制成本。
- `ref return` 只能返回生命周期长于方法的对象（字段、数组元素、ref 参数、静态变量），**不能返回局部变量**。
- `in` 与 `ref return` 本质都是"传地址不复制"，共同敌人是大 struct 的复制开销。

## 二、值类型 / 引用类型 与 struct / class

- **值类型不一定在栈上**——它存在"被声明的地方"：局部变量随栈帧、类字段/数组元素随对象在堆、装箱进堆、闭包/async 捕获搬到堆。
- 引用类型要分开看：**对象数据在堆，引用变量本身遵循和值类型一样的规则**（局部在栈、字段在堆）。
- `ref struct`（如 `Span<T>`）是唯一强制只能在栈上的。
- `struct` vs `class` 的根本区别是**值 vs 引用**（赋值复制整份 vs 复制地址），其余差异都从这里长出来。
- 选择标准是**语义**不是性能：像"一个值"用 struct，像"有身份的对象"用 class。

## 三、string 不可变性

一切特性的源头都是**不可变**：

- 不可变 → 可安全共享 → **驻留池**（字面量自动进池，`Intern` 别乱用，池里的字符串永不被 GC）
- 不可变 → 拼接只能造新的 → 循环拼接 O(n²)，需 **StringBuilder**（内部可变缓冲区）
- 不可变 → 哈希码稳定可缓存 → 天生适合做 **Dictionary 的 Key**

C# 里字符串 `==` 和 `Equals` 等价（string 把 `==` 重载成按内容比较，与 Java 不同）。

## 四、LINQ：IEnumerable / 延迟执行 / 物化

因果链：`IEnumerable<T>` 只是"可逐个取"的契约 → 所以能只记配方不执行 → 所以每次枚举都重跑。

- `IEnumerable<T>` **不代表数据已在内存**（数据库查询、文件流、无限序列都行）。
- 延迟执行：写 `Where/Select` 不执行；`foreach/ToList/Count/First` 才执行。
- 判断口诀：**返回序列的多半延迟，返回单个值或快照的多半立即**。
- 物化（`ToList()`）：一次查询拿结果，之后 0 次查询；代价是**快照**（看不到后续数据变化）+ 一次性装入内存。
- 重复枚举是 EF Core 常见性能坑（CA1851），解法就是物化一次。
- 术语对照：deferred / immediate execution、materialization、multiple enumerations 都是官方词；"配方/下锅/装盘"是比喻。官方还细分 streaming / non-streaming。

## 五、async / await 四问

- `async` 不等于开新线程——方法同步执行到第一个**未完成**的 await 才让出；没 await 就是同步方法（CS1998 警告）。
- `await` **暂停的是方法不是线程**：控制权返回调用者，线程去干别的活；续体（continuation）在哪个线程恢复取决于 `SynchronizationContext`（UI 回原线程，控制台/ASP.NET Core 在线程池）。
- CPU 密集型不靠 async（它不创造线程），要靠 `Task.Run` / `Parallel.ForEach` 做**多核并行**；别在 ASP.NET 请求里滥用 `Task.Run`。
- `.Result` 三宗罪：阻塞线程、UI/旧 ASP.NET 下死锁、异常包成 `AggregateException`。正道是 **async all the way**。

## 六、Task.Run / WhenAll / ValueTask

- 直接调 async：在**调用者线程**跑到第一个 await；`Task.Run`：从第一行就在**线程池线程**。
- 两者解决不同问题：async 为 **scalability**（等待不占线程），Task.Run 为 **offloading**（把活挪到别的线程）。
- 反模式：把同步方法用 Task.Run 包一层假装异步——只是把阻塞从一个线程挪到另一个。
- `WhenAll`：打包多个 Task，全部完成才完成；并发等待不阻塞、不额外造线程；异常聚合。**组合器（combinator）**还有 `WhenAny`。
- 实测（28 核，Release）：I/O 串行 813ms → WhenAll 204ms；CPU 串行 232ms → Task.Run 单独 235ms（无效）→ Task.Run+WhenAll 60ms。
- `Task` 是 class、`ValueTask` 是 struct：同步完成时后者零分配（实测 10000 次 720KB vs 0）。但官方立场是**默认用 Task**，只有热点路径测出瓶颈才用 ValueTask；它只能 await 一次、不能并发 await。

## 七、lock / SemaphoreSlim / Dictionary 并发

- `lock` 块内不能 `await` → **编译错误 CS1996**。根因是 `lock`（即 Monitor）**线程绑定**（thread-affine），跨线程 `Monitor.Exit` 抛 `SynchronizationLockException`。
- 异步锁用 `new SemaphoreSlim(1,1)` + `WaitAsync()` + `finally` 里 `Release()`。
- `Semaphore` vs `SemaphoreSlim`：前者是 Win32 内核对象的薄包装，可命名、跨进程、无异步等待；后者纯 CLR 实现、仅进程内、有 `WaitAsync`、支持取消令牌、快。**进程内要 await 一律用 Slim**。两者都不校验线程身份、都不保证公平。
- `Dictionary` 官方明确"多读可以、并发写必须自己同步"。实测 8 轮并发写：5 轮抛 `IndexOutOfRangeException`、3 轮**静默丢数据**、0 轮完整。解法：`ConcurrentDictionary` / 自己加锁 / `ImmutableDictionary`。
- `ConcurrentDictionary.GetOrAdd(key, factory)` 的 factory **可能执行多次**，有副作用要小心。

## 七·补、三者场景对比（syncprimitives 六组实测）
- **互斥场景三者等效**：4 线程×20 万累加，无锁丢到 226352，`lock`/`Monitor`/`SemaphoreSlim(1,1)` 都精确 = 800000。默认选 `lock`（最简单的语法糖）。
- **lock 是语法糖**：编译器展开为 `Monitor.Enter` + `try/finally` 里 `Monitor.Exit`。要底层的额外能力才直接用 Monitor。
- **Monitor 独有能力**：`TryEnter(超时)` 拿不到锁就返回 false（实测被别人占锁→False，不卡死；lock 无超时版只能干等）；`Wait/Pulse/PulseAll` 条件变量协作（实测消费者 Wait 释放锁挂起→生产者 Pulse→唤醒取货）。⚠️ **官方没有 "deadlock detection/死锁探测" 这个术语**——TryEnter 只是超时放弃，不是探测死锁。
- **Monitor 线程绑定**：`Monitor` 有 thread affinity，跨线程 `Exit` 抛 `SynchronizationLockException`（实测），谁 Enter 谁 Exit。⚠️ Monitor **可重入**：同一线程能重复 Enter，所以测超时必须换另一个线程抢，否则总是成功。
- **SemaphoreSlim 计数可 >1**：`new SemaphoreSlim(3,3)` 实测 10 任务并发峰值正好 = 3（限流），这是互斥锁（上限 1）做不到的；计数到 0 时 Wait 阻塞，Release 归还，`CurrentCount` 看余量。官方称它 "lightweight"、单应用内推荐、不强制线程身份（可跨线程 Release，与 Monitor 相反）。
- **跨 await**：`lock` 里 await → CS1996 编译错；`SemaphoreSlim.WaitAsync()` 天生为异步设计，实测安全跨 await。
- 选型：普通互斥用 lock；要超时/条件协作用 Monitor；要限流(>1)或 async 等锁用 SemaphoreSlim。

## 八、GC 与内存

- 分 Gen0/1/2 是因为"大部分对象活不过 Gen0"——GC 只频繁扫最便宜的那一小撮。只有 GC 能提升对象代数。
- LOH（≥ **85,000 字节**）逻辑上算 Gen2、只在 Gen2 回收时清理；默认不压缩、用空闲列表复用，怕碎片化。缓解：`ArrayPool<T>`、`GCSettings.LargeObjectHeapCompactionMode`。
- **别频繁 `GC.Collect()`**：默认是完全阻塞式 Gen2 全堆回收。实测 10 轮平均——自然分配 447µs/轮（Gen2 回收 3 次），每次 Collect 1074µs/轮（强加 200 次 Gen2）。官方：生产环境不应显式调用。
- 托管 = GC 自动管；非托管 = 手动管（句柄/流/连接），GC 只管包装对象、不知怎么清理资源，所以要 `using`。
- 有 GC ≠ 不泄漏：对象仍被 **GC Root** 引用链拴住就收不掉。常见：静态集合、未取消的事件订阅、Timer、闭包捕获、非托管资源未 Dispose。判断靠"GC 后存活内存是否持续上涨"，工具用 dotnet-trace / VS 内存分析器。

## 九、using / Dispose

- `using` 是编译器生成的 `try/finally`，保证 `Dispose` 一定被调用（正常/异常路径都跑）。`using var`（C# 8+）在当前作用域结束释放。
- **Dispose 不释放任何托管内存**——官方原话"释放托管对象关联的实际内存，始终是 GC 的职责"。它只释放非托管资源（句柄、连接、锁）。
- 数据库连接：对象只是壳，`Close/Dispose` 是把物理连接**归还连接池**不是断开。不及时归还会池耗尽（SQL Server 默认 100）、锁不释放、`database is locked`。原则是 **Open late, dispose early**。
- `IDisposable` 配合 GC：Dispose 是确定性主路径、finalizer 是兜底，`GC.SuppressFinalize` 避免重复清理。`Dispose(bool disposing)` 的 false 分支不能碰其他托管对象。Dispose 必须幂等。现代推荐用 `SafeHandle` 代替自己写终结器。

## 九·补、IDisposable vs IAsyncDisposable
- 签名：`void Dispose()` vs `ValueTask DisposeAsync()`（是 **ValueTask 不是 Task**）。配 `using / using var` vs `await using / await using var`。官方：using 编译出等价于 try/finally 的 IL；await using = try/finally + await DisposeAsync()。
- 异步的价值在"不占线程"：实测 await 刷缓冲 200ms 期间主线程让出（端到端 214ms，主线程没堵）；同步 Dispose 里 `.GetAwaiter().GetResult()` 强行等 → 实测退出 using 卡 155ms。⚠️ **"同步 Dispose 会死锁"不是官方原话**——using-objects / implementing-disposeasync 页没这句；这是 sync-over-async 通用原则：控制台无 SynchronizationContext 只阻塞，UI 线程/老 ASP.NET 有上下文才死锁。
- **双接口官方模式（最容易写错）**：`Dispose()` → `Dispose(true)` + `GC.SuppressFinalize(this)`；`DisposeAsync()` → `await DisposeAsyncCore().ConfigureAwait(false)` → **`Dispose(false)`** → `GC.SuppressFinalize(this)`。异步路径传 **false 不是 true**——官方原话：Core 已异步清掉托管资源，再 Dispose(true) 会同步重复释放。非密封类要提供 `protected virtual ValueTask DisposeAsyncCore()` 供子类覆写。
- ⚠️ 官方警告：只实现 IAsyncDisposable 不实现 IDisposable，消费者若只调 Dispose（只认同步接口）→ DisposeAsync 永不触发 → **资源泄漏**。所以两类清理需求都有时两个接口都实现。
- 选型：清理本身涉及异步 I/O（异步刷缓冲、优雅关连接、异步提交/回滚事务）→ IAsyncDisposable；否则 IDisposable 够用。

## 十、继承 / 组合 / 多态 / 重载

- 继承是 **is-a**、组合是 **has-a**（官方分类）；接口是 **can-do**。
- 官方建议优先组合（有专文 "Favor Composition Over Inheritance" + CA1501 限制继承深度 >4）：继承紧耦合、脆弱基类、编译时定死、C# 只能单继承。该用继承的场景：真 is-a、层次浅、要全局改基类。
- **重载 = 编译时多态**（看变量声明类型），**重写 = 运行时多态**（看对象实际类型）。官方明确区分，别混着叫。
- 经典陷阱：override 的方法不算"在派生类声明"，编译器先在派生类自己声明的方法里找重载。结果 `t.DoWork(5)` 可能调到 `DoWork(double)` 而非 override 的 `DoWork(int)`。教训：**别让 overload 和 override 同名**。

## 十一、接口与抽象类（2026-12-11）

- 类**只能继承一个基类，但能实现多个接口**——这是官方给的单继承替代方案。一个对象多个"视角"，`is` 判断全 True。
- **抽象类能包含非抽象方法**：官方原文"抽象类还可以包含实现的方法、属性、字段"。可以有字段、构造函数、普通方法、virtual 方法 + abstract 方法。可以一个抽象成员都没有（只是禁止实例化）。不能 `sealed abstract`。
- **接口从 C# 8.0 起能包含默认实现**（方法体写进接口），目的是给老接口加方法不 breaking（向后兼容）。
- 最大的坑：官方明确"类不会自动获得接口的方法，**变量必须是接口类型**"。实测 `p.Log()` 编译错误 CS1061，`((ILogger)p).Log()` 才行。两个接口同名默认方法时，类引用调不到，但转成各自接口引用能分别调用。
- 默认方法天然是 virtual，类写同名 public 方法可覆盖。接口默认实现**不能有实例字段、无状态**，替代不了抽象类。

## 十二、IoC / DI 三问（2026-12-11 最新一轮）

- **IoC vs DI**：官方原话「DI 是一种实现 IoC 的技术 (a technique for achieving IoC)」。IoC = 原则/目标（把「谁创建依赖」的控制权交给外部），DI = 落地它的手法之一。IoC ≠ DI：事件、回调、模板方法也反转控制权，但不叫 DI。
- **构造函数注入 vs 属性注入**：构造注入 = 必需依赖、字段 readonly、创建即完整、不可能半初始化；属性注入 = 可选依赖、public setter 可随时改、可能半初始化、忘了填运行时 null 炸裂。**实测内置容器注册了依赖也不填属性**——官方把它列进「需换第三方容器才支持」清单。
- **为何 ASP.NET Core 默认构造注入**：依赖写进签名 → 显式（签名即依赖清单）+ 编译期强制（忘了注入编不过）+ readonly 不可变 + 创建即完整 → 官方结论「这样生成的类更容易测试」（测试直接 new 传假依赖，不拖容器）。现实理由：内置容器原生只支持构造注入，零额外成本。反面对照 Service Locator：依赖藏在方法内捞 → 签名看不出、测试拖着容器 → 官方劝退。
- 多构造函数选择规则（官方）：选「参数都能被解析、且参数最多」的那个；若两个同样「都能解析且参数一样多」→ 抛异常，绝不瞎猜。

---

## 术语 vs 比喻（保留给复习时对照）

几轮里反复强调分清**官方术语**和**为易懂加的比喻**：

| 我的比喻 | 官方术语 |
|---|---|
| 配方 / 食谱 | 查询对象、表达式树 |
| 下锅 / 装盘 | 执行查询、materialization |
| 快照 | ⚠️ 官方此处说 materialized collection；snapshot 在 EF Core 另有含义（snapshot change tracking） |
| 暂停方法 | suspend the method / suspension point |
| 续体 | continuation |
| 扔给线程池 | 将工作排入线程池队列（offloading） |
| 谁上锁谁解锁 | thread-affine；跨线程抛 SynchronizationLockException |
| 换零件 | 运行时选择后端（组合） |
| 涟漪 / 波及 | ripples to consumers（脆弱基类） |
| 壳 | 官方说"连接对象引用物理连接" |
| 谁说了算 / 控制权交出去 | Inversion of Control（IoC） |
| 把依赖递进去 | Dependency Injection（DI） |
| 出生即完整 / 缺一条腿 / 半初始化 | 比喻；官方说 constructed with all dependencies / readonly fields |
| 依赖清单 | 构造函数签名（explicit dependencies principle） |
| 谁上锁谁解锁 / 线程绑定 | thread affinity；跨线程 Exit 抛 SynchronizationLockException |
| 临时放手等待 | Monitor.Wait（释放锁并挂起，进 waiting queue） |
| 打招呼叫醒 | Monitor.Pulse / PulseAll（移到 ready queue） |
| ⚠️ 死锁探测 | ❌ 非官方；官方只有 deadlocks（锁外部对象的风险）+ TryEnter 超时，无 "detection" 机制 |
| 暂时借条 / 名额 | 比喻；官方说 semaphore count / CurrentCount / Wait 递减 Release 递增 |
| 让出线程 / 不堵线程 | 比喻；官方说 await 释放控制权、continuation 在线程池恢复 |
| ⚠️ 同步 Dispose 会死锁 | ❌ 非官方原话；是 sync-over-async 通用原则，需 SynchronizationContext 才死锁 |
| 兜底 | 比喻；官方说 finalizer 是 non-deterministic fallback |

**判断是不是官方术语的方法**：能去 `learn.microsoft.com` 搜到的（deferred execution、LOH、CS1996、is-a/has-a、compile-time/run-time polymorphism、backward compatibility、Inversion of Control、Dependency Injection、constructor/property injection、Service Locator、thread affinity、Monitor.Wait/Pulse、TryEnter、SemaphoreSlim、lightweight、DisposeAsyncCore、SuppressFinalize、await using、ValueTask）就是；搜不到的画面感说法都是比喻。
