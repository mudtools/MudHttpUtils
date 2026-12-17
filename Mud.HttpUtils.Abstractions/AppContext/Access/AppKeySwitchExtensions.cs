// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 以不可信 appKey 切换应用上下文并保持的扩展方法。
/// </summary>
/// <remarks>
/// 切换前依次做 appKey 格式校验、授权器存在性检查与授权判定，任一失败即抛异常。
/// 切换后上下文一直保持到下次显式切换；需要自动归还时改用 <see cref="IAppScopeSwitcher.UseAppScope"/>。
/// 三个重载对上下文类型泛型化，直接返回 SDK 自有的上下文类型。
/// </remarks>
public static class AppKeySwitchExtensions
{
    /// <summary>appKey 格式非法时的异常消息。</summary>
    private const string InvalidAppKeyMessage =
        "appKey 格式非法：只能由字母、数字、'.'、'_'、'-' 组成，首字符必须是字母或数字，长度不超过 128。";

    /// <summary>授权器缺失时的异常消息（默认拒绝）。</summary>
    private const string MissingAuthorizerMessage =
        "多应用切换需要授权器：请注册 IAppAccessAuthorizer 实现（例如 services.AddSingleton<IAppAccessAuthorizer, YourAuthorizer>()）；若为单应用或完全受信场景，请显式注册 Mud.HttpUtils.AllowAllAppAccessAuthorizer 以表明放行意图。";

    /// <summary>授权判定失败时的异常消息。</summary>
    private const string UnauthorizedMessage =
        "当前调用主体无权切换到目标应用（IAppAccessAuthorizer.CanSwitchTo 返回 false）。";

    /// <summary>
    /// 校验 appKey 并授权后切换到目标应用上下文，保持不归还。
    /// </summary>
    /// <param name="holder">应用上下文持有器，通常为容器中的单例。</param>
    /// <param name="appKey">应用标识，按外部输入处理并做格式校验。</param>
    /// <param name="appManager">用于解析目标上下文的应用管理器。</param>
    /// <param name="authorizer">切换授权器；<c>null</c> 表示未注册，按默认拒绝处理。</param>
    /// <typeparam name="TAppContext">上下文类型，须实现 <see cref="IMudAppContext"/>，由 <paramref name="appManager"/> 推断。</typeparam>
    /// <returns>切换后的应用上下文实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="holder"/> 或 <paramref name="appManager"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="appKey"/> 格式非法。</exception>
    /// <exception cref="InvalidOperationException"><paramref name="authorizer"/> 为 null。</exception>
    /// <exception cref="UnauthorizedAccessException">授权器拒绝该 appKey。</exception>
    /// <remarks>切换保持到下次显式切换；需要自动归还时改用 <see cref="IAppScopeSwitcher.UseAppScope"/>。</remarks>
    public static TAppContext SwitchToApp<TAppContext>(
        this IAppContextHolder holder,
        string appKey,
        IAppManager<TAppContext> appManager,
        IAppAccessAuthorizer? authorizer)
        where TAppContext : IMudAppContext
    {
        if (holder == null)
            throw new ArgumentNullException(nameof(holder));
        if (appManager == null)
            throw new ArgumentNullException(nameof(appManager));

        // 守卫顺序与生成代码一致：格式校验 → 授权器默认拒绝 → 业务判定。
        if (!AppKey.IsValid(appKey))
            throw new ArgumentException(InvalidAppKeyMessage, nameof(appKey));

        if (authorizer == null)
            throw new InvalidOperationException(MissingAuthorizerMessage);

        if (!authorizer.CanSwitchTo(appKey))
            throw new UnauthorizedAccessException(UnauthorizedMessage);

        var context = appManager.GetApp(appKey);
        holder.SwitchTo(context);
        return context;
    }

    /// <summary>
    /// 校验 appKey 并切换到目标应用上下文，授权器由容器提供。
    /// </summary>
    /// <param name="holder">应用上下文持有器。</param>
    /// <param name="appKey">应用标识，按外部输入处理并做格式校验。</param>
    /// <param name="appManager">用于解析目标上下文的应用管理器。</param>
    /// <param name="serviceProvider">用于解析授权器的服务容器；未注册时按默认拒绝处理。</param>
    /// <typeparam name="TAppContext">上下文类型，须实现 <see cref="IMudAppContext"/>，由 <paramref name="appManager"/> 推断。</typeparam>
    /// <returns>切换后的应用上下文实例。</returns>
    /// <remarks>切换保持到下次显式切换；需要自动归还时改用 <see cref="IAppScopeSwitcher.UseAppScope"/>。</remarks>
    public static TAppContext SwitchToApp<TAppContext>(
        this IAppContextHolder holder,
        string appKey,
        IAppManager<TAppContext> appManager,
        IServiceProvider serviceProvider)
        where TAppContext : IMudAppContext
    {
        if (serviceProvider == null)
            throw new ArgumentNullException(nameof(serviceProvider));

        return holder.SwitchToApp(
            appKey,
            appManager,
            serviceProvider.GetService(typeof(IAppAccessAuthorizer)) as IAppAccessAuthorizer);
    }

    /// <summary>
    /// 切换到默认应用上下文，保持不归还。
    /// </summary>
    /// <param name="holder">应用上下文持有器。</param>
    /// <param name="appManager">提供默认应用的应用管理器。</param>
    /// <typeparam name="TAppContext">上下文类型，须实现 <see cref="IMudAppContext"/>，由 <paramref name="appManager"/> 推断。</typeparam>
    /// <returns>切换后的默认应用上下文实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="holder"/> 或 <paramref name="appManager"/> 为 null。</exception>
    /// <remarks>默认应用路径无 appKey 输入，不做格式校验与授权判定；需要自动归还时改用 <see cref="IAppScopeSwitcher.UseDefaultAppScope"/>。</remarks>
    public static TAppContext SwitchToDefaultApp<TAppContext>(
        this IAppContextHolder holder,
        IAppManager<TAppContext> appManager)
        where TAppContext : IMudAppContext
    {
        if (holder == null)
            throw new ArgumentNullException(nameof(holder));
        if (appManager == null)
            throw new ArgumentNullException(nameof(appManager));

        var context = appManager.GetDefaultApp();
        holder.SwitchTo(context);
        return context;
    }
}
