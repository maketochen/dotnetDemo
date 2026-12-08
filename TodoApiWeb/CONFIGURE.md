# 第 2 课 · 配置与 Options（大白话版）

> 一句话：**把"可能会变的值"从代码里搬出去，放到程序外面的文件里。**
> 改价格不用重新印菜单——这就是配置的全部意义。

## 一、为什么要有配置

设想你把待办程序的标题写死在代码里：

```csharp
var title = "小d的待办";
```

某天想改标题，你得改代码 → 重新编译 → 重新发布。太重了。

如果把标题放到 `appsettings.json`：

```json
"TodoSettings": {
  "SiteTitle": "小d的待办",
  "MaxItems": 8
}
```

程序启动时去读这个文件。想改标题？改文件、重启进程，代码一行不动。

**配置的本质 = 让"值"和"代码"解耦。**

## 二、值从哪来？谁说了算

配置不是单一来源，是好几个来源**叠**起来的，上面的盖住下面的：

| 来源 | 大白话 | 典型用途 |
|---|---|---|
| `appsettings.json` | 默认菜单 | 开发时的基础值 |
| `appsettings.Development.json` | 开发环境专用菜单 | 本地调试覆盖默认值 |
| 环境变量 | 店长口头交代 | 上服务器/容器时改配置 |
| 命令行参数 | 老板亲自下令 | 临时最高优先级 |

规则：**后加载的覆盖先加载的**。所以同一份程序，开发机连本地库、生产机连生产库——代码一模一样，只是环境变量不同。

环境变量的键名规则：JSON 里的冒号 `:` 在环境变量里写成**双下划线** `__`。例如：

```
TodoSettings:MaxItems   →   TodoSettings__MaxItems
```

这课的最后一个练习就是验证这件事：设 `TodoSettings__MaxItems=99` 再启动，`/config/env` 返回 `99` 而不是 `8`。

## 三、两种读法：字符串 vs 强类型

这是本课的核心。同样一个值，两种读法：

### 老办法：IConfiguration（按字符串地址找）

```csharp
var title = config["TodoSettings:SiteTitle"];         // 拿到 string
var max   = int.Parse(config["TodoSettings:MaxItems"]); // 自己转类型
```

像查字典：键是你手拼的字符串。**拼错不报错**，运行时悄悄给你 `null`，然后半夜崩溃。

### 新办法：Options 模式（把配置装进模具）

先定义一个类当"模具"（练习 1）：

```csharp
public class TodoOptions
{
    public string SiteTitle { get; set; } = "";
    public int MaxItems { get; set; }
}
```

注册一次（练习 2，在 `AddTodoConfig` 里）：

```csharp
services.Configure<TodoOptions>(config.GetSection("TodoSettings"));
```

之后在任何地方注入就能用（练习 3~5）：

```csharp
public class Foo(IOptions<TodoOptions> options)
{
    var title = options.Value.SiteTitle;  // 有智能提示，拼错编译就报错
    var max   = options.Value.MaxItems;   // 已经是 int，不用 Parse
}
```

**对比记忆**：
- `IConfiguration` = 按字符串地址找东西，容易拼错、类型要自己转
- `IOptions<T>` = 把配置倒进一个已知形状的对象，编译器帮你盯着

现代 .NET 首选 Options。字符串读法留着，是为了让你看懂老代码，以及读"就一个值、懒得建类"的场景。

## 四、三个容易踩的坑

1. **属性名要和 JSON 键对得上**。写成 `SiteTitel`，编译器不报错，但值是默认的 `""`/`0`。绑定是按名字匹配，不按你心里想的意思。
2. **`IOptions<T>` 默认只在启动时读一次**。改了 JSON 文件，运行中的程序不会自动更新（要热更新得用 `IOptionsSnapshot<T>` / `IOptionsMonitor<T>`，后面会学）。
3. **`??` 是空合并运算符**。`config["不存在的键"]` 返回 `null`，`?? "默认值"` 表示"左边是 null 就用右边"。读可选配置时必备。

## 五、动手步骤

1. 打开 `ConfigSetup.cs`，按 TODO 1~8 的顺序填。
2. 每填两三个就跑一次 `dotnet run --test`，看"第 2 课"那一段哪个变绿。
3. 8 条全绿（连同第 1 课共 15/15）就算毕业。
4. `dotnet run` 启动服务器，浏览器打开 `/config/title`、`/config/all` 看效果。
5. 环境变量玩法（命令行，先关服务器）：
   ```bash
   # Windows PowerShell
   $env:TodoSettings__MaxItems=99; dotnet run
   ```
   再访问 `/config/env`，值变成 `99`。

卡住 20 分钟以上再看 [`Solutions/Lesson8_ConfigSetup.cs.txt`](../Solutions/Lesson8_ConfigSetup.cs.txt)。

## 六、毕业线

- 15/15 全绿、0 警告
- 能用自己的话说清：配置为什么存在、两种读法的区别、环境变量的冒号怎么写
