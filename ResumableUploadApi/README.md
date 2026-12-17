# ResumableUploadApi — 支持断点续传的 Web API（微服务就绪）

基于 .NET 10 Minimal API 的完整案例：**分片上传 + 断点续传 + 秒传 + 完整性校验**。
API 层无状态，会话状态与分片外置，多副本可水平扩展——请求落到任意实例都能续传。

**核心逻辑已抽成可复用类库 `ResumableUpload.Core`**：任何 Web 项目引用它后，`AddResumableUpload()` + `MapUploadEndpoints()` 两行接入。详见 [`src/ResumableUpload.Core/README.md`](src/ResumableUpload.Core/README.md)。

两套测试：
- **端到端自检** `28 PASS / 0 FAIL`——真起两个实例、真发 HTTP，含"请求在 A→B→A 之间跳转仍完成合并"的现场证据。
- **xUnit 单元测试** `56 PASS / 0 FAIL`——类库代码覆盖率 **行 100% / 分支 86.4%**（coverlet）。

---

## 0. 快速开始

```bash
# 启动服务（默认 http://localhost:5080，可用 --urls 改）
dotnet run --project src/ResumableUploadApi/ResumableUploadApi.csproj

# 端到端自检（不需要先启动服务，自检会自己拉起两个实例）
dotnet run --project tests/SelfTest/SelfTest.csproj -c Release

# 单元测试 + 覆盖率
dotnet test tests/UnitTests/UnitTests.csproj -c Release \
  --settings tests/UnitTests/coverage.runsettings \
  --collect:"XPlat Code Coverage" --results-directory tests/UnitTests/TestResults

# 编译整个解决方案
dotnet build ResumableUploadApi.sln -c Release
```

项目结构（核心逻辑在类库，宿主只剩启动代码）：

```
ResumableUploadApi/
├── ResumableUploadApi.sln
├── src/ResumableUpload.Core/       ★ 可复用类库
│   ├── DependencyInjection/
│   │   └── ResumableUploadExtensions.cs   AddResumableUpload 一行注册
│   ├── Models/UploadModels.cs     会话模型 + 所有 DTO + UploadOptions
│   ├── Stores/
│   │   ├── UploadSessionStore.cs  会话状态抽象 + 本地文件实现
│   │   └── ChunkStore.cs          分片存储抽象 + 本地文件实现
│   ├── Services/
│   │   ├── UploadService.cs       核心业务：init/chunk/status/complete/abort
│   │   └── ExpiredSessionCleaner.cs  过期会话后台清理
│   ├── Endpoints/UploadEndpoints.cs  端点 + 异常→状态码映射
│   ├── UploadApp.cs               组装工厂（自检靠它起多实例）
│   └── README.md                  ★ 类库接入指南
├── src/ResumableUploadApi/         宿主（只引用类库）
│   ├── Program.cs                 入口：AddResumableUpload + MapUploadEndpoints
│   └── appsettings.json           Upload 配置节
├── tests/SelfTest/Program.cs      端到端自检（28 项，直接引用类库）
└── tests/UnitTests/               xUnit 单元测试（56 项）+ coverlet 覆盖率
    ├── UploadServiceTests.cs      业务逻辑：init/chunk/status/complete/abort/校验
    ├── StoreTests.cs              存储：原子写、按哈希找回、合并、SHA-256
    ├── CompositionTests.cs        组装：DI 扩展、应用工厂、端点注册、后台清理
    └── coverage.runsettings       覆盖率只统计类库本身
```

### 第一次打开？按注释里的"第 N 站"读

每个代码文件顶部都有一段导航注释，标着 **第 1 站 ～ 第 8 站**，串起来就是一条完整的阅读路线，照着走就能看懂整个项目：

| 站 | 文件 | 搞懂什么 |
|---|---|---|
| 1 | `Models/UploadModels.cs` | 数据长什么样：会话模型 + 5 个 DTO |
| 2 | `UploadApp.cs` → `DependencyInjection/...Extensions.cs` | 应用怎么组装、服务怎么一行注册 |
| 3 | `Endpoints/UploadEndpoints.cs` | 7 个 HTTP 端点怎么映射到业务方法（薄层） |
| 4 | `Services/UploadService.cs` | **★ 核心**：五步业务逻辑 + 无状态/幂等/原子落盘三大思想 |
| 5 | `Stores/UploadSessionStore.cs` → `ChunkStore.cs` | 进度和字节分别存哪（微服务两个可替换点） |
| 6 | `Services/ExpiredSessionCleaner.cs` | 传一半跑路的会话怎么回收 |
| 7 | `tests/SelfTest/Program.cs` | 端到端：真起两个实例发 HTTP，看"效果" |
| 8 | `tests/UnitTests/*.cs` | 单元：56 个用例逐个钉死"规则"，每个用例上方有一行 `// 意图` 注释说明它在守哪条规则 |

宿主入口 `src/ResumableUploadApi/Program.cs` 顶部也放了这张完整地图，从那里开始也行。

---

## 1. 先厘清术语：到底什么才算"断点续传"

大C 注意，这几个东西经常被混着叫，但**不是一回事**：

| 名称 | 是不是断点续传 | 说明 |
|---|---|---|
| **HTTP Range 请求** | ✅ 下载侧 | `Range: bytes=0-99` → 服务器回 **206 Partial Content** + `Content-Range`。这是 HTTP 标准（RFC 9110）。ASP.NET Core 官方开关是 `Results.File(..., enableRangeProcessing: true)`，不满足范围回 **416**。 |
| **S3 Multipart Upload** | ✅ 上传侧 | 官方三段式：`CreateMultipartUpload` → `UploadPart`（可并行、可重试）→ `CompleteMultipartUpload`；`ListParts` 查已传部件。本案例采用这个模型。 |
| **tus** | ✅ 上传侧（社区协议） | `HEAD` 取 `Upload-Offset` → `PATCH` 带相同 offset 追加字节；offset 不符回冲突。它是社区开放协议，不是 HTTP 标准。 |
| `multipart/form-data` | ❌ | 只是**一次请求内**的表单封装，没有跨请求的检查点。 |
| HTTP/1.1 `Transfer-Encoding: chunked` | ❌ | 只是**一条消息**的分帧传输编码，断线后整条要重来。 |

**本案例选型**：S3 三段式（init / chunk / complete）+ status（对应 ListParts），因为它最贴近生产对象存储接口、天然支持并行与重试，也最容易在微服务里做无状态扩展。

> 官方术语：`Range`、`206 Partial Content`、`416 Range Not Satisfiable`、`Content-Range`、`enableRangeProcessing`、`Multipart Upload`、`UploadPart`、`ListParts`、`uploadId`、`ETag`。
> 社区术语：`tus`、`Upload-Offset`。
> 本文里的"断点=missingChunks 清单""会话存折""补货清单"是**比喻**，不是官方词。

---

## 2. 架构与微服务设计

```
                    ┌──────────────┐
                    │    Client    │  （浏览器/移动端/桌面端）
                    └──────┬───────┘
       init / chunk / status / complete / download
                           │
                    ┌──────▼───────┐
                    │   Ingress    │  ← 不需要会话粘滞（Session Affinity）
                    └──────┬───────┘
          ┌────────────────┼────────────────┐
          ▼                ▼                ▼
   ┌─────────────┐  ┌─────────────┐  ┌─────────────┐
   │ Upload API  │  │ Upload API  │  │ Upload API  │  无状态，任意扩缩容
   │  replica 1  │  │  replica 2  │  │  replica N  │
   └──────┬──────┘  └──────┬──────┘  └──────┬──────┘
          └────────────────┼────────────────┘
                           │
              ┌────────────┴────────────┐
              ▼                         ▼
      ┌───────────────┐         ┌──────────────────┐
      │ 会话状态存储   │         │ 分片 + 最终文件   │
      │ (本例:文件JSON)│         │ (本例:本地磁盘)   │
      │ 生产:Redis    │         │ 生产:S3/MinIO     │
      └───────────────┘         └──────────────────┘
```

**为什么它能支持微服务**（这是本案例的核心，不是那些端点本身）：

1. **API 无状态**：`UploadService` 只依赖两个外部存储接口，实例内存里没有"某次上传传到哪"的数据。实例挂了，请求落到别的实例照常续。
2. **状态外置**：会话（uploadId / 已传分片清单）在共享存储；分片字节也在共享存储。自检里两个实例指向同一个 `StorageRoot`，A 创建的会话 B 能查到、B 传的片 A 能合并。
3. **幂等**：分片重复上传覆盖同一片，`HashSet` 保证计数不重复；`complete` 重复调用返回同样结果。网络重试不会把文件传坏。
4. **原子落盘**：分片写 `.tmp` 再 `File.Move`；会话写临时文件再原子替换——任何时刻都不会读到半截数据。
5. **并发合并互斥**：`FileMode.CreateNew` 创建锁文件，多实例/多进程同时 complete 只有一个能进临界区（本地演示版）。生产换 Redis 分布式锁。
6. **端到端完整性**：合并后算 SHA-256，与 init 声明的哈希不符就丢弃文件并回 400，坏文件不会流出去。

---

## 3. HTTP 接口

| 方法 | 路径 | 说明 | 成功 |
|---|---|---|---|
| `POST` | `/api/uploads/init` | 声明文件，拿到 uploadId；命中秒传或已有未完成会话时特殊返回 | 201 / 200 |
| `PUT` | `/api/uploads/{uploadId}/chunks/{index}` | 上传一片，body 为该片原始字节（流式） | 200 + 进度 |
| `GET` | `/api/uploads/{uploadId}/status` | 查 `uploadedChunks` / `missingChunks` / `progress` | 200 |
| `POST` | `/api/uploads/{uploadId}/complete` | 校验齐全 → 合并 → 哈希校验 → 清理分片 | 200 |
| `DELETE` | `/api/uploads/{uploadId}` | 取消上传，清理分片 | 204 |
| `GET` | `/api/files/{fileId}` | 下载；支持 `Range` 头 | 200 / 206 / 416 |
| `GET` | `/health` | 存活/就绪探针 | 200 |

错误统一返回 `{"error": "..."}`：400 参数/状态错、404 会话或文件不存在、409 并发完成冲突。

### 3.1 init

```bash
curl -X POST http://localhost:5080/api/uploads/init \
  -H 'Content-Type: application/json' \
  -d '{"fileName":"big.zip","fileSize":1300000,"chunkSize":262144,"fileHash":"<sha256-hex>"}'
```

首次：

```json
{"uploadId":"3bdd1b71...","chunkSize":262144,"totalChunks":5,
 "instantComplete":false,"fileId":null,"uploadedChunks":[]}
```

**客户端崩溃重启后，用同样的 `fileHash` 再 init**，会拿回同一个 uploadId 和已传分片：

```json
{"uploadId":"3bdd1b71...","chunkSize":262144,"totalChunks":5,
 "instantComplete":false,"fileId":null,"uploadedChunks":[0,1,2,3]}
```

**秒传**（文件已完整存在）：`instantComplete:true` + `fileId`，无需上传任何字节。

### 3.2 上传分片

```bash
curl -X PUT http://localhost:5080/api/uploads/<uploadId>/chunks/0 \
  --data-binary @chunk-0.part

# 响应
{"index":0,"received":262144,"uploadedCount":1,"totalChunks":5}
```

注意 `index` 从 **0** 开始；最后一片可以小于 chunkSize。

### 3.3 查断点

```bash
curl http://localhost:5080/api/uploads/<uploadId>/status
```

```json
{"uploadId":"...","fileName":"big.zip","fileSize":1300000,"chunkSize":262144,
 "totalChunks":5,"uploadedChunks":[0,1,2],"missingChunks":[3,4],
 "progress":0.6,"state":"Uploading","fileId":null}
```

客户端**只传 `missingChunks` 里的片**——这就是断点续传的全部秘密。

### 3.4 完成与下载

```bash
curl -X POST http://localhost:5080/api/uploads/<uploadId>/complete
# {"fileId":"<sha256>","fileName":"big.zip","fileSize":1300000,"hash":"<sha256>","downloadUrl":"/api/files/<sha256>"}

curl http://localhost:5080/api/files/<fileId> -o big.zip

# 下载断点：只要前 100 字节
curl -H 'Range: bytes=0-99' http://localhost:5080/api/files/<fileId> -i
# HTTP/1.1 206 Partial Content
# Content-Range: bytes 0-99/1300000
```

---

## 4. 客户端接入（JS 伪代码，可直接照抄）

```js
async function upload(file, apiBase) {
  const chunkSize = 5 * 1024 * 1024;
  const hash = await sha256(file);                       // 浏览器用 crypto.subtle
  const total = Math.ceil(file.size / chunkSize);

  // 1. init：这一步同时完成「秒传」「找回上次断点」
  const meta = await post(`${apiBase}/api/uploads/init`, {
    fileName: file.name, fileSize: file.size, chunkSize, fileHash: hash
  });
  if (meta.instantComplete) return meta.fileId;          // 秒传，秒结束

  // 2. 只补传缺失分片，最多 4 路并发
  const done = new Set(meta.uploadedChunks);
  const todo = Array.from({length: total}, (_, i) => i).filter(i => !done.has(i));
  await mapLimit(todo, 4, async i => {
    const part = file.slice(i * chunkSize, Math.min((i + 1) * chunkSize, file.size));
    await put(`${apiBase}/api/uploads/${meta.uploadId}/chunks/${i}`, part);
  });

  // 3. 合并（可重复调用，幂等）
  const result = await post(`${apiBase}/api/uploads/${meta.uploadId}/complete`, {});
  return result.fileId;
}
```

要点：把 `uploadId` + `fileHash` 存到 localStorage / IndexedDB；刷新或断网重连后重新走 init，服务端会把已完成的分片还给你。

---

## 5. 自检覆盖了什么（28 项）

```bash
dotnet run --project tests/SelfTest/SelfTest.csproj -c Release
```

自检会在**同一进程内启动两个真实 Kestrel 实例**（端口自动分配），指向同一个存储目录，用真实 HttpClient 打完整流程：

- **场景 1** 断点续传 + 双实例：故意只传 3/5 片 → status 看到 `missingChunks=[3,4]` → 在实例 B 查到 A 的会话 → 模拟客户端重启重新 init 拿回同一 uploadId → A→B→A 跳着传完 → 合并下载 SHA-256 一致。
- **场景 2** 幂等：同一片重复传、`complete` 重复调用。
- **场景 3** 秒传：相同哈希零字节上传。
- **场景 4** Range 下载：206 / `Content-Range` / 416。
- **场景 5** 错误路径：缺片 complete→400、不存在会话→404、abort→204。
- **场景 6** 完整性：故意改坏一片 → 合并后哈希校验拦下。

自检数据落在 `tests/SelfTest/.runtime/store`（已加进 `.gitignore`），跑完可以进去看会话 JSON 和分片文件的现场。

---

## 5·补、xUnit 单元测试与覆盖率（56 项）

和端到端自检互补：单元测试用隔离临时目录 + 真实存储实现（不 mock），粒度到单个方法。

| 测试文件 | 覆盖内容 |
|---|---|
| `UploadServiceTests.cs` | init 参数校验、秒传、按哈希续传、chunk 幂等/尺寸校验、status 进度、complete 合并/哈希校验/幂等、abort、路径穿越防护 |
| `StoreTests.cs` | 会话 JSON 往返、覆盖写、按哈希找回最新未完成会话、分片原子写、乱序合并、合并失败清理临时文件、SHA-256 标准向量 |
| `CompositionTests.cs` | DI 扩展注册、配置覆盖优先级、泛型存储重载、应用工厂、端点注册、过期会话清理 |

覆盖率（`coverlet.collector`，只统计 `ResumableUpload.Core`）：

- **行覆盖率 100%**（129 / 129）
- **分支覆盖率 86.4%**（19 / 22）
- 剩余 3 个未覆盖分支是 `BuildCompleteResponse` 里防御性的 null/empty 兜底组合，现实运行路径走不到。

覆盖率报告在 `tests/UnitTests/TestResults/<guid>/coverage.cobertura.xml`。

> 写单元测试的过程抓到并修复了两个真实 bug：
> 1. `InitAsync` 原来只校验 hash 长度不校验字符——传 64 个 `z` 能被接受，合并后 `GetDownloadPath` 的 `NormalizeId` 会拒绝，文件传完却下载不了。
> 2. `BuildCompleteResponse` 用 `??` 串联 fileId，空字符串哈希不会触发回退——没有声明 hash 的会话在**幂等重试 complete** 时会拿到空 fileId。改用 `string.IsNullOrEmpty` 显式判断。

---

## 6. 生产落地：把本地实现换成 Redis + 对象存储

这是从"能跑的 demo"到"能上生产的微服务"的关键两步。类库提供了泛型重载，**只需一行换掉存储类型，业务层零改动**：

```csharp
builder.Services.AddResumableUpload<RedisUploadSessionStore, S3ChunkStore>(builder.Configuration);
```

### 6.1 会话状态 → Redis

实现 `IUploadSessionStore`，用 Redis String 存会话 JSON、Set 存已传片（避免读-改-写竞态）：

```csharp
// 注册：builder.Services.AddSingleton<IUploadSessionStore, RedisUploadSessionStore>();
public sealed class RedisUploadSessionStore : IUploadSessionStore
{
    private readonly IConnectionMultiplexer _redis; // StackExchange.Redis
    private static readonly JsonSerializerOptions Json = new();

    public async Task<UploadSession?> GetAsync(string id, CancellationToken ct = default)
    {
        var json = await _redis.GetDatabase().StringGetAsync($"upload:{id}");
        return json.HasValue ? JsonSerializer.Deserialize<UploadSession>(json!, Json) : null;
    }

    public async Task SaveAsync(UploadSession s, CancellationToken ct = default)
        => await _redis.GetDatabase().StringSetAsync(
            $"upload:{s.UploadId}", JsonSerializer.Serialize(s, Json),
            expiry: TimeSpan.FromHours(24));   // TTL 自动过期，不用自己写清理任务

    // 已传片用 Set 原子累加：
    // await db.SetAddAsync($"upload:{id}:chunks", index);
    // var uploaded = (await db.SetMembersAsync(...)).Select(...)
}
```

`FindResumableByHashAsync` 在生产里不要用遍历：维护一个 `hash → uploadId` 的索引键（String），init 时直接 `StringGetAsync` 命中。

`AppInitAsync` 里初始化 Redis 连接：`ConnectionMultiplexer.Connect(builder.Configuration.GetConnectionString("Redis")!)`

### 6.2 分片与最终文件 → S3 / MinIO

实现 `IChunkStore`，把方法映射到 S3 Multipart Upload：

| 本案例方法 | S3 API | 注意 |
|---|---|---|
| `InitAsync` 里创建会话 | `CreateMultipartUpload` | 拿到服务端的 `UploadId`，存进会话 |
| `SaveChunkAsync` | `UploadPart` | **S3 part 编号从 1 开始**，本案例 index 从 0 开始，要 `+1`；响应 ETag 要存下来 |
| `MergeAsync` | `CompleteMultipartUpload` | 传 `(PartNumber, ETag)` 列表，由 S3 负责合并，应用不用自己拼文件 |
| `DeleteChunksAsync` | `AbortMultipartUpload` | 取消上传时清理服务端临时部件，避免产生存储费用 |
| `ComputeSha256Async` | 读对象流计算 | 或直接用 S3 的 Checksum 能力做服务端校验 |

这样 `CompleteAsync` 里的"跨进程文件锁"也可以省掉——S3 的 Complete 本身是幂等/冲突安全的，再把锁换成 Redis 分布式锁（RedLock）兜底即可。

### 6.3 部署清单

- **存储必须共享**：多副本时分片目录不能用 `ReadWriteOnce` PVC（不同节点挂不上）。要么对象存储，要么 `ReadWriteMany`（NFS / CephFS）。
- **不需要会话粘滞**：状态在外部存储，Ingress 开负载均衡即可。
- **Nginx / Ingress 超时**：`proxy_request_buffering off;` `client_max_body_size 0;` `proxy_read_timeout 300s;`——大文件上传的头号杀手就是代理层超时和缓冲。
- **鉴权**：本案例没做鉴权，生产必须给所有端点加认证，并且**把会话绑定到用户**（`session.UserId == currentUser`），否则拿到 uploadId 的人都能操作。
- **限流**：对 `PUT chunk` 做每用户并发限制，防止恶意调用打满存储。
- **TTL**：本地版靠 `ExpiredSessionCleaner`；Redis 版直接用 Key TTL，省心。
- **可观测**：给 init/complete 打点（文件大小、分片数、耗时、哈希校验失败次数）。

---

## 7. 配置说明

`appsettings.json` 的 `Upload` 节：

| 字段 | 默认 | 含义 |
|---|---|---|
| `ChunkSize` | 5 MiB | 客户端没指定时的默认分片大小 |
| `MaxChunkSize` | 100 MiB | 单片上限，防声明超大分片 |
| `MaxChunks` | 10000 | 单文件最多片数（对齐 S3 限制） |
| `MaxFileSize` | 1 TiB | 单文件总大小上限 |
| `SessionTtlHours` | 24 | 未完成会话存活时间 |
| `StorageRoot` | `./upload-store` | 存储根目录（生产指向共享卷） |
| `InstantUploadEnabled` | true | 是否开启秒传 |

---

## 8. 已知边界（诚实清单）

1. **无鉴权 / 无租户隔离**：会话只按 uploadId 寻址，拿到 id 即可操作。生产必须加用户绑定。
2. **本地文件锁只在同机有效**：多机并发 complete 需要 Redis 分布式锁；S3 版可省。
3. **会话按 fileHash 复用**：多人上传内容完全相同的文件会共享同一会话（内容相同无害，但文件名取第一次的）。生产应按 `(userId, fileHash)` 建索引。
4. **没有客户端 SDK**：上面第 4 节给了 JS 伪代码，直接抄即可。
5. **不是 tus**：没有实现 tus 的 `Upload-Offset` / `PATCH` 语义；需要对接 Uppy 等 tus 客户端时要加协议适配层。
