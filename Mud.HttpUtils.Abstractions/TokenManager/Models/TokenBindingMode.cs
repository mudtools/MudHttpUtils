// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 令牌归属绑定模式：声明令牌凭据的归属粒度，由 <see cref="TokenManagerBase.BindingMode"/> 消费并驱动租户绑定守卫分档。
/// </summary>
/// <remarks>
/// 归属语义以本枚举为准；<see cref="TokenManagerBase.EnforceTenantBinding"/> 与 <see cref="ISharedTokenManager"/> 仅用于推导默认值。派生类只应覆写一处，避免分歧。
/// </remarks>
public enum TokenBindingMode
{
    /// <summary>
    /// 按应用（AppKey）绑定：实例 bind-once 到单一 AppKey，跨应用复用被拒绝，作用域键不参与绑定。
    /// </summary>
    PerApp = 0,

    /// <summary>
    /// 按归属对（AppKey 与 ScopeKey）绑定：同对重复绑定幂等，任一段不同即拒绝。适用于按归属键隔离凭据的场景。
    /// </summary>
    PerScope = 1,

    /// <summary>
    /// 全租户共享凭据（如服务商 / 套件令牌）：跳过租户绑定守卫，任意 AppKey / ScopeKey 可复用同一实例。
    /// </summary>
    Shared = 2,
}
