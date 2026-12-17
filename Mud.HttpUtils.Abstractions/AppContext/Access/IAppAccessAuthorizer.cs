// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 判定调用主体能否切换到指定应用。
/// </summary>
/// <remarks>
/// appKey 可能来自请求参数时，切换必须经本接口授权，否则可跨租户读取他人应用上下文与令牌。
/// 未注册实现时切换入口抛 <see cref="InvalidOperationException"/>；单应用或完全受信场景应显式注册放行实现。
/// </remarks>
public interface IAppAccessAuthorizer
{
    /// <summary>
    /// 判定是否允许切换到指定应用。
    /// </summary>
    /// <param name="appKey">目标应用标识，已通过格式与存在性校验。</param>
    /// <returns>允许返回 <c>true</c>；返回 <c>false</c> 时调用方应拒绝切换。</returns>
    bool CanSwitchTo(string appKey);
}
