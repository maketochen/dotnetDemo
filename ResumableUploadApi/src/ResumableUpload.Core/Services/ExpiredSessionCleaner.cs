using Microsoft.Extensions.Options;

// ============================================================================
// 第 6 站 · 后台清理服务
// ============================================================================
// 挂了会话不传完就跑路？这个 BackgroundService 每 10 分钟扫一次，
// 把超过 SessionTtlHours（默认 24h）没有活动的会话和残留分片删掉。
// 继承 BackgroundService，由 DI 的 AddHostedService 在应用启动时自动拉起。
// 多副本时每个实例都会跑，但因为状态在共享存储里、删除是幂等的，删重了也无害。
// 类库部分到此结束。接下来看两套测试：
//   tests/SelfTest/Program.cs     端到端（真起两个实例发 HTTP，看"效果"）
//   tests/UnitTests/*.cs          单元（单方法级验证，看"规则"）
// ============================================================================

namespace ResumableUploadApi;

/// <summary>
/// 后台清理：定时删除超时未完成的会话及其残留分片。
/// 生产多副本时每个实例都会跑这个任务——因为状态在共享存储里，删重了也无害（幂等）。
/// </summary>
public sealed class ExpiredSessionCleaner : BackgroundService
{
    private readonly IUploadSessionStore _sessions;
    private readonly IChunkStore _chunks;
    private readonly UploadOptions _options;
    private readonly ILogger<ExpiredSessionCleaner> _logger;

    public ExpiredSessionCleaner(IUploadSessionStore sessions, IChunkStore chunks,
        IOptions<UploadOptions> options, ILogger<ExpiredSessionCleaner> logger)
    {
        _sessions = sessions;
        _chunks = chunks;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                await CleanOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "expired session cleanup failed, will retry next tick");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CleanOnceAsync(CancellationToken ct)
    {
        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromHours(_options.SessionTtlHours);
        foreach (var session in await _sessions.ListAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (session.State == UploadState.Completed) continue;
            if (session.UpdatedAt > cutoff) continue; // 近期有活动（续传会刷新 UpdatedAt）

            await _chunks.DeleteChunksAsync(session.UploadId, ct);
            await _sessions.DeleteAsync(session.UploadId, ct);
            _logger.LogInformation("cleaned expired upload session {UploadId}", session.UploadId);
        }
    }
}
