// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 放行所有应用切换的授权器。
/// </summary>
/// <remarks>
/// 未注册 <see cref="IAppAccessAuthorizer"/> 时，生成代码的应用切换调用会抛
/// <see cref="InvalidOperationException"/>；本类型用于单应用或完全受信宿主。无状态且线程安全，
/// 多租户宿主应改用校验调用主体与 appKey 绑定的实现。
/// </remarks>
/// <example>
/// <code>
/// services.AddSingleton&lt;IAppAccessAuthorizer, AllowAllAppAccessAuthorizer&gt;();
/// </code>
/// </example>
public sealed class AllowAllAppAccessAuthorizer : IAppAccessAuthorizer
{
    /// <inheritdoc />
    /// <returns>恒为 <c>true</c>。</returns>
    public bool CanSwitchTo(string appKey) => true;
}
