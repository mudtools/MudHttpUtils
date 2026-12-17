// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

// 令牌刷新策略相关成员（自 TokenRecoveryExecutor 按职责拆分）。

namespace Mud.HttpUtils;

public partial class TokenRecoveryExecutor
{
    /// <summary>
    /// 按去重键刷新租户令牌，同一窗口内的多个 401 只触发一次刷新。
    /// </summary>
    /// <remarks>
    /// 去重键含管理器键、AppKey 与应用维度作用域，避免不同作用域或不同租户的并发 401 被合并；
    /// 结果在 <see cref="TokenRecoveryOptions.RefreshDedupWindowSeconds"/> 窗口内复用，<paramref name="forceRefresh"/> 跳过已完成结果。
    /// 等待可取消且有硬预算，工厂入参只受硬预算约束。
    /// </remarks>
    private Task<string?> RefreshTokenWithDedupAsync(
    string managerKey, ITokenManager credentialManager, string[]? scopes, CancellationToken cancellationToken, bool forceRefresh = false)
    {
        var scopeKey = scopes is { Length: > 0 } ? ScopeKeyBuilder.Build(scopes) : ScopeKeyBuilder.DefaultKey;
        var dedupKey = BuildTenantScopedDedupKey(managerKey, scopeKey);

        // 去重与有界收敛统一委托 RefreshDedupTable：刷新工厂本身即共享任务，失败时不存在无人 await 的任务。
        // forceRefresh 跳过窗口内已完成结果，避免复用已被拒绝的令牌。
        return GetOrRefreshWithBudgetAsync(
        _credentialRefreshTasks,
        dedupKey,
        ct => RefreshCredentialWithIsolationAsync(credentialManager, scopes, ct),
        cancellationToken,
        forceRefresh);
    }

    /// <summary>
    /// 提交一次去重刷新：计算硬预算、注入调用方取消令牌，并把超时转为可观测日志后上抛。
    /// </summary>
    private async Task<string?> GetOrRefreshWithBudgetAsync(
    RefreshDedupTable table,
    string dedupKey,
    Func<CancellationToken, Task<string?>> factory,
    CancellationToken cancellationToken,
    bool forceRefresh)
    {
        try
        {
            return await table.GetOrRefreshAsync(
            dedupKey,
            factory,
            Options.RefreshDedupWindowSeconds,
            ResolveRefreshWaitHardTimeout(),
            cancellationToken,
            forceRefresh).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            // 去重键不含明文（仅打印预算与短哈希），避免 userId / managerKey 入日志。
            MudHttpClientLog.TokenRefreshWaitTimeout(
            _logger, HashForLog(dedupKey), ResolveRefreshWaitHardTimeout().TotalSeconds);
            throw new TimeoutException(ex.Message, ex);
        }
    }

    /// <summary>
    /// 解析等待硬预算：显式配置大于 0 时采用，否则取 <see cref="TokenRecoveryOptions.RefreshTimeoutSeconds"/> 加 5 秒余量，
    /// 使协作式超时先于硬预算生效。
    /// </summary>
    private TimeSpan ResolveRefreshWaitHardTimeout()
    {
        var configured = Options.RefreshWaitHardTimeoutSeconds;
        var seconds = configured > 0 ? configured : Options.RefreshTimeoutSeconds + 5;
        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>日志用短哈希（FNV-1a 32 位），避免去重键内的 userId / managerKey 明文入日志。</summary>
    private static string HashForLog(string key)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var c in key)
                hash = (hash ^ c) * 16777619;
            return hash.ToString("X8");
        }
    }

    /// <summary>
    /// 按请求上下文中的管理器键解析本次恢复要使用的租户令牌管理器。
    /// </summary>
    /// <remarks>
    /// 注册表缺失、键为空或解析失败时回退构造注入的实例；解析与守卫在恢复循环外完成一次，全链路复用。</remarks>
    private ITokenManager? ResolveManager(TokenRecoveryContext? ctx)
    {
        var key = ctx?.TokenManagerKey;
        if (string.IsNullOrEmpty(key) || _managerRegistry == null)
        {
            // 既有行为（单管理器绑定）；注入实例同样受守卫约束
            return TryEnforceTenantBinding(_tokenManager) ? _tokenManager : null;
        }

        var resolved = _managerRegistry.Resolve(key!);
        if (resolved == null)
        {
            MudHttpClientLog.TokenManagerUnresolved(_logger, key!); // Warning：回退注入实例
            return TryEnforceTenantBinding(_tokenManager) ? _tokenManager : null;
        }

        // 命中后先做租户绑定守卫再进入恢复链路：注册表是宿主级扁平命名空间，
        // 同名管理器可能属于其他租户，守卫在此 fail-closed。
        return TryEnforceTenantBinding(resolved) ? resolved : null;
    }

    /// <summary>
    /// 恢复链路的租户绑定守卫。
    /// </summary>
    /// <param name="manager">本次恢复将要使用的令牌管理器。</param>
    /// <returns><c>true</c> = 允许使用该管理器；<c>false</c> = 被守卫拒绝（已记结构化告警，调用方应返回真实 401）。</returns>
    /// <remarks>
    /// 绑定一次即固定：管理器实例绑定到某个 appKey 后，以其它 appKey 使用即被拒绝。
    /// 恢复路径同样执行该守卫，否则扁平注册表下应用 A 的 401 可能失效或刷新应用 B 的令牌（凭据错配）。
    /// 跳过条件：管理器非 <see cref="TokenManagerBase"/> 派生、未注入 <see cref="IAppContextHolder"/>、
    /// 无当前上下文且策略为 <see cref="MissingAppContextPolicy.FallbackToDefaultApp"/>、管理器覆写为不强制绑定。
    /// 拒绝时不抛异常，只记结构化告警，调用方按恢复失败返回真实 401。
    /// </remarks>
    private bool TryEnforceTenantBinding(ITokenManager manager)
    {
        if (manager is not TokenManagerBase baseManager)
            return true;

        var appKey = _appContextHolder?.Current?.AppKey;
        if (string.IsNullOrEmpty(appKey))
        {
            // 无当前应用上下文：未注入持有器时跳过守卫；已注入时按策略决定拒绝还是回退默认应用。
            if (_appContextHolder == null)
                return true;

            // 已注入但上下文缺失：读策略。
            // 无上下文时按策略处理：Reject（默认）拒绝恢复，FallbackToDefaultApp 跳过守卫。
            var policy = _multiTenantOptions?.MissingContextPolicy ?? MissingAppContextPolicy.Reject;
            if (policy == MissingAppContextPolicy.Reject)
            {
                MudHttpClientLog.MissingAppContextRejected(_logger, manager.GetType().Name);
                return false;
            }
            return true;
        }

        try
        {
            // BindTenantGuard 内部已处理 EnforceTenantBinding=false 的逃生门与同键幂等。
            baseManager.BindTenantGuard(appKey!);
            return true;
        }
        catch (InvalidOperationException)
        {
            MudHttpClientLog.TenantBindingRejected(
            _logger,
            manager.GetType().Name,
            baseManager.BoundTenant ?? "(未绑定)",
            appKey!);
            return false;
        }
    }

    /// <summary>
    /// 解析用户级恢复要使用的用户令牌管理器。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="ResolveManager"/> 同语义，但要求解析结果实现 <see cref="IUserTokenManager"/>；
    /// 解析失败或解析到租户实例时回退构造注入实例并记 Warning，绝不用租户管理器执行用户级恢复。
    /// </remarks>
    private IUserTokenManager? ResolveUserManager(TokenRecoveryContext? ctx)
    {
        var injected = _userTokenManager!; // 调用点已保证非空（isUserTokenRecovery 分支）
        var key = ctx?.TokenManagerKey;
        if (string.IsNullOrEmpty(key) || _managerRegistry == null)
        {
            // 既有行为（单管理器绑定）；注入实例同样受守卫约束
            return TryEnforceTenantBinding(injected) ? injected : null;
        }

        if (_managerRegistry.Resolve(key!) is IUserTokenManager userManager)
        {
            // 解析命中同样受守卫约束
            return TryEnforceTenantBinding(userManager) ? userManager : null;
        }

        MudHttpClientLog.TokenManagerUnresolved(_logger, key!); // Warning：回退注入实例
        return TryEnforceTenantBinding(injected) ? injected : null;
    }

    /// <summary>
    /// 以取消隔离方式执行租户令牌刷新：仅受刷新超时约束，不受调用方取消影响；按上下文中的作用域失效与刷新。
    /// </summary>
    /// <param name="tokenManager">经注册表解析的管理器（解析失败时为构造注入实例）。</param>
    /// <param name="scopes">恢复上下文中的作用域集合，为空时走默认作用域。</param>
    /// <param name="cancellationToken">
    /// 去重表注入的共享刷新取消令牌，仅受硬预算约束，不等价于任一调用方的取消；
    /// 与 <see cref="TokenRecoveryOptions.RefreshTimeoutSeconds"/> 合并后使超时能中断底层刷新。
    /// </param>
    private async Task<string?> RefreshCredentialWithIsolationAsync(
    ITokenManager tokenManager, string[]? scopes, CancellationToken cancellationToken = default)
    {
        // 覆盖「失效 + 刷新」全程：刷新期间发出的请求由执行器入口短路，防止令牌端点 401 重新进入恢复并等待自身。
        using var refreshScope = TokenRefreshAmbient.Enter();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Options.RefreshTimeoutSeconds));
        var refreshCt = timeoutCts.Token;

        try
        {
            // 优先只清访问令牌，保留 refresh_token 以支持自愈；整条失效会让恢复降级为重新授权。
            // 非基类实现退化为整条失效并记 Warning。
            if (tokenManager is TokenManagerBase baseManager)
            {
                baseManager.InvalidateCachedAccessToken(scopes);
            }
            else
            {
                MudHttpClientLog.AccessTokenInvalidationFallback(_logger, tokenManager.GetType().Name);
                await tokenManager.InvalidateTokenAsync(scopes, refreshCt).ConfigureAwait(false);
            }
        }
        catch (Exception invalidateEx)
        {
            MudHttpClientLog.TokenInvalidationFailed(_logger, invalidateEx);
        }

        return scopes is { Length: > 0 }
        ? await tokenManager.GetOrRefreshTokenAsync(scopes, refreshCt).ConfigureAwait(false)
        : await tokenManager.GetOrRefreshTokenAsync(refreshCt).ConfigureAwait(false);
    }

    /// <summary>
    /// 按去重键刷新用户令牌，键含管理器键、AppKey、userId 与作用域。
    /// </summary>
    /// <remarks>
    /// 结果在 <see cref="TokenRecoveryOptions.RefreshDedupWindowSeconds"/> 窗口内复用；
    /// 含 userId 的高基数键受去重表条目上限约束。</remarks>
    private Task<string?> RefreshUserTokenWithDedupAsync(
    string managerKey, string userId, IUserTokenManager userTokenManager, string[]? scopes, CancellationToken cancellationToken, bool forceRefresh = false)
    {
        var scopeKey = scopes is { Length: > 0 } ? ScopeKeyBuilder.Build(scopes) : ScopeKeyBuilder.DefaultKey;
        var dedupKey = BuildTenantScopedDedupKey(managerKey, userId, scopeKey);

        // 与租户级路径共用去重入口（含 userId 的高基数键受条目上限约束），forceRefresh 语义一致。
        return GetOrRefreshWithBudgetAsync(
        _userRefreshTasks,
        dedupKey,
        ct => RefreshUserTokenWithIsolationAsync(userId, userTokenManager, scopes, ct),
        cancellationToken,
        forceRefresh);
    }

    /// <summary>
    /// 构建含 AppKey 维度的去重键。
    /// </summary>
    /// <remarks>
    /// 去重键必须区分租户：不同应用可能使用同一管理器键，合并刷新会让一个租户拿到另一个租户的令牌。
    /// 分段采用长度前缀编码，避免分段内嵌分隔符造成碰撞；AppKey 为空时使用固定占位符。
    /// </remarks>
    private string BuildTenantScopedDedupKey(string managerKey, string scopeKey)
    {
        var appKey = _appContextHolder?.Current?.AppKey;
        return CompositeKey.Combine(string.IsNullOrEmpty(appKey) ? "_no_tenant" : appKey, managerKey, scopeKey);
    }

    /// <summary>
    /// 构建含 AppKey 维度与 userId 的用户令牌去重键。
    /// </summary>
    /// <remarks>长度前缀编码，避免分段内嵌分隔符造成跨管理器或跨用户的错配。</remarks>
    private string BuildTenantScopedDedupKey(string managerKey, string userId, string scopeKey)
    {
        var appKey = _appContextHolder?.Current?.AppKey;
        return CompositeKey.Combine(
        string.IsNullOrEmpty(appKey) ? "_no_tenant" : appKey, managerKey, userId, scopeKey);
    }

    /// <summary>
    /// 以取消隔离方式执行用户令牌刷新：仅受刷新超时约束，按 scopes 精准失效。
    /// </summary>
    /// <param name="userId">用户标识。</param>
    /// <param name="userTokenManager">经注册表解析的用户管理器（解析失败时为构造注入实例）。</param>
    /// <param name="scopes">恢复上下文中的作用域集合。</param>
    /// <param name="cancellationToken">去重表注入的共享刷新取消令牌（语义同租户级路径）。</param>
    private async Task<string?> RefreshUserTokenWithIsolationAsync(
    string userId, IUserTokenManager userTokenManager, string[]? scopes, CancellationToken cancellationToken = default)
    {
        // 覆盖「失效 + 刷新」全程，与租户级路径对称。
        using var refreshScope = TokenRefreshAmbient.Enter();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Options.RefreshTimeoutSeconds));
        var refreshCt = timeoutCts.Token;

        try
        {
            // 精准失效：基类实现走 scoped 入口，仅清访问令牌字段以保留 RefreshToken 支持自愈；
            // 非基类降级为整用户清除并记 Warning。
            if (userTokenManager is UserTokenManagerBase baseManager)
            {
                baseManager.InvalidateCachedUserAccessToken(userId, scopes);
            }
            else
            {
                MudHttpClientLog.UserTokenScopeInvalidationFallback(_logger, userId);
                await userTokenManager.RemoveTokenAsync(userId, refreshCt).ConfigureAwait(false);
            }
        }
        catch (Exception removeEx)
        {
            MudHttpClientLog.UserTokenRemovalFailed(_logger, userId, removeEx);
        }

        return scopes is { Length: > 0 }
        ? await userTokenManager.GetOrRefreshTokenAsync(userId, scopes, refreshCt).ConfigureAwait(false)
        : await userTokenManager.GetOrRefreshTokenAsync(userId, refreshCt).ConfigureAwait(false);
    }
}
