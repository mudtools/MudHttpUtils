// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>
/// 收到 401 时刷新令牌并重试请求的委托处理器。
/// </summary>
/// <remarks>
/// 应挂在消息处理管道内层；不得挂到 OAuth2 令牌端点所用的 <see cref="System.Net.Http.HttpClient"/> 上，否则令牌端点的 401 会在刷新调用栈内等待自身而永久挂起。
/// 按 <see cref="TokenRecoveryOptions.RecoveryMaxRetries"/> 重试，令牌注入位置（Header/Cookie/Query）取自 <see cref="TokenRecoveryContext"/>，缺失时回退 Authorization 头。
/// 提供 <see cref="IUserTokenManager"/> 时走用户级恢复，用户标识取自上下文或 <see cref="ICurrentUserContext"/>。
/// </remarks>
/// <example>
/// <code>
/// services.AddHttpClient("MyApi")
/// .AddHttpMessageHandler&lt;TokenRecoveryDelegatingHandler&gt;();
/// </code>
/// </example>
public class TokenRecoveryDelegatingHandler : DelegatingHandler
{
    private readonly TokenRecoveryExecutor _recoveryExecutor;

    /// <summary>
    /// 初始化令牌恢复委托处理器。
    /// </summary>
    /// <param name="tokenManager">令牌管理器，用于刷新和失效令牌。</param>
    /// <param name="options">令牌恢复配置选项（可选）。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    /// <param name="appContextHolder">应用上下文持有器（可选），用于恢复链路的租户绑定守卫。</param>
    /// <remarks>
    /// internal：与带 <see cref="IOptionsMonitor{T}"/> 的重载元数相同，同时公开会使容器解析抛「构造不明确」异常
    /// （<c>ActivatorUtilitiesConstructorAttribute</c> 对容器默认构造选择无效）。
    /// 处理器经容器解析该类型注册，故只保留唯一公共构造。
    /// </remarks>
    internal TokenRecoveryDelegatingHandler(
    ITokenManager tokenManager,
    TokenRecoveryOptions? options = null,
    ILogger<TokenRecoveryDelegatingHandler>? logger = null,
    IAppContextHolder? appContextHolder = null,
    MudMultiTenantOptions? multiTenantOptions = null)
    {
        _recoveryExecutor = new TokenRecoveryExecutor(
        tokenManager, options: options, logger: logger, appContextHolder: appContextHolder, multiTenantOptions: multiTenantOptions);
    }

    /// <summary>
    /// 初始化令牌恢复委托处理器（支持用户级令牌恢复）。
    /// </summary>
    /// <param name="tokenManager">令牌管理器，用于刷新和失效令牌。</param>
    /// <param name="userTokenManager">用户令牌管理器，用于用户级令牌恢复（可选）。</param>
    /// <param name="currentUserContext">当前用户上下文，用于获取用户 ID（可选）。</param>
    /// <param name="options">令牌恢复配置选项（可选）。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    /// <param name="managerRegistry">令牌管理器注册表（可选），按键路由恢复链路。</param>
    /// <param name="appContextHolder">应用上下文持有器（可选），用于恢复链路的租户绑定守卫。</param>
    /// <remarks>internal，理由见唯一公共构造的说明；外部请使用带 <see cref="IOptionsMonitor{T}"/> 的重载（支持热更新）。</remarks>
    internal TokenRecoveryDelegatingHandler(
    ITokenManager tokenManager,
    IUserTokenManager? userTokenManager,
    ICurrentUserContext? currentUserContext = null,
    TokenRecoveryOptions? options = null,
    ILogger<TokenRecoveryDelegatingHandler>? logger = null,
    ITokenManagerRegistry? managerRegistry = null,
    IAppContextHolder? appContextHolder = null,
    MudMultiTenantOptions? multiTenantOptions = null)
    {
        _recoveryExecutor = new TokenRecoveryExecutor(
        tokenManager, userTokenManager, currentUserContext, options, logger, managerRegistry, appContextHolder, multiTenantOptions);
    }

    /// <summary>
    /// 初始化令牌恢复委托处理器，支持配置热更新（IOptionsMonitor）。
    /// </summary>
    /// <param name="tokenManager">令牌管理器，用于刷新和失效令牌。</param>
    /// <param name="optionsMonitor">令牌恢复配置选项监视器，支持热更新。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    /// <param name="appContextHolder">应用上下文持有器（可选），用于恢复链路的租户绑定守卫。</param>
    public TokenRecoveryDelegatingHandler(
    ITokenManager tokenManager,
    IOptionsMonitor<TokenRecoveryOptions> optionsMonitor,
    ILogger<TokenRecoveryDelegatingHandler>? logger = null,
    IAppContextHolder? appContextHolder = null,
    MudMultiTenantOptions? multiTenantOptions = null)
    {
        _recoveryExecutor = new TokenRecoveryExecutor(
        tokenManager, optionsMonitor, logger, appContextHolder, multiTenantOptions);
    }

    /// <summary>
    /// 初始化令牌恢复委托处理器（用户级恢复 + 配置热更新）。
    /// </summary>
    /// <remarks>
    /// 唯一公共构造，<c>ActivatorUtilitiesConstructorAttribute</c> 标注确保容器与 ActivatorUtilities 一致选择此入口。
    /// </remarks>
    /// <param name="tokenManager">令牌管理器，用于刷新和失效令牌。</param>
    /// <param name="userTokenManager">用户令牌管理器，用于用户级令牌恢复（可选）。</param>
    /// <param name="currentUserContext">当前用户上下文，用于获取用户 ID（可选）。</param>
    /// <param name="optionsMonitor">令牌恢复配置选项监视器，支持热更新。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    /// <param name="managerRegistry">令牌管理器注册表（可选），按键路由恢复链路。</param>
    /// <param name="appContextHolder">应用上下文持有器（可选），用于恢复链路的租户绑定守卫。</param>
    [ActivatorUtilitiesConstructor]
    public TokenRecoveryDelegatingHandler(
    ITokenManager tokenManager,
    IUserTokenManager? userTokenManager,
    ICurrentUserContext? currentUserContext,
    IOptionsMonitor<TokenRecoveryOptions> optionsMonitor,
    ILogger<TokenRecoveryDelegatingHandler>? logger = null,
    ITokenManagerRegistry? managerRegistry = null,
    IAppContextHolder? appContextHolder = null,
    MudMultiTenantOptions? multiTenantOptions = null)
    {
        _recoveryExecutor = new TokenRecoveryExecutor(
        tokenManager, userTokenManager, currentUserContext, optionsMonitor, logger, managerRegistry, appContextHolder, multiTenantOptions);
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
    HttpRequestMessage request,
    CancellationToken cancellationToken)
    {
        return _recoveryExecutor.ExecuteAsync(
        request,
        (req, ct) => base.SendAsync(req, ct),
        cancellationToken);
    }
}
