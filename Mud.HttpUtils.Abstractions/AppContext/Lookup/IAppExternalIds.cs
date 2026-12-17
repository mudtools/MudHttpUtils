// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 声明应用上下文携带的外部标识。
/// </summary>
/// <remarks>
/// 可选能力：<see cref="DefaultAppManager{TAppContext}"/> 在注册与更新时按类型探测并登记反查索引，未实现则不参与反查。
/// 键值按序数比较（区分大小写），空键或空值被忽略；同一键在多个应用上取值相同时形成歧义，该键反查一律失败并报 <see cref="AppManagerDiagnostics.ExternalIdConflict"/>。
/// 实现应返回快照，不要暴露调用后仍会被原地修改的可变字典。
/// </remarks>
public interface IAppExternalIds
{
    /// <summary>
    /// 获取本应用的外部标识集合（键到值的映射）。
    /// </summary>
    IReadOnlyDictionary<string, string> ExternalIds { get; }
}
