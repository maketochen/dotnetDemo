// 业务接口：规定「待办服务」必须提供哪些能力。
// 接口是契约——Program 只认这些方法的签名，不关心你内部怎么实现。
// 这一层你不用改。

using TodoApi.Models;

namespace TodoApi.Services;

public interface ITodoService
{
    TodoItem Add(string title);                    // 新增，返回带 Id 的待办
    List<TodoItem> GetAll();                       // 全部待办
    List<TodoItem> GetPending();                   // 只返回未完成的
    TodoItem? FindById(int id);                    // 按 Id 找，找不到返回 null
    bool MarkDone(int id);                         // 标记完成，成功返回 true
    bool Remove(int id);                           // 删除，成功返回 true
    int Count();                                   // 总数
}
