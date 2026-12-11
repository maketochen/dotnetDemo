Console.WriteLine("========== 实验 1：一个类实现多个接口 ==========");
var duck = new Duck();
duck.Fly();
duck.Swim();
duck.Quack();

// 同一个对象，可以从多个接口"视角"使用
ICanFly flyer = duck;
ICanSwim swimmer = duck;
ICanQuack quacker = duck;
Console.WriteLine($"  同一对象三种视角，实际类型都是：{flyer.GetType().Name}");
Console.WriteLine($"  flyer 同时能当 swimmer 吗？{flyer is ICanSwim}");
Console.WriteLine($"  duck 同时是三种接口吗？{duck is ICanFly && duck is ICanSwim && duck is ICanQuack}");
Console.WriteLine();

Console.WriteLine("========== 实验 2：抽象类含非抽象方法 ==========");
Animal dog = new Dog("旺财");
dog.Sleep();   // 非抽象、非虚 —— 直接继承来用
dog.Eat();     // 虚方法 —— 子类可重写，这里用基类版本
dog.Speak();   // 抽象方法 —— 子类必须实现
Console.WriteLine("  抽象类里同时有：字段、构造函数、普通方法、虚方法、抽象方法");
Console.WriteLine("  new Animal() 会编译报错（抽象类不能实例化）");
Console.WriteLine();

Console.WriteLine("========== 实验 3：接口默认实现（C# 8+）==========");
// Service 类一个方法都没写，照样能"用"日志功能
ILogger plain = new PlainService();
plain.Log("通过接口引用调用 → 走接口的默认实现");
plain.Warn("同样走默认实现");

// 另一个类自己重写了默认实现
ILogger custom = new CustomService();
custom.Log("通过接口引用调用 → 走类自己的实现");
Console.WriteLine("  注意：类没写实现，不代表类对象直接就有这个方法（见后面）");
Console.WriteLine();

Console.WriteLine("========== 实验 4：接口默认实现 vs 抽象类 ==========");
IWithDefault d = new ImplWithDefault();
d.Describe();   // 接口引用 → 默认实现
Console.WriteLine("  接口默认方法本身是 virtual 的，类可以实现自己的版本");
Console.WriteLine();

Console.WriteLine("========== 实验 5：默认方法只能通过接口引用调用 ==========");
PlainService p = new PlainService();
// p.Log("xxx");  // 取消注释这行会编译报错：PlainService 不含 Log 定义
Console.WriteLine("  PlainService 对象直接调 Log → 编译错误 CS1061（类没声明这个方法）");
Console.WriteLine("  但转成 ILogger 引用后就能调 → 这就是官方说的『变量必须是接口类型』");
Console.WriteLine();

// ---------------- 类型定义 ----------------

// 实验 1：一个类实现三个接口（C# 只支持单继承，但能多接口）
interface ICanFly { void Fly(); }
interface ICanSwim { void Swim(); }
interface ICanQuack { void Quack(); }

class Duck : ICanFly, ICanSwim, ICanQuack
{
    public void Fly() => Console.WriteLine("  鸭子飞起来了");
    public void Swim() => Console.WriteLine("  鸭子游起来了");
    public void Quack() => Console.WriteLine("  鸭子嘎嘎叫");
}

// 实验 2：抽象类 = 抽象成员 + 已实现成员 + 字段 + 构造函数
abstract class Animal
{
    protected string Name { get; }
    public Animal(string name) => Name = name;

    public void Sleep() => Console.WriteLine($"  {Name} 在睡觉（普通方法，直接继承）");
    public virtual void Eat() => Console.WriteLine($"  {Name} 在吃东西（虚方法，可重写）");
    public abstract void Speak();   // 没有方法体，子类必须实现
}

class Dog : Animal
{
    public Dog(string name) : base(name) { }
    public override void Speak() => Console.WriteLine($"  {Name}：汪汪（实现抽象方法）");
}

// 实验 3：接口带默认实现 —— 方法体直接写在接口里
interface ILogger
{
    void Log(string msg) => Console.WriteLine($"  [LOG] {msg}");
    void Warn(string msg) => Console.WriteLine($"  [WARN] {msg}");
}

class PlainService : ILogger { }   // 一个方法都没写！

class CustomService : ILogger
{
    public void Log(string msg) => Console.WriteLine($"  [CUSTOM] {msg}");
    // Warn 没写，继续用默认实现
}

// 实验 4：默认方法与类实现同名时的重写关系
interface IWithDefault
{
    void Describe() => Console.WriteLine("  接口默认实现");
}

class ImplWithDefault : IWithDefault
{
    public void Describe() => Console.WriteLine("  类自己的实现（重写了默认）");
}
