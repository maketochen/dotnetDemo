// ★★★ 这是你的练习文件，只改这里 ★★★
// 实现 ITodoService 的 7 个方法，但这次数据存在 SQLite 数据库文件里。
// 接口签名和内存版一模一样——这就是分层的好处：界面和接口都不用改。
//
// ★ 每个方法的固定套路（ADO.NET 五步曲）：
//   using var conn = new SqliteConnection(ConnectionString);
//   conn.Open();
//   using var cmd = conn.CreateCommand();
//   cmd.CommandText = "SQL 语句";
//   cmd.ExecuteNonQuery() / ExecuteReader() / ExecuteScalar();
// 用 ConnectionString 常量（已含 Pooling=False），别自己写字符串。

using Microsoft.Data.Sqlite;
using TodoApi.Models;

namespace TodoApi.Services;

public class SqliteTodoService : ITodoService
{
    // 数据库文件放在程序运行目录。同一个文件，多次运行程序数据都在。
    private const string DbPath = "todos.db";

    // 连接字符串：Data Source=文件路径。文件不存在时 SQLite 会自动创建。
    // Pooling=False 关闭连接池——否则连接释放后句柄还留在池里，文件会被占用删不掉。
    private const string ConnectionString = $"Data Source={DbPath};Pooling=False";

    public SqliteTodoService()
    {
        using var conn = new SqliteConnection(ConnectionString);
        conn.Open();

        // 建表：IF NOT EXISTS 保证重复运行不会报错。
        // Id 用 INTEGER PRIMARY KEY AUTOINCREMENT 实现自增。
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Todos (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Title TEXT NOT NULL,
                IsDone INTEGER NOT NULL DEFAULT 0
            );
            """;
        cmd.ExecuteNonQuery();
    }

    // 练习 1：新增。INSERT 一条 Title，IsDone 为 0；返回带新 Id 的 TodoItem。
    // 提示：先 ExecuteNonQuery 插入，再把 cmd.CommandText 改成 "SELECT last_insert_rowid();"，
    //       用 ExecuteScalar() 读出新 Id（返回 long，转成 int）。
    public TodoItem Add(string title)
    {
        throw new NotImplementedException();
    }

    // 练习 2：查全部。SELECT * FROM Todos，把每一行读成 TodoItem 放进 List。
    // 提示：用 ExecuteReader() 得到 reader，while (reader.Read()) 逐行读。
    //       IsDone 在库里是 INTEGER(0/1)，读出来转 bool：reader.GetInt32(2) != 0。
    public List<TodoItem> GetAll()
    {
        throw new NotImplementedException();
    }

    // 练习 3：只查未完成。加 WHERE IsDone = 0。
    // 提示：和 GetAll 几乎一样，只是 SQL 多一个 WHERE。
    public List<TodoItem> GetPending()
    {
        throw new NotImplementedException();
    }

    // 练习 4：按 Id 查。SELECT ... WHERE Id = @id，找不到返回 null。
    // 提示：★ 参数化查询——用 cmd.Parameters.AddWithValue("@id", id)，
    //       不要把 id 拼进 SQL 字符串（那是 SQL 注入的温床）。
    public TodoItem? FindById(int id)
    {
        throw new NotImplementedException();
    }

    // 练习 5：标记完成。UPDATE Todos SET IsDone = 1 WHERE Id = @id。
    // 提示：ExecuteNonQuery() 返回受影响行数，>0 说明改到了，就是 true。
    public bool MarkDone(int id)
    {
        throw new NotImplementedException();
    }

    // 练习 6：删除。DELETE FROM Todos WHERE Id = @id，同样看受影响行数。
    public bool Remove(int id)
    {
        throw new NotImplementedException();
    }

    // 练习 7：总数。SELECT COUNT(*) FROM Todos。
    // 提示：单个值用 ExecuteScalar()，返回 object，转成 long 再转 int。
    public int Count()
    {
        throw new NotImplementedException();
    }

    // ── 小工具：把当前 reader 行读成 TodoItem（已写好，减少重复代码）──
    private static TodoItem ReadItem(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Title = reader.GetString(1),
        IsDone = reader.GetInt32(2) != 0
    };
}
