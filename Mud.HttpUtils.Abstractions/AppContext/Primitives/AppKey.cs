// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 应用标识的校验与安全文本化门面。
/// </summary>
/// <remarks>
/// 纯函数、无状态；生成代码位于消费方程序集，可直接调用本门面做授权前校验与日志安全回显。
/// appKey 区分大小写且不做归一化，注册与查询必须使用完全一致的文本。
/// </remarks>
public static class AppKey
{
    /// <summary>应用标识允许的最大长度（128）。</summary>
    public const int MaxLength = AppKeyValidator.MaxLength;

    /// <summary>
    /// 判断应用标识是否合法。
    /// </summary>
    /// <param name="value">待校验的应用标识。</param>
    /// <returns>非空、长度不超过 <see cref="MaxLength"/>、仅由字母数字与 <c>'.'</c> <c>'_'</c> <c>'-'</c> 组成且首字符为字母或数字时返回 <c>true</c>。</returns>
    /// <remarks>大小写敏感，不做归一化。</remarks>
    public static bool IsValid(string? value) => AppKeyValidator.IsValid(value);

    /// <summary>
    /// 转换为可安全写入日志或异常消息的文本。
    /// </summary>
    /// <param name="value">原始标识，可含不可信输入。</param>
    /// <returns>截断到 <see cref="MaxLength"/> 并过滤控制字符后的文本；输入为 null 或空时返回空字符串。</returns>
    /// <remarks>实现不依赖输入语义，同样适用于 userId 等其他外部标识的安全回显。</remarks>
    public static string ToSafeText(string? value) => AppKeyValidator.ToSafeText(value);
}
