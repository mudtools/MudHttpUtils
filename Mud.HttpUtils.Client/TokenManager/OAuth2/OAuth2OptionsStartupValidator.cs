// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>
/// OAuth2 选项的启动期强制校验（fail-fast）。
/// </summary>
/// <remarks>
/// <para><see cref="OAuth2OptionsValidator"/> 只在选项首次被访问时懒校验，配置错误会推迟到首次取令牌才暴露；本服务在启动期主动
/// 读取一次选项，使配置错误在启动阶段即以 <see cref="OptionsValidationException"/> 抛出。</para>
/// <para>仅在存在 Host 的应用（ASP.NET Core / Worker / Generic Host）中生效：非 Host 场景不会启动托管服务，仍由懒校验兜底。</para>
/// </remarks>
internal sealed class OAuth2OptionsStartupValidator : IHostedService
{
    private readonly IOptions<OAuth2Options> _options;

    /// <summary>初始化启动期校验器。</summary>
    /// <param name="options">OAuth2 选项（读取 <c>Value</c> 即触发 <c>IValidateOptions</c> 链）。</param>
    public OAuth2OptionsStartupValidator(IOptions<OAuth2Options> options)
    => _options = options ?? throw new ArgumentNullException(nameof(options));

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 触发校验；校验失败会抛 OptionsValidationException（fail-fast，符合启动期语义）。
        _ = _options.Value;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
