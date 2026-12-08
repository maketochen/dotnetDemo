// ★★★ 这是你的练习文件，只改这里 ★★★
// 每个方法下面的 TODO 就是要你写的代码。
// 写完后运行 dotnet run，SelfTest 会自动批改，告诉你对错。
// 提示：不会写就先跳过，把方法保持原样，自检会显示「未完成」。

static class Exercise
{
    // 练习 1：返回 a 加 b 的结果
    // 提示：把 throw 那行删掉，改成 return a + b;
    public static int Add(int a, int b)
    {
        return a + b;
    }

    // 练习 2：分数及格返回 true（>=60），否则 false
    // 提示：return score >= 60;
    public static bool IsPass(int score)
    {
        return score >= 60;
    }

    // 练习 3：返回 "你好，{name}！"（用字符串插值）
    // 提示：return $"你好，{name}！";
    public static string Greet(string name)
    {
        return $"你好，{name}！";
    }

    // 练习 4：返回 a 和 b 中较大的那个（用 if 判断）
    public static int GetMax(int a, int b)
    {
        if (a > b)
        {
            return a;
        }
        else if (b > a)
        {
            return b;
        }
        else
        {
            return 0;
        }
    }

    // 练习 5：用 for 循环计算 1 到 n 的和（如 n=5 返回 15）
    public static int SumTo(int n)
    {
        int sum = 0;
        for (int i = 1; i <= n; i++)
        {
            sum += i;
        }
        return sum;
    }

    // 练习 6：把数组里每个数都加 1，返回新数组（如 [1,2,3] → [2,3,4]）
    // 提示：先 new int[nums.Length]，再用 for 循环逐个赋值
    public static int[] AddOneEach(int[] nums)
    {
        int[] result = new int[nums.Length];
        for (int i = 0; i < nums.Length; i++)
        {
            result[i] = nums[i] + 1;
        }
        return result;
    }
}
