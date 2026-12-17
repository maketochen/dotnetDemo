// ============================================================================
// 第 3 站 · HTTP 端点层（薄薄一层，别在这里找业务逻辑）
// ============================================================================
// 职责只有两件：把 URL/参数绑定好、把异常翻译成 HTTP 状态码。
// 七个端点对应五步上传流程 + 下载 + 健康检查：
//   POST   /api/uploads/init                      ① 初始化/秒传/续传
//   PUT    /api/uploads/{id}/chunks/{index}       ② 传一片（请求体是原始字节）
//   GET    /api/uploads/{id}/status               ③ 查断点（返回 missingChunks）
//   POST   /api/uploads/{id}/complete             ④ 合并 + 哈希校验
//   DELETE /api/uploads/{id}                      ⑤ 取消
//   GET    /api/files/{fileId}                    下载（支持 Range → 206）
//   GET    /health                                健康检查
// 所有端点都把活转交给 UploadService，然后统一走 Handle() 映射状态码。
// 往下一站：Services/UploadService.cs（★ 真正的业务逻辑在这里）。
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// HTTP 端点层：只负责参数绑定与状态码映射，业务逻辑全在 UploadService。
/// </summary>
public static class UploadEndpoints
{
    public static WebApplication MapUploadEndpoints(this WebApplication app)
    {
        var uploads = app.MapGroup("/api/uploads").WithTags("Resumable Upload");

        // 1. 初始化会话（若命中秒传，返回 instantComplete=true）
        uploads.MapPost("/init", async (InitUploadRequest req, UploadService svc, HttpContext ctx) =>
            await Handle(async () =>
            {
                var result = await svc.InitAsync(req, ctx.RequestAborted);
                return result.InstantComplete
                    ? Results.Ok(result)
                    : Results.Created($"/api/uploads/{result.UploadId}/status", result);
            }));

        // 2. 上传单片：请求体就是这一片的原始字节（流式，不落地到内存大数组）
        uploads.MapPut("/{uploadId}/chunks/{index:int}",
            async (string uploadId, int index, HttpRequest request, UploadService svc) =>
                await Handle(async () => Results.Ok(
                    await svc.UploadChunkAsync(uploadId, index, request.Body, request.HttpContext.RequestAborted))));

        // 3. 断点查询：客户端拿到 missingChunks 后只补传缺的片
        uploads.MapGet("/{uploadId}/status", async (string uploadId, UploadService svc, HttpContext ctx) =>
            await Handle(async () => Results.Ok(await svc.GetStatusAsync(uploadId, ctx.RequestAborted))));

        // 4. 合并完成
        uploads.MapPost("/{uploadId}/complete", async (string uploadId, UploadService svc, HttpContext ctx) =>
            await Handle(async () => Results.Ok(await svc.CompleteAsync(uploadId, ctx.RequestAborted))));

        // 5. 取消上传，清理分片
        uploads.MapDelete("/{uploadId}", async (string uploadId, UploadService svc, HttpContext ctx) =>
            await Handle(async () =>
            {
                await svc.AbortAsync(uploadId, ctx.RequestAborted);
                return Results.NoContent();
            }));

        // 6. 下载。enableRangeProcessing: true 是官方的 Range 支持开关：
        //    带 Range 头 → 206 Partial Content + Content-Range；不满足 → 416。
        app.MapGet("/api/files/{fileId}", (string fileId, UploadService svc) =>
        {
            var path = svc.GetDownloadPath(fileId);
            if (!File.Exists(path))
                return Results.NotFound(new { error = $"file '{fileId}' not found" });

            return Results.File(path, contentType: "application/octet-stream", enableRangeProcessing: true);
        });

        // 微服务健康检查探针（K8s liveness/readiness 直接指这里）
        app.MapGet("/health", () => Results.Ok(new { status = "healthy", utc = DateTimeOffset.UtcNow }));

        return app;
    }

    /// <summary>统一把领域异常映射成 HTTP 状态码，端点里不散落 try/catch。</summary>
    private static async Task<IResult> Handle(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (BadHttpRequestException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new { error = ex.Message });
        }
    }
}
