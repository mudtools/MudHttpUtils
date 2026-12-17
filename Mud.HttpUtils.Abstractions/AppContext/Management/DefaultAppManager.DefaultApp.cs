// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

public partial class DefaultAppManager<TAppContext>
    where TAppContext : IMudAppContext
{

    /// <inheritdoc />
    /// <remarks>派生类可覆盖：未设置默认应用或默认应用已被移除时抛 <see cref="InvalidOperationException"/>，存在其它应用时改为回退。</remarks>
    public virtual TAppContext GetDefaultApp()
    {
        var defaultKey = Volatile.Read(ref _defaultAppKey);
        if (string.IsNullOrEmpty(defaultKey))
            throw new InvalidOperationException("未设置默认应用。请在注册应用时设置 isDefault = true。");

        if (_registry.TryGet(defaultKey!, out var context))
            return context!;

        // 默认键指向懒加载项时，首次读取才实例化（与按 appKey 解析同口径）。
        if (TryMaterializeLazy(defaultKey!, out var lazyDefault))
            return lazyDefault;

        // 默认键失效时在锁内收敛：从仍存在的应用里选一个作为新默认值，确实无任何应用时才抛出。
        // 回退候选纳入仅声明的懒加载项，此处不物化，避免在锁内执行用户工厂。
        string? pickedKey = null;
        lock (_defaultKeyLock)
        {
            pickedKey = PickFallbackKey();
            if (pickedKey is not null)
                Volatile.Write(ref _defaultAppKey, pickedKey);
        }

        if (pickedKey is not null)
        {
            // 回退改变了默认应用指向，事件在锁外发布，避免订阅者在持锁状态下回调管理器。
            RaiseDefaultAppChanged(pickedKey);

            if (_registry.TryGet(pickedKey, out var fallbackContext))
                return fallbackContext!;

            // 选中的是"仅声明"的懒加载键：正常物化路径（再走一次即可，不会重入本回退段）。
            if (TryMaterializeLazy(pickedKey, out var materialized))
                return materialized;
        }

        throw new InvalidOperationException("默认应用已被移除或未注册，请重新调用 SetDefaultApp 指定默认应用。");
    }

    /// <summary>
    /// 选出回退默认应用候选键：优先已物化应用，其次按序数序取仅声明的懒加载键。
    /// </summary>
    /// <returns>候选键；无任何可用应用时返回 <c>null</c>。</returns>
    /// <remarks>本方法是默认应用回退的唯一候选来源，选中懒加载声明时不在此处物化。</remarks>
    private string? PickFallbackKey()
    {
        foreach (var candidate in _registry.EnumerateKeys())
        {
            if (_registry.TryGet(candidate, out _))
                return candidate;
        }

        // 声明态：序数排序保证确定性与可测试性（不物化 ⇒ 不在锁内跑用户代码）。
        string? best = null;
        foreach (var declared in _lazyApps.Keys)
        {
            if (best is null || string.CompareOrdinal(declared, best) < 0)
                best = declared;
        }

        return best;
    }

    /// <inheritdoc />
    /// <remarks>派生类可覆盖默认键的读取。</remarks>
    public virtual string? DefaultAppKey => Volatile.Read(ref _defaultAppKey);

    /// <inheritdoc />
    /// <remarks>默认实现要求应用已注册，并在默认键实际变化时发布配置变更事件。</remarks>
    public virtual bool TrySetDefaultApp(string appKey)
    {
        var before = Volatile.Read(ref _defaultAppKey);
        if (!TrySetDefaultAppKeyCore(appKey, requireRegistered: true))
            return false;

        var after = Volatile.Read(ref _defaultAppKey);
        if (!string.Equals(before, after, StringComparison.Ordinal))
            RaiseDefaultAppChanged(after!);

        return true;
    }

    /// <summary>
    /// 原子写入默认应用键，可跳过必须已注册的校验。
    /// </summary>
    /// <param name="appKey">应用标识。</param>
    /// <param name="requireRegistered">
    /// 为 <c>true</c> 时应用未注册（含未声明懒加载）即返回 <c>false</c>；
    /// 为 <c>false</c> 时跳过该校验，供先声明默认键、稍后实例化的场景使用。
    /// </param>
    /// <returns>写入成功返回 <c>true</c>；appKey 非法或校验未通过返回 <c>false</c>。</returns>
    /// <remarks>读-改-写序列须由调用方在默认键锁内完成。</remarks>
    protected virtual bool TrySetDefaultAppKeyCore(string appKey, bool requireRegistered = true)
    {
        if (string.IsNullOrWhiteSpace(appKey))
            return false;

        try
        {
            AppKeyValidator.Validate(appKey, nameof(appKey));
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (requireRegistered && !_registry.TryGet(appKey, out _) && !_lazyApps.ContainsKey(appKey))
            return false;

        Volatile.Write(ref _defaultAppKey, appKey);
        return true;
    }

    /// <summary>
    /// 默认应用键实际变化时发布配置变更事件。
    /// </summary>
    /// <param name="appKey">新的默认应用键。</param>
    /// <remarks>只在公开入口发布一次，且在注册与更新的索引重建完成后发布。</remarks>
    private void RaiseDefaultAppChanged(string appKey)
        => OnConfigurationChanged(new AppConfigurationChangedEventArgs(
            appKey, AppConfigurationChangeType.Updated, isDefaultAppChanged: true));

    /// <inheritdoc />
    public virtual void SetDefaultApp(string appKey)
    {
        if (!TrySetDefaultApp(appKey))
            throw new InvalidOperationException(
                $"无法设置默认应用：应用标识 '{AppKeyValidator.ToSafeText(appKey)}' 未注册。");
    }
}
