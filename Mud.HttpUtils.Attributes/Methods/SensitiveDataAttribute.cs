// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;


/// <summary>
/// 标注属性为敏感数据，日志输出时掩码处理。
/// </summary>
/// <remarks>
/// 仅对属性生效，标注在其他位置产生编译错误 CS0592。
/// 生效前提：容器内注册反射式掩码器且脱敏入口使用该掩码器，否则本特性静默无效。
/// AOT 场景下反射元数据可能被裁剪，应改用编译期登记的 DTO 类型，不要依赖本特性。
/// </remarks>
/// <example>
/// public class LoginRequest
/// {
///     public string Username { get; set; }
///
///     [SensitiveData(MaskMode = SensitiveDataMaskMode.Hide)]
///     public string Password { get; set; }
/// }
/// </example>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class SensitiveDataAttribute : Attribute
{
    /// <summary>
    /// 获取或设置敏感数据的掩码模式。
    /// </summary>
    /// <value>默认为 <see cref="SensitiveDataMaskMode.Mask"/>。</value>
    public SensitiveDataMaskMode MaskMode { get; set; } = SensitiveDataMaskMode.Mask;

    /// <summary>
    /// 获取或设置掩码模式下保留的前缀字符数量。
    /// </summary>
    /// <value>默认为 2。</value>
    public int PrefixLength { get; set; } = 2;

    /// <summary>
    /// 获取或设置掩码模式下保留的后缀字符数量。
    /// </summary>
    /// <value>默认为 2。</value>
    public int SuffixLength { get; set; } = 2;
}
