// 自动批改：dotnet run --test 时调用。只读，不用改。

using TodoApi.Services;

static class SelfTest
{
    private static int _passed;
    private static int _failed;

    public static void Run()
    {
        Console.WriteLine("===== 练习批改结果 =====");

        // 用新服务测每组，避免互相污染
        Check("练习1 Add 返回带 Id 的待办", () =>
        {
            var s = new TodoService();
            var a = s.Add("买菜");
            var b = s.Add("写代码");
            return a.Id == 1 && a.Title == "买菜" && b.Id == 2;
        });

        Check("练习2 GetAll 返回全部", () =>
        {
            var s = new TodoService();
            s.Add("A"); s.Add("B");
            return s.GetAll().Count == 2;
        });

        Check("练习3 GetPending 只返回未完成的", () =>
        {
            var s = new TodoService();
            s.Add("A"); s.Add("B");
            s.MarkDone(1);
            var pending = s.GetPending();
            return pending.Count == 1 && pending[0].Title == "B";
        });

        Check("练习4 FindById 找到/找不到", () =>
        {
            var s = new TodoService();
            s.Add("A");
            return s.FindById(1)?.Title == "A" && s.FindById(99) is null;
        });

        Check("练习5 MarkDone 成功/失败", () =>
        {
            var s = new TodoService();
            s.Add("A");
            return s.MarkDone(1) && s.FindById(1)!.IsDone && !s.MarkDone(99);
        });

        Check("练习6 Remove 成功/失败", () =>
        {
            var s = new TodoService();
            s.Add("A"); s.Add("B");
            return s.Remove(1) && s.Count() == 1 && !s.Remove(99);
        });

        Check("练习7 Count 反映当前数量", () =>
        {
            var s = new TodoService();
            if (s.Count() != 0) return false;
            s.Add("A"); s.Add("B"); s.Add("C");
            return s.Count() == 3;
        });

        Console.WriteLine();
        Console.WriteLine($"总计：通过 {_passed} 题，失败 {_failed} 题");
        if (_failed == 0)
            Console.WriteLine("全部通过！可以 dotnet run 玩真的待办管理器了。");
        else
            Console.WriteLine("有失败的题：回去看提示，改完再跑一次。");
    }

    private static void Check(string label, Func<bool> test)
    {
        bool ok;
        string suffix = "";
        try
        {
            ok = test();
        }
        catch (NotImplementedException)
        {
            ok = false;
            suffix = "（未完成）";
        }
        catch (Exception ex)
        {
            ok = false;
            suffix = $"（报错：{ex.GetType().Name}）";
        }
        Console.WriteLine($"  {(ok ? "[通过]" : "[失败]")} {label}{suffix}");
        if (ok) _passed++; else _failed++;
    }
}
