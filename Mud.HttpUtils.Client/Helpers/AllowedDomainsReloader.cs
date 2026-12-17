// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>把配置中的白名单重放到校验器。</summary>
/// <remarks>
/// 构造时应用一次当前配置，随后订阅 <see cref="IOptionsMonitor{TOptions}.OnChange"/> 重放变更。
/// 单例注册，随容器释放取消订阅。
/// </remarks>
internal sealed class AllowedDomainsReloader : IDisposable
{
    private readonly ILogger<AllowedDomainsReloader> _logger;
    private readonly IDisposable? _subscription;

    public AllowedDomainsReloader(
    IOptionsMonitor<MudHttpClientApplicationOptions> monitor,
    ILogger<AllowedDomainsReloader>? logger = null)
    {
        _logger = logger ?? NullLogger<AllowedDomainsReloader>.Instance;

        // 首次立即应用（幂等：与注册期的一次性应用结果一致）
        Apply(monitor.CurrentValue);
        // 变更重放
        _subscription = monitor.OnChange(Apply);
    }

    private void Apply(MudHttpClientApplicationOptions? options)
    {
        var domains = options?.AllowedDomains ?? new List<string>();

        // 只替换配置来源桶：运行期新增的域名不参与重放，避免热更新后丢失。
        UrlValidator.SetConfigurationDomains(domains);

        // 同步「白名单是否允许非 HTTPS」逃生门（首次应用 + 热更新重放均生效）。
        UrlValidator.SetAllowInsecureWhitelistedDomains(options?.AllowInsecureWhitelistedDomains ?? false);

        MudHttpClientLog.AllowedDomainsApplied(_logger, domains.Count);
    }

    /// <inheritdoc />
    public void Dispose() => _subscription?.Dispose();
}
