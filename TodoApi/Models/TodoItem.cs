// 数据层：定义「一条待办」长什么样。
// 这一层只描述数据，不含任何操作逻辑——你不用改这个文件。

namespace TodoApi.Models;

public class TodoItem
{
    public int Id { get; set; }          // 唯一编号，自增
    public string Title { get; set; } = "";  // 待办内容
    public bool IsDone { get; set; }     // 是否完成
}
