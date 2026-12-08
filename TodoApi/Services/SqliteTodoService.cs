// ★★★ 这是你的练习文件，只改这里 ★★★
// 用 EF Core 实现 ITodoService 的 7 个方法（不是手写 ADO.NET）。
// 接口签名和内存版一模一样——这就是分层的好处：界面和接口都不用改。
//
// ★ EF Core 写法套路：
//   using var db = new TodoDbContext();   // 打开一次数据库会话
//   db.Todos...                          // 用 LINQ 操作（和内存版 List 几乎一样）
//   db.SaveChanges();                    // 增/改/删后要保存，查询不用
// 数据库表由 EF Core 自动创建（EnsureCreated），不用手写 CREATE TABLE。

using TodoApi.Models;

namespace TodoApi.Services;

public class SqliteTodoService : ITodoService
{
    public SqliteTodoService()
    {
        using var db = new TodoDbContext();
        db.Database.EnsureCreated();   // 表不存在就自动建，已存在就什么都不做
    }

    // 练习 1：新增。把新 TodoItem 加进 db.Todos，SaveChanges，返回它（Id 会自动生成）。
    public TodoItem Add(string title)
    {
        var item = new TodoItem
        {
            Title = title,
            IsDone = false
        };
        using var db = new TodoDbContext();
        db.Todos.Add(item);
        db.SaveChanges();
        return item;

    }

    // 练习 2：查全部。db.Todos 就是表的入口，ToList() 触发查询。
    // 提示：内存版怎么写的？return _items.ToList() 换成 db.Todos 即可。
    public List<TodoItem> GetAll()
    {
        using var db = new TodoDbContext();
        return db.Todos.ToList();
    }

    // 练习 3：只查未完成。用 LINQ 的 Where：db.Todos.Where(t => !t.IsDone).ToList()
    public List<TodoItem> GetPending()
    {
        using var db = new TodoDbContext();
        return db.Todos.Where(t => !t.IsDone).ToList();
    }

    // 练习 4：按 Id 查。FirstOrDefault 找到返回对象，找不到返回 null。
    // 提示：★ EF Core 的神奇之处——这句 LINQ 会被翻译成 SQL 的 WHERE Id = @id。
    public TodoItem? FindById(int id)
    {
        using var db = new TodoDbContext();
        return db.Todos.FirstOrDefault(t => t.Id == id);
    }

    // 练习 5：标记完成。先 FindById 找到对象，改它的 IsDone，再 SaveChanges。
    // 提示：EF Core 会跟踪对象变化——你改了属性，SaveChanges 时自动生成 UPDATE。
    //       找不到返回 false。
    public bool MarkDone(int id)
    {
        using var db = new TodoDbContext();
        var item = db.Todos.FirstOrDefault(t => t.Id == id);
        if (item == null) return false;
        item.IsDone = true;
        db.SaveChanges();
        return true;
    }

    // 练习 6：删除。先 FindById 找到对象，db.Todos.Remove(item)，再 SaveChanges。
    //       找不到返回 false。
    public bool Remove(int id)
    {
        using var db = new TodoDbContext();
        var item = db.Todos.FirstOrDefault(t => t.Id == id);
        if (item == null) return false;
        db.Todos.Remove(item);
        db.SaveChanges();
        return true;
    }

    // 练习 7：总数。db.Todos.Count()。
    // 提示：这句 LINQ 会被翻译成 SQL 的 SELECT COUNT(*)，不是在内存里数。
    public int Count()
    {
        using var db = new TodoDbContext();
        return db.Todos.Count();
    }
}
