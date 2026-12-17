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

    /// <summary>
    /// 实例化懒加载项并并入注册表，一次且仅一次。
    /// </summary>
    /// <param name="appKey">应用标识。</param>
    /// <param name="context">实例化后的上下文；未声明该键时为 <c>default</c>。</param>
    /// <returns>该键存在懒加载声明时返回 <c>true</c>。</returns>
    /// <remarks>
    /// 工厂在并发下只被调用一次，抛异常时不吞异常也不写入注册表。
    /// 只有完成声明态到物化态跃迁的线程才重建反查索引并发布实例化事件。
    /// </remarks>
    private bool TryMaterializeLazy(string appKey, out TAppContext context)
    {
        if (_lazyApps.TryGetValue(appKey, out var lazy))
        {
            var materialized = lazy.Value;

            // 闸门：仅"抢到插入"的线程执行副作用（并发首访下其余线程只读）。
            if (_registry.Add(appKey, materialized))
            {
                _lazyApps.TryRemove(appKey, out _);
                RebuildExternalIndex();
                OnAppInstantiated(appKey, materialized);
            }

            context = materialized;
            return true;
        }

        context = default!;
        return false;
    }

    /// <summary>
    /// 注册懒加载应用，首次命中时才实例化。
    /// </summary>
    /// <param name="appKey">应用标识。</param>
    /// <param name="factory">上下文工厂，首次命中时调用一次。</param>
    /// <param name="isDefault">是否同时设为默认应用；为 <c>true</c> 时跳过必须已注册的校验。</param>
    /// <remarks>
    /// 首次 <see cref="GetApp"/>、<see cref="TryGetApp"/> 或 <see cref="GetDefaultApp"/> 命中时实例化，后续视图与 <see cref="RegisterApp"/> 一致。
    /// 重复以同一 appKey 调用会替换工厂，已实例化的值保留到移除后重新命中；<see cref="RemoveApp"/> 同时移除声明与实例；<see cref="GetAllApps"/> 不触发实例化。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="appKey"/> 为 null/空白或格式不合法。</exception>
    public virtual void RegisterLazy(string appKey, Func<TAppContext> factory, bool isDefault = false)
    {
        AppKeyValidator.Validate(appKey, nameof(appKey));
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        // 存在性口径：已物化 ∪ 已声明 都算已存在，本判定仅用于事件类型分类，不参与状态机决策。
        var existed = _lazyApps.ContainsKey(appKey) || _registry.TryGet(appKey, out _);

        _lazyApps[appKey] = new Lazy<TAppContext>(factory, LazyThreadSafetyMode.ExecutionAndPublication);

        if (isDefault)
            TrySetDefaultAppKeyCore(appKey, requireRegistered: false);

        OnConfigurationChanged(new AppConfigurationChangedEventArgs(
            appKey, existed ? AppConfigurationChangeType.Updated : AppConfigurationChangeType.Added));
    }

    /// <summary>
    /// 注册懒加载应用，工厂在实例化时接收服务提供者。
    /// </summary>
    /// <param name="appKey">应用标识。</param>
    /// <param name="factory">上下文工厂，首次命中时调用一次，收到构造本管理器时注入的服务提供者。</param>
    /// <param name="isDefault">是否同时设为默认应用，语义同无参工厂重载。</param>
    /// <remarks>
    /// 便于按应用解析命名客户端或创建独立作用域；服务提供者缺失时在注册期抛 <see cref="InvalidOperationException"/>，不向工厂传 <c>null</c>。
    /// 其余语义与无参工厂重载一致。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="appKey"/> 为 null、空白或格式不合法。</exception>
    /// <exception cref="InvalidOperationException">本管理器未注入服务提供者。</exception>
    public virtual void RegisterLazy(string appKey, Func<IServiceProvider, TAppContext> factory, bool isDefault = false)
    {
        AppKeyValidator.Validate(appKey, nameof(appKey));
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        // 服务提供者缺失在注册期即报，早失败优于实例化期在工厂深处报错。
        if (_services is null)
            throw new InvalidOperationException(
                "RegisterLazy(Func<IServiceProvider, TAppContext>) 需要服务提供者：请使用 " +
                "new DefaultAppManager<TAppContext>(serviceProvider, externalLookupProvider) 构造管理器，" +
                "或改用无参工厂重载 RegisterLazy(appKey, () => ...)。");

        var services = _services;
        RegisterLazy(appKey, () => factory(services), isDefault);
    }
}
