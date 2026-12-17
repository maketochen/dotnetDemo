# ResumableUpload.Core

可复用的断点续传类库。核心逻辑（会话状态、分片存储、业务服务、端点映射、过期清理）全在这里，Web 宿主项目只剩一个 `Program.cs`。

- 目标框架：`.NET 10`
- 依赖：`Microsoft.AspNetCore.App` 共享框架（引用即用，无需额外 NuGet 包）
- 命名空间：`ResumableUploadApi`（保持不变，接入方 `using ResumableUploadApi;` 即可）
- 测试：xUnit 56 项全绿；类库覆盖率**行 100% / 分支 86.4%**（coverlet）

---

## 一、最快接入：两行代码

在你的 Web 项目里引用类库：

```bash
dotnet add reference ../ResumableUpload.Core/ResumableUpload.Core.csproj
```

然后 `Program.cs`：

```csharp
using ResumableUploadApi;              // ← 引用类库命名空间

var builder = WebApplication.CreateBuilder(args);

// 第 1 行：注册全部服务（会话存储 + 分片存储 + 业务服务 + 后台清理）
builder.Services.AddResumableUpload(builder.Configuration);

var app = builder.Build();

// 第 2 行：挂载 7 个端点（/api/uploads/*、/api/files/*、/health）
app.MapUploadEndpoints();

app.Run();
```

`appsettings.json` 里加上配置节（不写也有默认值）：

```json
{
  "Upload": {
    "ChunkSize": 5242880,
    "StorageRoot": "./upload-store",
    "SessionTtlHours": 24,
    "InstantUploadEnabled": true
  }
}
```

就这些。你的项目现在支持分片上传、断点续传、秒传、Range 下载、哈希校验、过期清理。

### 用代码覆盖配置

`AddResumableUpload` 的第二个参数是可选的 `Action<UploadOptions>`，适合测试或按租户改路径：

```csharp
builder.Services.AddResumableUpload(builder.Configuration, o =>
{
    o.StorageRoot = Path.Combine(builder.Environment.ContentRootPath, "uploads");
    o.ChunkSize = 2 * 1024 * 1024;
});
```

---

## 二、换存储：生产上 Redis + S3

类库把存储抽象成两个接口，换实现不用碰业务层：

```csharp
public interface IUploadSessionStore   // 会话状态：uploadId、已传分片清单
public interface IChunkStore           // 分片字节 + 最终文件
```

写两个实现类，然后注册时指定类型：

```csharp
// TSessionStore : IUploadSessionStore,  TChunkStore : IChunkStore
builder.Services.AddResumableUpload<RedisSessionStore, S3ChunkStore>(builder.Configuration);
```

端点、业务服务、自检代码**一行都不用改**。这是整个设计里最值钱的地方。

```csharp
public sealed class RedisSessionStore : IUploadSessionStore
{
    // 用 Redis String 存会话 JSON、Set 存已传片（SADD 原子累加）
    // 详见主 README 第 6.1 节
}

public sealed class S3ChunkStore : IChunkStore
{
    // SaveChunkAsync → UploadPart（index + 1 对齐 S3 的 part 编号）
    // MergeAsync     → CompleteMultipartUpload（由 S3 负责合并）
    // 详见主 README 第 6.2 节
}
```

> 生产注意事项（鉴权、租户隔离、文件锁、TTL、Nginx 超时）见主 README 第 6.3 与第 8 节。类库本身刻意不做鉴权——那是宿主应用的职责。

---

## 三、只用业务层、不挂 HTTP 端点

端点映射是独立的扩展方法，你完全可以只注册服务、自己写控制器/端点：

```csharp
builder.Services.AddResumableUpload(builder.Configuration);
var app = builder.Build();

// 不调用 MapUploadEndpoints()，自己注入 UploadService：
app.MapPost("/my-api/upload/init", async (InitUploadRequest req, UploadService svc) =>
    Results.Ok(await svc.InitAsync(req)));
```

`UploadService` 的公开方法就是全部业务能力：

| 方法 | 作用 |
|---|---|
| `InitAsync(request)` | 建会话；返回 uploadId；命中秒传或已有未完成会话时特殊返回 |
| `UploadChunkAsync(uploadId, index, stream)` | 存一片并更新进度，幂等 |
| `GetStatusAsync(uploadId)` | 返回 uploadedChunks / missingChunks / progress |
| `CompleteAsync(uploadId)` | 校验齐全→合并→SHA-256 校验→清理分片，幂等 |
| `AbortAsync(uploadId)` | 取消并清理 |
| `GetDownloadPath(fileId)` | 拿到最终文件路径，交给 `Results.File(..., enableRangeProcessing: true)` |

两个存储接口的契约（写自己的实现时照这个来）：

```csharp
public interface IUploadSessionStore
{
    Task<UploadSession?> GetAsync(string uploadId, CancellationToken ct = default);
    Task SaveAsync(UploadSession session, CancellationToken ct = default);
    Task DeleteAsync(string uploadId, CancellationToken ct = default);
    Task<IReadOnlyList<UploadSession>> ListAsync(CancellationToken ct = default);
    Task<UploadSession?> FindResumableByHashAsync(string fileHash, CancellationToken ct = default); // 客户端重启后靠它找回断点
}

public interface IChunkStore
{
    Task<long> SaveChunkAsync(string uploadId, int index, Stream body, CancellationToken ct = default);
    string GetFinalPath(string fileId);
    Task<bool> FinalExistsAsync(string fileId, CancellationToken ct = default);
    Task MergeAsync(string uploadId, IEnumerable<int> orderedIndices, string targetPath, CancellationToken ct = default);
    Task<string> ComputeSha256Async(string path, CancellationToken ct = default);
    Task DeleteChunksAsync(string uploadId, CancellationToken ct = default);
}
```

---

## 四、目录结构

```
ResumableUpload.Core/
├── ResumableUpload.Core.csproj
├── DependencyInjection/
│   └── ResumableUploadExtensions.cs   ← AddResumableUpload 一行注册
├── Models/UploadModels.cs            会话模型 + 全部 DTO + UploadOptions
├── Stores/
│   ├── UploadSessionStore.cs         会话抽象 + 本地文件实现
│   └── ChunkStore.cs                 分片抽象 + 本地文件实现
├── Services/
│   ├── UploadService.cs              核心业务：init/chunk/status/complete/abort
│   └── ExpiredSessionCleaner.cs      过期会话后台清理
├── Endpoints/UploadEndpoints.cs       MapUploadEndpoints() 端点映射
└── UploadApp.cs                      组装工厂（自检用来起多实例）
```

---

## 五、验证

```bash
cd D:/dotnetDemo/ResumableUploadApi
dotnet build ResumableUploadApi.sln -c Release       # 三个项目 0 错误
dotnet run --project tests/SelfTest/SelfTest.csproj -c Release   # 28 PASS / 0 FAIL
```
