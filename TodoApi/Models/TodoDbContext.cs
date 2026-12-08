// EF Core 的核心：DbContext 代表「一次与数据库的会话」。
// 它管三件事：连接数据库、跟踪对象变化、把 LINQ 翻译成 SQL。
// 这个类已写好，你不用改——你只需要在 Service 里使用它。

using Microsoft.EntityFrameworkCore;

namespace TodoApi.Models;

public class TodoDbContext : DbContext
{
    // DbSet<TodoItem> 对应数据库里的 Todos 表。
    // 你可以把它当成「能翻译成 SQL 的 List<TodoItem>」。
    public DbSet<TodoItem> Todos => Set<TodoItem>();

    // 配置：用 SQLite，数据库文件是 todos.db。
    // Pooling=False 关连接池——否则 SelfTest 删库重来时会因文件被占用报 IOException。
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite("Data Source=todos.db;Pooling=False");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // 约定优于配置：EF Core 会自动把 Id 认作主键且自增，
        // 把 bool IsDone 映射成 SQLite 的 INTEGER。这里显式声明只为教学清晰。
        modelBuilder.Entity<TodoItem>()
            .HasKey(t => t.Id);
        modelBuilder.Entity<TodoItem>()
            .Property(t => t.Id)
            .ValueGeneratedOnAdd();
    }
}
