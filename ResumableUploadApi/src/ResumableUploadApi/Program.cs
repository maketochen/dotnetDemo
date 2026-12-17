using ResumableUploadApi;

// ============================================================================
// 断点续传 Web API —— 宿主入口
// ============================================================================
// 整个项目分两层：
//   · src/ResumableUpload.Core  —— 可复用类库，全部业务逻辑都在这里（真正的工程主体）
//   · src/ResumableUploadApi    —— 宿主，只有一个入口文件（本文件），负责把类库跑起来
// 换一个 Web 项目复用时，只要引用类库 + 写下面那两行（见类库 README）。
//
// 【第一次打开？按这个顺序读，每条都是"第 N 站"标注在对应文件顶部】
//   第 1 站  Models/UploadModels.cs          数据长什么样：会话 + 5 个请求/响应 DTO
//   第 2 站  UploadApp.cs                    应用怎么组装起来（本文件就是调它）
//   第 2 站  DependencyInjection/...Extensions.cs  一行注册背后的 DI 装配
//   第 3 站  Endpoints/UploadEndpoints.cs    HTTP 端点：URL → 业务方法的薄映射层
//   第 4 站  Services/UploadService.cs       ★ 核心业务：init/chunk/status/complete/abort
//   第 5 站  Stores/UploadSessionStore.cs    会话状态怎么存（微服务可替换点 ①）
//   第 5 站  Stores/ChunkStore.cs            分片字节怎么存（微服务可替换点 ②）
//   第 6 站  Services/ExpiredSessionCleaner.cs  过期会话的后台清理
//   第 7 站  ../tests/SelfTest/Program.cs    端到端自检：真起两个实例跑一遍全流程
//   第 8 站  ../tests/UnitTests/*.cs         单元测试：56 项，逐方法锁定行为
//
// 【两条命令】
//   启动服务：dotnet run --project src/ResumableUploadApi/ResumableUploadApi.csproj
//   端到端自检（不用先启服务，自己拉起两个实例）：
//             dotnet run --project tests/SelfTest/SelfTest.csproj -c Release
//   单元测试：dotnet test tests/UnitTests/UnitTests.csproj -c Release
// ============================================================================

var app = UploadApp.Build();
app.Run();

/// <summary>暴露给测试程序集（将来用 WebApplicationFactory 时不用改可见性）。</summary>
public partial class Program { }
