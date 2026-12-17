// ============================================================================
// 第 7 站 · 端到端自检（看"效果"的那套测试）
// ============================================================================
// 和 UnitTests 的分工：那边是单方法级的"规则"验证，这边真发 HTTP 请求、真起
// 两个 Kestrel 实例（A 和 B 指向同一个存储），验证"请求在实例间跳转仍能续传"。
// 六个场景：① 断点续传+双实例 ② 幂等 ③ 秒传 ④ Range 下载(206/416)
//          ⑤ 错误路径 ⑥ 合并哈希校验。
// 不用先手动启动服务——本程序自己拉起两个实例，跑完自动关。
// 自洽性：任何一项 Check 失败，最后 return 1（非零退出码），可挂 CI。
// 现场数据落在 .runtime/store，可进去看会话 JSON 和分片文件。
// ============================================================================

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using ResumableUploadApi;

Console.OutputEncoding = Encoding.UTF8;

// 自检输出只保留我们自己的断言行，屏蔽框架请求日志。
Environment.SetEnvironmentVariable("Logging__LogLevel__Default", "Warning");
Environment.SetEnvironmentVariable("Logging__LogLevel__Microsoft.AspNetCore", "Warning");

// 所有自检数据落在项目内（不是 /tmp），方便随时查看现场。
var storeRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".runtime", "store"));
if (Directory.Exists(storeRoot)) Directory.Delete(storeRoot, recursive: true);
Directory.CreateDirectory(storeRoot);

const int chunkSize = 256 * 1024;
var fileData = Enumerable.Range(0, 1_300_000).Select(i => (byte)(i % 251)).ToArray();
var fileHash = Convert.ToHexString(SHA256.HashData(fileData)).ToLowerInvariant();
var totalChunks = (int)Math.Ceiling((double)fileData.Length / chunkSize);

int passed = 0, failed = 0;

void Check(bool condition, string message)
{
    if (condition) { passed++; Console.WriteLine($"  [PASS] {message}"); }
    else { failed++; Console.WriteLine($"  [FAIL] {message}"); }
}

void Section(string title)
{
    Console.WriteLine();
    Console.WriteLine($"=== {title} ===");
}

byte[] Chunk(int index)
{
    var offset = index * chunkSize;
    return fileData.Skip(offset).Take(Math.Min(chunkSize, fileData.Length - offset)).ToArray();
}

async Task<(HttpStatusCode code, string body, byte[] raw, HttpResponseMessage resp)> Send(
    HttpClient client, HttpMethod method, string url, HttpContent? content = null)
{
    using var request = new HttpRequestMessage(method, url);
    if (content is not null) request.Content = content;
    var response = await client.SendAsync(request);
    var bytes = await response.Content.ReadAsByteArrayAsync();
    return (response.StatusCode, Encoding.UTF8.GetString(bytes), bytes, response);
}

JsonElement Json(string body)
{
    using var doc = JsonDocument.Parse(body);
    return doc.RootElement.Clone();
}

async Task<JsonElement> InitAsync(HttpClient client, string fileName, string? hash = null)
{
    var payload = JsonSerializer.Serialize(new
    {
        fileName,
        fileSize = fileData.Length,
        chunkSize,
        fileHash = hash
    });
    var r = await Send(client, HttpMethod.Post, "/api/uploads/init",
        new StringContent(payload, Encoding.UTF8, "application/json"));
    if (r.code is not (HttpStatusCode.OK or HttpStatusCode.Created))
        throw new Exception($"init failed: {(int)r.code} {r.body}");
    return Json(r.body);
}

async Task<JsonElement> PutChunkAsync(HttpClient client, string uploadId, int index, byte[]? bytes = null)
{
    var r = await Send(client, HttpMethod.Put, $"/api/uploads/{uploadId}/chunks/{index}",
        new ByteArrayContent(bytes ?? Chunk(index)));
    if (r.code != HttpStatusCode.OK)
        throw new Exception($"chunk {index} failed: {(int)r.code} {r.body}");
    return Json(r.body);
}

async Task<JsonElement> StatusAsync(HttpClient client, string uploadId)
{
    var r = await Send(client, HttpMethod.Get, $"/api/uploads/{uploadId}/status");
    if (r.code != HttpStatusCode.OK)
        throw new Exception($"status failed: {(int)r.code} {r.body}");
    return Json(r.body);
}

async Task<(WebApplication app, string url)> StartInstanceAsync()
{
    var app = UploadApp.Build(o =>
    {
        o.StorageRoot = storeRoot; // 两个实例指向同一个存储 = 共享状态
        o.ChunkSize = chunkSize;
    });
    app.Urls.Add("http://127.0.0.1:0"); // 端口 0 = 让 Kestrel 自动分配
    await app.StartAsync();
    var address = app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.First();
    return (app, address);
}

Console.WriteLine("断点续传 Web API 端到端自检");
Console.WriteLine($"存储目录：{storeRoot}");
Console.WriteLine($"测试文件：{fileData.Length} 字节 / {chunkSize} 字节每片 / 共 {totalChunks} 片");
Console.WriteLine($"SHA-256 ：{fileHash}");

var (instanceA, urlA) = await StartInstanceAsync();
var (instanceB, urlB) = await StartInstanceAsync();
Console.WriteLine($"实例 A：{urlA}");
Console.WriteLine($"实例 B：{urlB}");

using var clientA = new HttpClient { BaseAddress = new Uri(urlA) };
using var clientB = new HttpClient { BaseAddress = new Uri(urlB) };

try
{
    // ---------------- 场景 1：断点续传，请求在两个实例间来回跳 ----------------
    Section("场景 1：断点续传 + 双实例共享状态（微服务核心）");

    var init = await InitAsync(clientA, "report.bin", fileHash);
    var uploadId = init.GetProperty("uploadId").GetString()!;
    Check(init.GetProperty("totalChunks").GetInt32() == totalChunks, $"init 返回正确分片数 {totalChunks}");
    Check(!init.GetProperty("instantComplete").GetBoolean(), "首次上传不走秒传");

    await PutChunkAsync(clientA, uploadId, 0);
    await PutChunkAsync(clientA, uploadId, 1);
    await PutChunkAsync(clientA, uploadId, 2);
    Console.WriteLine("  ... 模拟网络中断：分片 3/4 未上传");

    var statusA = await StatusAsync(clientA, uploadId);
    var uploaded = statusA.GetProperty("uploadedChunks").EnumerateArray().Select(x => x.GetInt32()).ToArray();
    var missing = statusA.GetProperty("missingChunks").EnumerateArray().Select(x => x.GetInt32()).ToArray();
    Check(uploaded.SequenceEqual(new[] { 0, 1, 2 }), "断点可见：已收到 [0,1,2]");
    Check(missing.SequenceEqual(new[] { 3, 4 }), "断点可见：缺 [3,4]");
    Check(Math.Abs(statusA.GetProperty("progress").GetDouble() - 0.6) < 0.001, "进度 = 0.6");

    var statusB = await StatusAsync(clientB, uploadId);
    Check(statusB.GetProperty("uploadId").GetString() == uploadId,
        "★ 换到实例 B 查到同一个会话（状态已外置，不在实例内存里）");

    await PutChunkAsync(clientB, uploadId, 3);
    var statusB2 = await StatusAsync(clientB, uploadId);
    var missing2 = statusB2.GetProperty("missingChunks").EnumerateArray().Select(x => x.GetInt32()).ToArray();
    Check(missing2.SequenceEqual(new[] { 4 }), "实例 B 补传后只剩 [4]");

    // 模拟客户端崩溃重启：重新 init 同一个文件，应拿回原会话与已传分片
    var resumed = await InitAsync(clientB, "report.bin", fileHash);
    var resumedId = resumed.GetProperty("uploadId").GetString()!;
    var resumedChunks = resumed.GetProperty("uploadedChunks").EnumerateArray().Select(x => x.GetInt32()).ToArray();
    Check(resumedId == uploadId, "★ 客户端重启后重新 init，拿回同一个 uploadId");
    Check(resumedChunks.SequenceEqual(new[] { 0, 1, 2, 3 }),
        "init 直接返回已传片 [0,1,2,3]（真正的跨进程断点）");

    await PutChunkAsync(clientA, uploadId, 4); // 又跳回实例 A
    var complete = await Send(clientA, HttpMethod.Post, $"/api/uploads/{uploadId}/complete");
    Check(complete.code == HttpStatusCode.OK, "★ 请求在 A→B→A 之间跳转后仍可完成合并");
    var completed = Json(complete.body);
    Check(completed.GetProperty("hash").GetString() == fileHash, "合并后哈希与源文件一致");

    var download = await Send(clientB, HttpMethod.Get, completed.GetProperty("downloadUrl").GetString()!);
    Check(download.code == HttpStatusCode.OK, "从实例 B 也能下载实例 A 合并的文件");
    Check(Convert.ToHexString(SHA256.HashData(download.raw)).ToLowerInvariant() == fileHash,
        "下载内容逐字节完整（SHA-256 校验通过）");

    // ---------------- 场景 2：幂等 ----------------
    Section("场景 2：同一分片重复上传（幂等）");

    var idemInit = await InitAsync(clientA, "idem.bin");
    var idemId = idemInit.GetProperty("uploadId").GetString()!;
    await PutChunkAsync(clientA, idemId, 0);
    var dup = await PutChunkAsync(clientB, idemId, 0);
    Check(dup.GetProperty("uploadedCount").GetInt32() == 1,
        "重复传分片 0 后 uploadedCount 仍是 1（HashSet 去重）");
    for (var i = 1; i < totalChunks; i++) await PutChunkAsync(clientA, idemId, i);
    var idemComplete = await Send(clientB, HttpMethod.Post, $"/api/uploads/{idemId}/complete");
    Check(idemComplete.code == HttpStatusCode.OK, "幂等会话也能正常完成");
    var idemCompleteAgain = await Send(clientA, HttpMethod.Post, $"/api/uploads/{idemId}/complete");
    Check(idemCompleteAgain.code == HttpStatusCode.OK, "complete 重复调用返回成功（幂等）");

    // ---------------- 场景 3：秒传 ----------------
    Section("场景 3：秒传（Instant Upload）");

    var instant = await InitAsync(clientB, "copy-of-report.bin", fileHash);
    Check(instant.GetProperty("instantComplete").GetBoolean(), "相同 SHA-256 直接秒传");
    Check(instant.GetProperty("fileId").GetString() == fileHash, "秒传返回既有 fileId，零字节上传");

    // ---------------- 场景 4：Range 下载（官方 206）----------------
    Section("场景 4：HTTP Range 下载（enableRangeProcessing）");

    using var rangeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/files/{fileHash}");
    rangeRequest.Headers.Range = new RangeHeaderValue(0, 99);
    var rangeResp = await clientA.SendAsync(rangeRequest);
    var rangeBytes = await rangeResp.Content.ReadAsByteArrayAsync();
    Check(rangeResp.StatusCode == HttpStatusCode.PartialContent, "带 Range 头返回 206 Partial Content");
    Check(rangeResp.Content.Headers.ContentRange?.From == 0 &&
          rangeResp.Content.Headers.ContentRange?.To == 99 &&
          rangeResp.Content.Headers.ContentRange?.Length == fileData.Length,
        "Content-Range 头正确");
    Check(rangeBytes.SequenceEqual(fileData.Take(100)), "只返回前 100 字节");

    using var badRangeRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/files/{fileHash}");
    badRangeRequest.Headers.Range = new RangeHeaderValue(fileData.Length, fileData.Length + 10);
    var badRangeResp = await clientA.SendAsync(badRangeRequest);
    Check(badRangeResp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable,
        "越界 Range 返回 416 Range Not Satisfiable");

    // ---------------- 场景 5：错误路径 ----------------
    Section("场景 5：错误路径与取消");

    var badInit = await InitAsync(clientA, "incomplete.bin");
    var badId = badInit.GetProperty("uploadId").GetString()!;
    await PutChunkAsync(clientA, badId, 0);
    var earlyComplete = await Send(clientB, HttpMethod.Post, $"/api/uploads/{badId}/complete");
    Check(earlyComplete.code == HttpStatusCode.BadRequest &&
          earlyComplete.body.Contains("missing chunks"),
        "分片不齐时 complete 返回 400 并列出缺失片");

    var notFound = await Send(clientA, HttpMethod.Get, "/api/uploads/00000000000000000000000000000000/status");
    Check(notFound.code == HttpStatusCode.NotFound, "不存在的会话返回 404");

    var abort = await Send(clientB, HttpMethod.Delete, $"/api/uploads/{badId}");
    Check(abort.code == HttpStatusCode.NoContent, "abort 返回 204");
    var afterAbort = await Send(clientA, HttpMethod.Get, $"/api/uploads/{badId}/status");
    Check(afterAbort.code == HttpStatusCode.NotFound, "abort 后会话不可见，分片目录已清理");

    // ---------------- 场景 6：完整性校验 ----------------
    Section("场景 6：合并时哈希校验（防损坏）");

    // 用一个不存在的声明哈希，避免命中秒传；合并后必然与实际内容不符。
    var declaredHash = "a" + new string('0', 63);
    var corruptInit = await InitAsync(clientA, "corrupt.bin", declaredHash);
    var corruptId = corruptInit.GetProperty("uploadId").GetString()!;
    for (var i = 0; i < totalChunks; i++)
    {
        var bytes = Chunk(i);
        if (i == 1) bytes[0] ^= 0xFF; // 偷偷改坏一片
        await PutChunkAsync(clientA, corruptId, i, bytes);
    }
    var corruptComplete = await Send(clientB, HttpMethod.Post, $"/api/uploads/{corruptId}/complete");
    Check(corruptComplete.code == HttpStatusCode.BadRequest &&
          corruptComplete.body.Contains("hash mismatch"),
        "损坏分片在合并后被哈希校验拦下（400 hash mismatch）");

    var health = await Send(clientA, HttpMethod.Get, "/health");
    Check(health.code == HttpStatusCode.OK, "健康检查端点可用（K8s 探针）");
}
finally
{
    await instanceA.StopAsync();
    await instanceB.StopAsync();
    await instanceA.DisposeAsync();
    await instanceB.DisposeAsync();
}

Console.WriteLine();
Console.WriteLine($"总计：{passed} PASS / {failed} FAIL");
return failed == 0 ? 0 : 1;
