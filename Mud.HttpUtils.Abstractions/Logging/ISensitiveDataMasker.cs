// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 敏感数据掩码模式枚举，定义了在日志中如何处理敏感数据的显示方式。
/// </summary>
public enum SensitiveDataMaskMode
{
    /// <summary>
    /// 隐藏模式：完全隐藏敏感数据，通常显示为固定占位符（如 "***" 或 "[REDACTED]"）。
    /// 适用于高度敏感的信息，如密码、密钥等。
    /// </summary>
    Hide,

    /// <summary>
    /// 掩码模式：部分显示敏感数据，保留前缀和后缀，中间部分用掩码字符替换。
    /// 例如：信用卡号 "1234567890123456" 可能显示为 "12**********3456"。
    /// 这是默认模式，平衡了安全性和调试便利性。
    /// </summary>
    Mask,

    /// <summary>
    /// 仅类型模式：不显示任何实际数据，只显示数据类型信息。
    /// 例如：可能显示为 "[String: 16 chars]" 或 "[CreditCard]"。
    /// 适用于需要知道数据类型但完全不需要查看实际值的场景。
    /// </summary>
    TypeOnly
}

/// <summary>
/// 在日志与监控输出中掩码敏感数据。
/// </summary>
/// <remarks>
/// 可配合 SensitiveDataAttribute（Attributes 程序集）标记需掩码的字段或属性。
/// 掩码可能在高频日志路径被调用，实现须关注开销。
/// </remarks>
/// <example>
/// <code>
/// var masker = serviceProvider.GetRequiredService&lt;ISensitiveDataMasker&gt;();
/// var masked = masker.Mask("13800001234", SensitiveDataMaskMode.Mask);
/// var json = masker.MaskObject(order);
/// </code>
/// </example>
public interface ISensitiveDataMasker
{
    /// <summary>
    /// 掩码字符串值。
    /// </summary>
    /// <param name="value">原始字符串。</param>
    /// <param name="mode">掩码模式，默认 <see cref="SensitiveDataMaskMode.Mask"/>。</param>
    /// <param name="prefixLength">掩码模式下保留的前缀字符数。</param>
    /// <param name="suffixLength">掩码模式下保留的后缀字符数。</param>
    /// <returns>掩码后的字符串；输入为 null 或空时原样返回。</returns>
    /// <remarks>Hide 模式忽略前缀与后缀参数；TypeOnly 模式只返回类型信息。</remarks>
    string Mask(string value, SensitiveDataMaskMode mode = SensitiveDataMaskMode.Mask, int prefixLength = 2, int suffixLength = 2);

    /// <summary>
    /// 掩码对象中标记为敏感的字段。
    /// </summary>
    /// <param name="obj">目标对象实例。</param>
    /// <returns>掩码后的对象表示，通常为序列化文本。</returns>
    /// <remarks>
    /// 通常经反射与序列化实现，须注意循环引用与重复处理的开销。
    /// 本接口不标注 AOT 特性：接口标注会连累 AOT 安全的实现，非 AOT 安全的实现须自行标注并压制标注不匹配告警。
    /// AOT 场景请注入 AotSafeSensitiveDataMasker 并预先注册脱敏规则。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="obj"/> 为 null 时可能抛出。</exception>
    string MaskObject(object obj);
}
