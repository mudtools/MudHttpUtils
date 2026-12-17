// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils.Resilience;

/// <summary>
/// 校验重试方法与幂等开关的语义冲突。
/// </summary>
/// <remarks>
/// <see cref="RetryOptions.AllowNonIdempotentRetry"/> 为 <c>true</c> 时方法集合被忽略，
/// 若集合同时偏离默认值则记警告，避免"只放开部分方法"的语义误判；不阻断启动。
/// </remarks>
internal sealed class ResilienceOptionsPostConfigure : IPostConfigureOptions<ResilienceOptions>
{
    /// <summary>与 <see cref="RetryOptions.RetryableHttpMethods"/> 默认值一致的基线。</summary>
    private static readonly HashSet<string> DefaultMethods =
        new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS", "PUT", "DELETE", "TRACE" };

    private readonly ILogger<ResilienceOptionsPostConfigure> _logger;

    public ResilienceOptionsPostConfigure(ILogger<ResilienceOptionsPostConfigure>? logger = null)
        => _logger = logger ?? NullLogger<ResilienceOptionsPostConfigure>.Instance;

    /// <inheritdoc />
    public void PostConfigure(string? name, ResilienceOptions options)
    {
        if (options?.Retry is null)
            return;

        if (!options.Retry.AllowNonIdempotentRetry)
            return;

        var methods = options.Retry.RetryableHttpMethods;
        if (methods is null)
            return;

        if (!methods.SetEquals(DefaultMethods))
        {
            MudHttpClientLog.RetryableHttpMethodsIgnored(_logger);
        }
    }
}
