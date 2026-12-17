// ============================================================
// DI / IoC 三问实测
//   1. DI 和 IoC 有什么区别？
//   2. 构造函数注入和属性注入有什么区别？
//   3. 为什么 ASP.NET Core 默认构造函数注入？
// 全部用真实的 Microsoft.Extensions.DependencyInjection 容器跑。
// ============================================================

using Microsoft.Extensions.DependencyInjection;

Console.WriteLine("========== 实验 1：IoC 是『谁说了算』，DI 是『怎么把依赖递进去』 ==========");

// A. 正控：依赖由类自己 new —— 类内部说了算
var hard = new OrderServiceHardCoded();
Console.WriteLine($"  正控（内部 new EmailSender）：{hard.PlaceOrder()}");
Console.WriteLine("  想换成短信？→ 必须打开 OrderServiceHardCoded 源码，改 new 那一行，重新编译。\n");

// B. 反转：依赖由外部容器 new 好，从构造函数递进来 —— 外部说了算
Console.WriteLine($"  反转 + 容器注册 EmailSender：{RunWith<EmailSender>()}");
Console.WriteLine($"  反转 + 容器注册 SmsSender ：{RunWith<SmsSender>()}");
Console.WriteLine("  OrderService 源码一行没改，只改了『注册』，行为就变了 —— 控制权被交出去了。\n");
Console.WriteLine("  >> 官方定义：『DI 是实现 IoC 的一种技术 (a technique for achieving IoC)』");
Console.WriteLine("  >> IoC = 原则/目标（把控制权反转给外部）；DI = 落地这个原则的具体手法之一。");
Console.WriteLine("  >> 控制反转不等于 DI：事件、模板方法、回调也都是 IoC，但它们不叫 DI。\n");

Console.WriteLine("========== 实验 2：构造函数注入 vs 属性注入 ==========");

// 用内置容器同时注册两种服务
var services = new ServiceCollection();
services.AddTransient<IMessageSender, EmailSender>();
services.AddTransient<ConstructorInjectedService>();
services.AddTransient<PropertyInjectedService>();
services.AddTransient<MultiCtorService>();
using var provider = services.BuildServiceProvider();

// 构造函数注入：解析出来就是完整可用的
var ctor = provider.GetRequiredService<ConstructorInjectedService>();
Console.WriteLine($"  构造函数注入 → 解析即用：{ctor.BuildReport()}");
Console.WriteLine($"  依赖字段是 readonly：外部改不了，对象『出生即完整』\n");

// 属性注入：内置容器根本不会帮你填属性
var prop = provider.GetRequiredService<PropertyInjectedService>();
Console.WriteLine($"  属性注入 → 同样注册了 IMessageSender，结果：{prop.BuildReport()}");
Console.WriteLine("  >> 内置容器不填充属性！属性注入被官方列进『需换第三方容器才支持』清单。");
Console.WriteLine("  >> 属性是 public setter，谁都能随时改，对象可能长期处于『半初始化』状态。\n");

// 手动补救属性注入
prop.Sender = new SmsSender();
Console.WriteLine($"  手动给属性赋值后：{prop.BuildReport()}");
Console.WriteLine("  >> 属性注入表达的是『可选依赖』；构造函数注入表达的是『必需依赖』。\n");

Console.WriteLine("========== 实验 3：为什么 ASP.NET Core 默认构造函数注入 ==========");

// 3.1 构造函数签名 = 显式依赖清单
var deps = typeof(ConstructorInjectedService).GetConstructors()[0]
    .GetParameters().Select(p => p.ParameterType.Name);
Console.WriteLine($"  3.1 显式依赖原则：看构造函数就知道它需要 [{string.Join(", ", deps)}]");
Console.WriteLine("      —— 依赖写在签名上，编译器逼你提供，不可能『忘了注入』。\n");

// 3.2 多个构造函数时容器的选择规则（官方：选参数都能被解析、且参数最多的那个）
var ambiguous = provider.GetRequiredService<MultiCtorService>();
Console.WriteLine($"  3.2 多个构造函数：容器选了『参数都能解析且最多』的那个 → {ambiguous.Who()}");
Console.WriteLine("      （若两个构造函数同样『都能解析且参数一样多』→ 容器直接抛异常，绝不瞎猜）\n");

// 3.3 service locator 反模式对比
var hidden = new ServiceLocatorService(provider);
Console.WriteLine($"  3.3 反模式 Service Locator：依赖藏在方法内部去容器里捞 → {hidden.BuildReport()}");
Console.WriteLine("      签名上看不出依赖，测试时必须拖着整个容器 —— 官方明确劝退。\n");

Console.WriteLine("  >> 官方给的理由：优先用构造函数参数获取依赖，因为『这样生成的类更容易测试』。");
Console.WriteLine("  >> 构造函数注入 = 必需 + 只读 + 创建即完整 + 依赖显式 + 内置容器原生支持。");
Console.WriteLine("  >> 这就是框架默认它的原因：可测试、可维护、无需额外组件。\n");

Console.WriteLine("========== 结论速记 ==========");
Console.WriteLine("  IoC 是『把控制权交给外部』的原则；DI 是『从外部把依赖递进来』的实现手法。");
Console.WriteLine("  构造注入 = 必需依赖、readonly、创建即完整、内置容器支持、默认首选。");
Console.WriteLine("  属性注入 = 可选依赖、可改写、可能半初始化、内置容器不支持、需第三方容器。");
Console.WriteLine("  ASP.NET Core 默认构造注入：依赖显式易测试 + 对象不可变 + 零额外成本。");

static string RunWith<TImpl>() where TImpl : class, IMessageSender
{
    var s = new ServiceCollection();
    s.AddTransient<IMessageSender, TImpl>();
    s.AddTransient<OrderServiceInjected>();
    using var p = s.BuildServiceProvider();
    return p.GetRequiredService<OrderServiceInjected>().PlaceOrder();
}

// ---------------- 类型定义 ----------------

interface IMessageSender { string Send(string msg); }

class EmailSender : IMessageSender
{
    public string Send(string msg) => $"[邮件] {msg}";
}

class SmsSender : IMessageSender
{
    public string Send(string msg) => $"[短信] {msg}";
}

// 实验 1：正控 —— 类自己决定依赖
class OrderServiceHardCoded
{
    private readonly IMessageSender _sender = new EmailSender();
    public string PlaceOrder() => _sender.Send("订单已下单");
}

// 实验 1：反转 —— 依赖从构造函数递进来
class OrderServiceInjected(IMessageSender sender)
{
    public string PlaceOrder() => sender.Send("订单已下单");
}

// 实验 2/3：构造函数注入（readonly + 必需）
class ConstructorInjectedService
{
    private readonly IMessageSender _sender;
    public ConstructorInjectedService(IMessageSender sender) => _sender = sender;
    public string BuildReport() => _sender.Send("周报已生成");
}

// 实验 2：属性注入（可写 + 可选）
class PropertyInjectedService
{
    public IMessageSender? Sender { get; set; }
    public string BuildReport() => Sender?.Send("周报已生成") ?? "[失败] Sender 是 null，属性没被容器注入";
}

// 实验 3.2：多个构造函数
class MultiCtorService
{
    private readonly string _who;
    public MultiCtorService() => _who = "无参构造函数";
    public MultiCtorService(IMessageSender sender) => _who = "带 IMessageSender 的构造函数";
    public string Who() => _who;
}

// 实验 3.3：Service Locator 反模式
class ServiceLocatorService(IServiceProvider provider)
{
    public string BuildReport()
    {
        var sender = provider.GetRequiredService<IMessageSender>();
        return sender.Send("周报已生成（依赖藏在内部捞）");
    }
}
