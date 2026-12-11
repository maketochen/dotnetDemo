// 模拟一次数据库查询：每次真正枚举时，打印一条 SQL 日志
IEnumerable<string> QueryTodos()
{
    Console.WriteLine("    [SQL] SELECT title FROM Todos WHERE IsDone = 0");
    yield return "写周报";
    yield return "买牛奶";
    yield return "review PR";
}

Console.WriteLine("=== 差异 1：执行次数 ===");
Console.WriteLine("A 延迟执行：同一个查询用三次");
var q = QueryTodos().Where(t => t.Length > 2);
Console.WriteLine("刚定义完 q，上面没有 [SQL]——还没执行");
Console.WriteLine($"q.Count() = {q.Count()}");
foreach (var t in q) Console.WriteLine($"  遍历到：{t}");
Console.WriteLine($"q.First() = {q.First()}");

Console.WriteLine();
Console.WriteLine("B 物化：ToList 一次，之后都用快照");
var list = QueryTodos().Where(t => t.Length > 2).ToList();
Console.WriteLine($"list.Count = {list.Count}");
foreach (var t in list) Console.WriteLine($"  遍历到：{t}");
Console.WriteLine($"list[0] = {list[0]}");

Console.WriteLine();
Console.WriteLine("=== 差异 2：源数据变化后看到什么 ===");
var nums = new List<int> { 1, 2, 3 };
var liveQuery = nums.Where(n => n > 1);          // 延迟：配方，指向原列表
var snapshot = nums.Where(n => n > 1).ToList();  // 物化：当时的快照
nums.Add(4);                                     // 源列表变了
Console.WriteLine($"延迟 q（再枚举）看到的：{string.Join(", ", liveQuery)}");
Console.WriteLine($"物化 list 看到的：    {string.Join(", ", snapshot)}");