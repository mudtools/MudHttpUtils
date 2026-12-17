// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

// -------------------------------------------------------------------------------------------------
//  租户/归属绑定：bind-once 守卫与归属模式（Shared / PerApp / PerScope）
//  TokenManagerBase partial: shares all private state with the main file.
// -------------------------------------------------------------------------------------------------
public abstract partial class TokenManagerBase
{
    /// <summary>
    /// 租户绑定键（bind-once）。null = 尚未绑定。
    /// 绑定键 = <c>IMudAppContext.AppKey</c>（多租户在本框架的投影即多 App）。
    /// <c>PerScope</c> 档的绑定键为「AppKey + ScopeKey」归属对，故绑定记录携带两段；
    /// <c>PerApp</c> 档只比对 AppKey 段（行为与既有实现逐位一致）。
    /// </summary>
    private TenantBindingRecord? _tenantBinding;

    /// <summary>
    /// 租户绑定记录（不可变，单字段 CAS 保证 bind-once 的原子性）。
    /// </summary>
    private sealed class TenantBindingRecord
    {
        public TenantBindingRecord(string appKey, string? scopeKey)
        {
            AppKey = appKey;
            ScopeKey = scopeKey;
        }

        public string AppKey { get; }
        public string? ScopeKey { get; }
    }



    /// <summary>
    /// 是否启用租户绑定守卫，默认 true；实现 <see cref="ISharedTokenManager"/> 时默认 false。显式覆写优先于接口标记。
    /// </summary>
    /// <remarks>
    /// 本属性仅用于推导 <see cref="BindingMode"/> 的默认值；归属语义以 <see cref="BindingMode"/> 为准，不应同时覆写两者。
    /// </remarks>
    protected virtual bool EnforceTenantBinding => this is not ISharedTokenManager;

    /// <summary>
    /// 令牌归属绑定模式，决定租户绑定守卫的分档。
    /// </summary>
    /// <remarks>
    /// 默认由 <see cref="EnforceTenantBinding"/> 推导：false 为 <see cref="TokenBindingMode.Shared"/>，否则为 <see cref="TokenBindingMode.PerApp"/>。覆写本属性即接管归属语义，守卫只读取本属性。
    /// </remarks>
    protected virtual TokenBindingMode BindingMode =>
        EnforceTenantBinding ? TokenBindingMode.PerApp : TokenBindingMode.Shared;

    /// <summary>
    /// 本管理器声明的令牌类型标识，默认 null 表示未声明。
    /// </summary>
    /// <remarks>
    /// 该标识仅用于校验 <see cref="TokenScopeKey"/> 定位符，不参与缓存键；未声明时跳过校验。
    /// </remarks>
    protected virtual string? TokenType => null;

    /// <summary>
    /// 当前实例是否按归属键隔离令牌。
    /// </summary>
    /// <remarks>
    /// 每次读取重新求值 <see cref="BindingMode"/>，与守卫实际行为同口径。
    /// </remarks>
    public bool IsTenantBindingEnforced => BindingMode != TokenBindingMode.Shared;

    /// <summary>
    /// bind-once 租户绑定守卫：首个租户键绑定后拒绝其他租户键，同键重复绑定幂等通过。
    /// </summary>
    /// <param name="tenantKey">租户键（AppKey）。</param>
    /// <exception cref="InvalidOperationException">已绑定其他租户且守卫启用时抛出。</exception>
    internal void BindTenantGuard(string tenantKey) => BindTenantGuard(tenantKey, scopeKey: null);

    /// <summary>
    /// bind-once 租户绑定守卫（带归属键），按 <see cref="BindingMode"/> 分档：Shared 跳过，PerScope 绑定归属对，PerApp 只绑定 AppKey。
    /// </summary>
    /// <param name="tenantKey">租户键（AppKey）。</param>
    /// <param name="scopeKey">归属键（如 authCorpId），仅 PerScope 档参与绑定。</param>
    /// <exception cref="InvalidOperationException">已绑定其他归属且守卫启用时抛出。</exception>
    internal void BindTenantGuard(string tenantKey, string? scopeKey)
    {
        switch (BindingMode)
        {
            case TokenBindingMode.Shared:
                // 共享凭据（服务商 / 套件令牌）：无归属属性，跳过绑定。
                return;
            case TokenBindingMode.PerScope:
                BindTenantGuardCore(tenantKey, scopeKey ?? string.Empty, bindScope: true);
                return;
            default: // TokenBindingMode.PerApp：维持现行行为（scopeKey 不参与绑定）
                BindTenantGuardCore(tenantKey, scopeKey: null, bindScope: false);
                return;
        }
    }

    /// <summary>
    /// bind-once 绑定核心：单字段 CAS（<see cref="TenantBindingRecord"/> 不可变记录）保证原子性。
    /// </summary>
    private void BindTenantGuardCore(string tenantKey, string? scopeKey, bool bindScope)
    {
        if (string.IsNullOrEmpty(tenantKey))
            return;

        var incoming = new TenantBindingRecord(tenantKey, bindScope ? scopeKey : null);
        var existing = Interlocked.CompareExchange(ref _tenantBinding, incoming, null);
        if (existing == null)
            return;

        var tenantConflict = !string.Equals(existing.AppKey, tenantKey, StringComparison.Ordinal);
        var scopeConflict = bindScope
            && !string.Equals(existing.ScopeKey ?? string.Empty, scopeKey ?? string.Empty, StringComparison.Ordinal);
        if (!tenantConflict && !scopeConflict)
            return;

        // 租户键经 AppKeyValidator.ToSafeText 文本化（截断 128 + 控制字符过滤）——
        // 与 DefaultAppManager 同口径。tenantKey 来自用户实现的 IMudAppContext.AppKey（框架不强制
        // 再校验），原文插值进异常消息会构成日志注入面（与生成侧「静态消息」纪律对齐）。
        if (!bindScope)
        {
            throw new InvalidOperationException(
                $"令牌管理器（{MetricsKey}）已绑定租户 '{AppKeyValidator.ToSafeText(existing.AppKey)}'，" +
                $"不能用于租户 '{AppKeyValidator.ToSafeText(tenantKey)}' 的请求。" +
                "跨租户复用同一管理器实例会导致令牌/凭据错配；若确属共享凭据设计，请覆写 EnforceTenantBinding 返回 false。");
        }

        throw new InvalidOperationException(
            $"令牌管理器（{MetricsKey}）已绑定归属 '{AppKeyValidator.ToSafeText(existing.AppKey)}'/'{AppKeyValidator.ToSafeText(existing.ScopeKey)}'，" +
            $"不能用于归属 '{AppKeyValidator.ToSafeText(tenantKey)}'/'{AppKeyValidator.ToSafeText(scopeKey)}' 的请求。" +
            "PerScope 档以 AppKey + ScopeKey 归属对 bind-once 绑定，跨归属复用同一管理器实例会导致令牌/凭据错配；" +
            "若确属共享凭据设计，请覆写 BindingMode 返回 Shared。");
    }

    /// <summary>
    /// 当前已绑定的租户键，null 表示尚未绑定；PerScope 档只回传 AppKey 段。
    /// </summary>
    internal string? BoundTenant => Volatile.Read(ref _tenantBinding)?.AppKey;

    /// <summary>
    /// 是否启动租户层维护定时器（过期清理 300 秒、锁清理 600 秒），默认 true。
    /// </summary>
    /// <remarks>
    /// 设为 false 仅跳过定时器分配，缓存与锁表仍会创建。
    /// </remarks>
    protected virtual bool SupportsTenantMaintenance => true;
}
