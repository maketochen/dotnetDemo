Both b = new Both();
// b.Hello();            // 类引用：CS1061，看不到
((IA)b).Hello();         // 转成接口引用 → IA 的默认实现
((IB)b).Hello();         // 转成接口引用 → IB 的默认实现

interface IA { void Hello() => Console.WriteLine("IA 的默认实现"); }
interface IB { void Hello() => Console.WriteLine("IB 的默认实现"); }
class Both : IA, IB { }
