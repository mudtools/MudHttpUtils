// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 按 appKey 白名单授权应用切换。
/// </summary>
/// <remarks>
/// 仅静态判定 appKey 是否在名单内，不感知调用主体：适用于 appKey 来自服务端可信配置的场景。
/// appKey 可能来自请求参数时，须另行实现与租户 / 用户绑定的授权器，否则无法阻止跨租户切换。
/// 本库不提供无条件放行实现，单应用或完全受信场景请在宿主内显式定义放行授权器。
/// </remarks>
public sealed class AppKeyAllowListAuthorizer : IAppAccessAuthorizer
{
    private readonly HashSet<string>? _allowedAppKeys;
    private readonly Func<string, bool>? _predicate;

    /// <summary>
    /// 以 appKey 集合初始化白名单。
    /// </summary>
    /// <param name="allowedAppKeys">允许切换到的 appKey；<c>null</c> 等价于空名单（一律拒绝），空项与重复项被忽略。</param>
    /// <remarks>appKey 按序号比较（大小写敏感）。</remarks>
    public AppKeyAllowListAuthorizer(IEnumerable<string>? allowedAppKeys)
    {
        if (allowedAppKeys is null)
        {
            _allowedAppKeys = new HashSet<string>(StringComparer.Ordinal);
            return;
        }

        _allowedAppKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var appKey in allowedAppKeys)
        {
            if (!string.IsNullOrEmpty(appKey))
                _allowedAppKeys.Add(appKey);
        }
    }

    private AppKeyAllowListAuthorizer(Func<string, bool> predicate)
    {
        _predicate = predicate ?? throw new ArgumentNullException(nameof(predicate));
    }

    /// <summary>
    /// 以判定委托创建授权器。
    /// </summary>
    /// <param name="predicate">给定 appKey 返回是否允许切换，不得为 <c>null</c>。</param>
    /// <returns>授权器实例。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> 为 null。</exception>
    /// <remarks>委托在每次判定时调用，可用于按配置或租户服务动态查询名单。</remarks>
    public static AppKeyAllowListAuthorizer FromPredicate(Func<string, bool> predicate)
        => new(predicate);

    /// <inheritdoc />
    /// <remarks>appKey 为 <c>null</c> 或空白时一律拒绝。</remarks>
    public bool CanSwitchTo(string appKey)
    {
        if (string.IsNullOrWhiteSpace(appKey))
            return false;

        return _predicate is not null
            ? _predicate(appKey)
            : _allowedAppKeys!.Contains(appKey);
    }
}
