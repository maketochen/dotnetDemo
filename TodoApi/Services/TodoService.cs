// ★★★ 这是你的练习文件，只改这里 ★★★
// 实现 ITodoService 的 7 个方法。
// 提示：内部用一个 List<TodoItem> 存数据，再用你已经学过的 LINQ 查询。
// 写完后回到项目根目录运行 dotnet run --test 查看批改结果。

using TodoApi.Models;

namespace TodoApi.Services;

public class TodoService : ITodoService
{
    // 用内存列表当"数据库"（阶段 4 会换成 SQLite / EF Core，那时这些方法不用改）
    private readonly List<TodoItem> _items = new();
    private int _nextId = 1;

    // 练习 1：新增待办。用 _nextId 当 Id，加入列表后 _nextId 加 1，返回新增的项。
    public TodoItem Add(string title)
    {

        var item = new TodoItem
        {
            Id = _nextId++,
            Title = title,
            IsDone = false
        };
        _items.Add(item);
        return item;
    }

    // 练习 2：返回全部待办。
    public List<TodoItem> GetAll()
    {
        return _items;
    }

    // 练习 3：只返回未完成的（IsDone == false）。
    public List<TodoItem> GetPending()
    {
        return _items.Where(item => !item.IsDone).ToList();
    }

    // 练习 4：按 Id 找。找到返回那一项，找不到返回 null（提示：FirstOrDefault）。
    public TodoItem? FindById(int id)
    {
        return _items.FirstOrDefault(item => item.Id == id);
    }

    // 练习 5：把指定 Id 的待办标记为完成。找到并改了返回 true，找不到返回 false。
    public bool MarkDone(int id)
    {
        return _items.FirstOrDefault(item => item.Id == id) is TodoItem item ? (item.IsDone = true) : false;
    }

    // 练习 6：删除指定 Id 的待办。删掉了返回 true，找不到返回 false。
    // 提示：Remove 方法返回 bool，正好可以当结果。
    public bool Remove(int id)
    {
        var item = _items.FirstOrDefault(item => item.Id == id);
        return item is not null && _items.Remove(item);
    }

    // 练习 7：返回待办总数。
    public int Count()
    {
        return _items.Count;
    }
}
