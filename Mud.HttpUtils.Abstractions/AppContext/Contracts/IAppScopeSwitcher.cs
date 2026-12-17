// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 以 appKey 作用域式切换应用上下文。
/// </summary>
/// <remarks>
/// appKey 可能来自外部输入，切换前强制做格式校验与 <see cref="IAppAccessAuthorizer"/> 授权判定，未注册授权器时默认拒绝。
/// 受信路径 <see cref="IAppContextHolder.SwitchTo"/> 不做守卫，只接受可信来源的上下文实例。
/// 默认与 TokenManager 模式可实现本接口；HttpClient 模式不生成切换成员，不应继承。
/// </remarks>
public interface IAppScopeSwitcher : IAppContextHolder
{
    /// <summary>
    /// 切换到指定应用并返回作用域，释放时恢复之前的上下文。
    /// </summary>
    /// <param name="appKey">应用的唯一标识，区分大小写。</param>
    /// <returns>释放时恢复原上下文的对象，建议配合 <c>using</c> 使用。</returns>
    /// <remarks>执行 appKey 格式校验与授权判定；未注册授权器时抛 <see cref="InvalidOperationException"/>。</remarks>
    IDisposable UseAppScope(string appKey);

    /// <summary>
    /// 切换到默认应用并返回作用域，释放时恢复之前的上下文。
    /// </summary>
    /// <returns>释放时恢复原上下文的对象，建议配合 <c>using</c> 使用。</returns>
    IDisposable UseDefaultAppScope();
}
