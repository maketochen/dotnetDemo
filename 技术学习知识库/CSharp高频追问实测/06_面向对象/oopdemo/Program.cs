// ============================================================
// 实验 1：继承的脆弱性 —— 企鹅是鸟，但不会飞
// ============================================================
Console.WriteLine("=== 实验 1：继承把不合适的能力也硬塞给你的子类 ===");
BirdInheritance penguin = new Penguin();
Console.Write($"  企鹅.Fly() → ");
try { penguin.Fly(); }
catch (NotSupportedException ex) { Console.WriteLine($"💥 {ex.Message}"); }

Console.WriteLine("  组合版：把'飞'抽成可替换的部件，不会飞就装一个'不会飞'的实现");
var penguin2 = new BirdComposition(new CannotFly());
penguin2.Fly();
var sparrow2 = new BirdComposition(new CanFly());
sparrow2.Fly();
Console.WriteLine("  同一个 Bird 类，换个部件就换了行为 —— 不用改 Bird 本身");

// ============================================================
// 实验 2：运行时可替换 —— 组合能换零件，继承不能换爹
// ============================================================
Console.WriteLine("\n=== 实验 2：组合能在运行时换行为，继承做不到 ===");
var duck = new BirdComposition(new CanFly());
duck.Fly();
duck.SetFlyBehavior(new CannotFly());   // 运行时换掉飞行能力
duck.Fly();
Console.WriteLine("  继承的父类在编译时就定死了，运行时无法替换");

// ============================================================
// 实验 3：重载 vs 重写 —— 经典陷阱
// ============================================================
Console.WriteLine("\n=== 实验 3：重载(编译期) vs 重写(运行期) ===");
Base b = new Derived();   // 声明类型 Base，实际对象 Derived

Console.WriteLine("  ① 调用虚方法 Speak()（重写）:");
b.Speak();                // 运行期看实际对象 → Derived

Console.WriteLine("  ② 调用重载方法 Describe(Base) / Describe(Derived):");
b.Describe(b);            // 编译期看参数声明类型 Base → 选 Describe(Base)
Console.WriteLine($"     变量声明成 Base → {b.Describe(b)}");
Derived d = new Derived();
Console.WriteLine($"     变量声明成 Derived → {d.Describe(d)}");
Console.WriteLine("     ↑ 同一个对象，仅仅因为变量声明类型不同，重载就选了不同方法");

Console.WriteLine("\n=== 实验 4：重载在编译期就定了，哪怕传的是 Derived 对象 ===");
Base onlyAsBase = new Derived();
Console.WriteLine($"  把 Derived 对象塞进 Base 变量 → 调用Describe → {onlyAsBase.Describe(onlyAsBase)}");
Console.WriteLine("  编译器只认变量的声明类型 Base，看不到它是 Derived");

// ============================================================
// 实验 5：官方那个经典陷阱 —— override 和 overload 同名时
// ============================================================
Console.WriteLine("\n=== 实验 5：官方例子 —— override 和 overload 同名，重载优先匹配 ===");
Tricky tricky = new Tricky();
int val = 5;
tricky.DoWork(val);                 // 猜：调 DoWork(int) 还是 DoWork(double)？
((TrickyBase)tricky).DoWork(val);   // 强制用基类引用

// ============================================================

// ---------- 继承版：鸟基类，所有鸟都必须会飞 ----------
class BirdInheritance
{
    public virtual void Fly() => Console.WriteLine("  扑棱扑棱飞起来了");
}
class Penguin : BirdInheritance
{
    public override void Fly() => throw new NotSupportedException("企鹅不会飞！但我被迫继承了这个能力");
}

// ---------- 组合版：把飞行能力抽成独立部件 ----------
interface IFlyBehavior { void Fly(); }
class CanFly : IFlyBehavior { public void Fly() => Console.WriteLine("  扑棱扑棱飞起来了"); }
class CannotFly : IFlyBehavior { public void Fly() => Console.WriteLine("  我不会飞，但我很会游泳"); }

class BirdComposition
{
    private IFlyBehavior _fly;
    public BirdComposition(IFlyBehavior fly) => _fly = fly;
    public void Fly() => _fly.Fly();
    public void SetFlyBehavior(IFlyBehavior fly) => _fly = fly;   // 运行时换零件
}

// ---------- 重写 vs 重载 ----------
class Base
{
    public virtual void Speak() => Console.WriteLine("      Base 在说话");
    public string Describe(Base x) => "Describe(Base)  ← 编译期按 Base 声明选中";
    public string Describe(Derived x) => "Describe(Derived)  ← 编译期按 Derived 声明选中";
}
class Derived : Base
{
    public override void Speak() => Console.WriteLine("      Derived 在说话（重写：运行期按实际对象选中）");
}

// ---------- 官方经典陷阱 ----------
class TrickyBase
{
    public virtual void DoWork(int p) => Console.WriteLine("    调到 DoWork(int) —— 虚方法版本");
}
class Tricky : TrickyBase
{
    public override void DoWork(int p) => Console.WriteLine("    调到 Tricky.DoWork(int) —— override 版本");
    public void DoWork(double p) => Console.WriteLine("    调到 Tricky.DoWork(double) —— overload 版本（int 会隐式转 double）");
}
