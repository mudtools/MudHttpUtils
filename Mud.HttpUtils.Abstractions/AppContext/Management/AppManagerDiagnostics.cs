// -----------------------------------------------------------------------
//  作者：Mud Studio 版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 应用管理器诊断委托的进程级出口。
/// </summary>
/// <remarks>
/// Abstractions 层无日志依赖，诊断经这些可注入委托输出，默认静默（<c>null</c>）。
/// 本类是进程级静态槽：同一进程内多个容器接线时后接线者覆盖前者，释放时仅清空自己的槽位，故接线方须提供 owner 判定归属。
/// </remarks>
internal static class AppManagerDiagnostics
{
    /// <summary>当前接线所有者，未接线时为 <c>null</c>。</summary>
    internal static object? Owner { get; private set; }

    /// <summary>
    /// 订阅者异常诊断委托，默认 <c>null</c>（静默）。
    /// </summary>
    /// <remarks>参数依次为订阅者抛出的异常、触发变更的应用标识（已安全过滤）与变更类型。</remarks>
    internal static Action<Exception, string, AppConfigurationChangeType>? SubscriberFailed { get; set; }

    /// <summary>
    /// 外部标识映射歧义的诊断委托，默认 <c>null</c>（静默）。
    /// </summary>
    /// <remarks>参数依次为标识键、标识值、登记方 appKey 与已占用该值的 appKey；歧义键的反查一律返回失败。</remarks>
    internal static Action<string, string?, string, string>? ExternalIdConflict { get; set; }

    /// <summary>
    /// 延迟释放旧上下文失败的诊断委托，默认 <c>null</c>（静默）。
    /// </summary>
    /// <remarks>释放失败不上抛（配置变更已提交），但会经本委托上报。</remarks>
    internal static Action<Exception, string>? ContextDisposeFailed { get; set; }

    /// <summary>登记接线所有者，后接线者成为所有者。</summary>
    /// <param name="owner">接线所有者实例。</param>
    internal static void Wire(object owner) => Owner = owner;

    /// <summary>
    /// 注销接线：仅当 <paramref name="owner"/> 仍是当前所有者时清空全部槽位。
    /// </summary>
    /// <param name="owner">请求注销的所有者实例。</param>
    /// <returns>实际执行了清空返回 <c>true</c>；所有者不匹配（已被他人接管）返回 <c>false</c>。</returns>
    internal static bool Unwire(object owner)
    {
        if (!ReferenceEquals(Owner, owner))
            return false;

        Owner = null;
        SubscriberFailed = null;
        ExternalIdConflict = null;
        ContextDisposeFailed = null;
        return true;
    }
}
