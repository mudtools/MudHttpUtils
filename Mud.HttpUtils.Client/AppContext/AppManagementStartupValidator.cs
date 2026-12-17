// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>
/// 校验多应用管理接线的启动托管服务。
/// </summary>
/// <remarks>
/// 启动时消费 <see cref="MudHttpAppManagementOptions"/> 的开关：按 Require 项决定缺失接线是抛
/// <see cref="InvalidOperationException"/> 阻断启动还是仅记警告，并校验声明的应用键均已注册。
/// </remarks>
internal sealed class AppManagementStartupValidator : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly MudHttpAppManagementOptions _options;
    private readonly ILogger _logger;

    public AppManagementStartupValidator(
    IServiceProvider serviceProvider,
    IOptions<MudHttpAppManagementOptions> options,
    ILogger<AppManagementStartupValidator>? logger = null)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _options = options?.Value ?? new MudHttpAppManagementOptions();
        _logger = logger ?? NullLogger<AppManagementStartupValidator>.Instance;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var fatal = new List<string>();
        var warnings = new List<string>();

        var holder = _serviceProvider.GetService<IAppContextHolder>();
        if (holder == null)
        {
            Add(fatal, warnings, _options.RequireAppContextHolder,
            "IAppContextHolder 未注册。多应用/多租户场景下必须注册，请调用 services.AddMudHttpAppContextHolder()。");
        }

        var appManager = _serviceProvider.GetService<IAppManager<IMudAppContext>>();

        // 判定须覆盖"未注册"与"已注册但无可用应用"（源生成器可能自动注册空的 DefaultAppManager）。
        // 可用性口径由 AppManagerProbe 单点提供（与健康检查同源）。
        if (!AppManagerProbe.HasAnyUsableApp(appManager))
        {
            Add(fatal, warnings, _options.RequireAppManager,
            "IAppManager<IMudAppContext> 未注册或未注册任何可用应用（源生成器可能自动注册了空的 DefaultAppManager；"
            + "仅以 RegisterLazy 声明而未设默认应用同样视为不可用）。"
            + "请显式注册应用管理器并调用 RegisterApp，或 RegisterLazy(appKey, factory, isDefault: true)。");
        }

        var authorizer = _serviceProvider.GetService<IAppAccessAuthorizer>();
        if (authorizer == null)
        {
            Add(fatal, warnings, _options.RequireAppAccessAuthorizer,
            "IAppAccessAuthorizer 未注册。MT-02起 UseApp/BeginScope(appKey) 在未注册授权器时直接抛异常；" +
            "多租户宿主请注册业务授权器，单应用/受信场景请显式注册 Mud.HttpUtils.AllowAllAppAccessAuthorizer。");
        }

        // RegisteredAppKeys 闭合校验：仅当应用管理器可用时有意义。
        if (appManager != null)
        {
            foreach (var appKey in _options.RegisteredAppKeys)
            {
                if (string.IsNullOrWhiteSpace(appKey))
                    continue;

                if (!appManager.HasApp(appKey))
                {
                    Add(fatal, warnings, _options.RequireRegisteredAppKeys,
                    $"MudHttpAppManagementOptions.RegisteredAppKeys 声明了应用 '{AppKeyValidator.ToSafeText(appKey)}'，但应用管理器中未注册该应用。");
                }
            }
        }

        // 诊断 A：后注册的 ITokenManagerRegistry 被 TryAdd 忽略 —— EventId 194 告警（注册期无日志器，延迟至此输出）。
        var registrationDiagnostics = _serviceProvider.GetService<TokenManagerRegistrationDiagnostics>();
        if (registrationDiagnostics != null && registrationDiagnostics.RegistryRegistrationSuppressed)
        {
            var registeredTypeName = _serviceProvider.GetService<ITokenManagerRegistry>()?.GetType().Name ?? "ITokenManagerRegistry";
            MudHttpClientLog.TokenManagerRegistryRegistrationSuppressed(_logger, registeredTypeName);
        }

        // 诊断 B：同一管理器类型重复注册（描述符叠加）—— EventId 195 告警（每类型一条）。
        if (registrationDiagnostics != null)
        {
            foreach (var managerType in registrationDiagnostics.DuplicatedManagerTypes)
            {
                MudHttpClientLog.TokenManagerTypeRegisteredTwice(_logger, managerType.Name);
            }
        }

        // 诊断 C：TokenManagerKeyRegistry 重复键 —— 默认 Error 抛出，逃生开关降级 Warning。
        if (_serviceProvider.GetService<ITokenManagerRegistry>() is TokenManagerKeyRegistry keyRegistry && keyRegistry.DuplicateKeys.Count > 0)
        {
            var keys = string.Join(", ", keyRegistry.DuplicateKeys.OrderBy(k => k, StringComparer.Ordinal).Select(k => AppKeyValidator.ToSafeText(k)));
            Add(fatal, warnings, !_options.AllowDuplicateTokenManagerKeys,
            $"TokenManagerKeyRegistry 存在重复令牌管理器键（序数比较）：{keys}。" +
            "重复键会让 Resolve 命中错误的管理器、errcode 令牌自愈静默失效；请改用唯一键，" +
            "或有意按「后键覆盖」复用键时设置 MudHttpAppManagementOptions.AllowDuplicateTokenManagerKeys = true。");
        }

        foreach (var message in warnings)
        {
            _logger.LogWarning("多应用管理接线不完整（告警）：{Message}", message);
        }

        if (fatal.Count > 0)
        {
            throw new InvalidOperationException(
            "多应用管理接线不完整：\n" + string.Join("\n", fatal.Select((e, i) => $" {i + 1}. {e}")));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static void Add(List<string> fatal, List<string> warnings, bool isFatal, string message)
    {
        if (isFatal)
            fatal.Add(message);
        else
            warnings.Add(message);
    }
}
