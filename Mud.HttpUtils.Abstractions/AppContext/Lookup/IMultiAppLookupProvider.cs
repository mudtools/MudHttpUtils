// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 以外部标识反查多个应用标识的可选契约。
/// </summary>
/// <remarks>
/// 同一外部标识可能注册在多个应用，本契约返回全部命中，而 <see cref="IAppLookupProvider"/> 保持单结果语义。
/// 经 <see cref="DefaultAppManager{TAppContext}"/> 注入时须同时实现两个接口，管理器检测到本接口即优先走多命中路径。
/// 纯反查、无副作用与授权判定；不得抛异常，输入非法、未命中或内部失败一律返回空集。
/// </remarks>
public interface IMultiAppLookupProvider
{
    /// <summary>以一组外部标识反查全部匹配的应用标识。</summary>
    /// <param name="externalIds">外部标识集合；<c>null</c> 或空集合视为非法输入，返回空集。</param>
    /// <returns>去重后的全部匹配 appKey；零命中或输入非法返回空集，不为 <c>null</c>。</returns>
    IEnumerable<string> ResolveAllAppKeys(IReadOnlyDictionary<string, string> externalIds);
}
