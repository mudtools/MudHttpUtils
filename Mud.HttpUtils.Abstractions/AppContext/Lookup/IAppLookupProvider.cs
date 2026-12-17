// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 以外部标识反查应用标识。
/// </summary>
/// <remarks>
/// 用于外部回调只携带第三方标识、宿主需先取得 appKey 再走应用解析或作用域切换的场景。
/// 未命中、映射歧义与非法输入一律返回 <c>false</c>；本契约不做上下文物化与授权判定，切换前仍须经授权链路。
/// 键值按序数比较（区分大小写），空值项被忽略；多键互证指向同一 appKey 时才返回 <c>true</c>。
/// </remarks>
public interface IAppLookupProvider
{
    /// <summary>
    /// 以一组外部标识反查应用标识。
    /// </summary>
    /// <param name="externalIds">外部标识集合；<c>null</c>、空集合或全部为空值视为非法输入。</param>
    /// <param name="appKey">成功时为解析出的应用标识，否则为 <c>null</c>。</param>
    /// <returns>解析成功返回 <c>true</c>；未命中、映射歧义、输入非法或映射目标已失效返回 <c>false</c>。</returns>
    bool TryResolveAppKey(IReadOnlyDictionary<string, string> externalIds, out string? appKey);
}
