// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils.Resilience;

/// <summary>
/// 校验全局超时与弹性策略的冲突。
/// </summary>
/// <remarks>
/// 任一客户端的 <see cref="MudHttpClientOptions.TimeoutSeconds"/> 小于重试总时间预估值时记警告，
/// 提示全局超时可能打断重试流程；不阻断启动。
/// </remarks>
internal sealed class ResilienceOptionsCrossValidator : IPostConfigureOptions<ResilienceOptions>
{
    private readonly MudHttpClientApplicationOptions? _appOptions;
    private readonly ILogger<ResilienceOptionsCrossValidator> _logger;

    /// <summary>
    /// 初始化 <see cref="ResilienceOptionsCrossValidator"/> 实例。
    /// </summary>
    /// <param name="appOptions">HttpClient 应用配置选项（可选，从 DI 解析）。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    public ResilienceOptionsCrossValidator(
        IOptions<MudHttpClientApplicationOptions>? appOptions = null,
        ILogger<ResilienceOptionsCrossValidator>? logger = null)
    {
        _appOptions = appOptions?.Value;
        _logger = logger ?? NullLogger<ResilienceOptionsCrossValidator>.Instance;
    }

    /// <inheritdoc />
    public void PostConfigure(string? name, ResilienceOptions? options)
    {
        if (options == null)
            return;

        if (_appOptions == null)
        {
            _logger.LogDebug(
                "未检测到 MudHttpClientApplicationOptions（未通过 AddMudHttpClientsFromConfiguration 注册），跳过 HttpClient.Timeout 与 Polly 重试/超时的跨选项校验。");
            return;
        }

        // 仅当重试和超时均启用时才校验
        if (!options.Retry.Enabled || !options.Timeout.Enabled)
            return;

        // 查找所有已配置客户端中设置了 TimeoutSeconds 的最小值
        int? minHttpClientTimeoutSeconds = null;
        foreach (var kvp in _appOptions.Clients)
        {
            if (kvp.Value.TimeoutSeconds.HasValue)
            {
                if (!minHttpClientTimeoutSeconds.HasValue || kvp.Value.TimeoutSeconds.Value < minHttpClientTimeoutSeconds.Value)
                    minHttpClientTimeoutSeconds = kvp.Value.TimeoutSeconds.Value;
            }
        }

        if (!minHttpClientTimeoutSeconds.HasValue)
            return;

        // 计算重试总时间（含延迟 + 单次超时 × 重试次数）
        var maxRetryAttempts = options.Retry.MaxRetryAttempts;
        var delayMs = options.Retry.DelayMilliseconds;

        double totalRetryDelaySeconds;
        if (options.Retry.UseExponentialBackoff)
        {
            totalRetryDelaySeconds = delayMs * (Math.Pow(2, maxRetryAttempts) - 1) / 1000.0;
        }
        else
        {
            totalRetryDelaySeconds = delayMs * maxRetryAttempts / 1000.0;
        }

        // 总重试时间 = 重试延迟 + (重试次数 + 1) × 单次超时
        // 其中 +1 是首次请求
        var totalRetryTimeSeconds = totalRetryDelaySeconds + (maxRetryAttempts + 1) * options.Timeout.TimeoutSeconds;

        if (minHttpClientTimeoutSeconds.Value < totalRetryTimeSeconds)
        {
            _logger.LogWarning(
                "HttpClient.Timeout（{HttpClientTimeout} 秒）小于重试总时间预估（{TotalRetryTime:F1} 秒 = 重试延迟 {RetryDelay:F1} 秒 + {RetryAttempts} 次尝试 × 超时 {PerAttemptTimeout} 秒）。" +
                "HttpClient 全局超时可能打断正常的重试流程。建议将 MudHttpClientOptions.TimeoutSeconds 设置为略大于 Retry.MaxRetryAttempts × Timeout.TimeoutSeconds + 总重试延迟。",
                minHttpClientTimeoutSeconds.Value,
                totalRetryTimeSeconds,
                totalRetryDelaySeconds,
                maxRetryAttempts + 1,
                options.Timeout.TimeoutSeconds);
        }
    }
}
