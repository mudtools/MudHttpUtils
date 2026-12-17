// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System;

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 声明属性映射自外部报文的哪个元素。
/// </summary>
/// <remarks>
/// 元素名与属性名的配对由编译器校验，写错即产生编译期诊断而非运行期静默丢字段。
/// 属性须非 static、可写且非 init-only，否则报告诊断。
/// </remarks>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class PayloadFieldAttribute : Attribute
{
    /// <summary>初始化字段映射声明。</summary>
    /// <param name="element">源端元素名（XML 元素名 / JSON 键）。</param>
    public PayloadFieldAttribute(string element)
    {
        Element = element;
    }

    /// <summary>源端元素名（XML 元素名 / JSON 键）。</summary>
    public string Element { get; }

    /// <summary>字段形态；留空（<see cref="PayloadFieldFormat.Auto"/>）由生成器按属性类型推断，推断失败报 <c>PAYLOAD007</c>。</summary>
    public PayloadFieldFormat Format { get; set; } = PayloadFieldFormat.Auto;

    /// <summary>分隔符（<see cref="PayloadFieldFormat.Delimited"/> 专用，默认 <c>,</c>）；显式给出时不得与 <see cref="ItemName"/> 并存。</summary>
    public char Separator { get; set; } = ',';

    /// <summary>嵌套项元素名（<see cref="PayloadFieldFormat.Items"/> / <see cref="PayloadFieldFormat.ItemsWithAttributes"/> 专用）。</summary>
    public string? ItemName { get; set; }

    /// <summary>承载名称的属性名（<see cref="PayloadFieldFormat.ItemsWithAttributes"/> 专用，如 ExtAttr 项的 <c>Name</c>）。</summary>
    public string? NameAttribute { get; set; }

    /// <summary>承载值的子元素名（<see cref="PayloadFieldFormat.ItemsWithAttributes"/> 专用，如 ExtAttr 项的 <c>Text</c>）。</summary>
    public string? ValueElement { get; set; }

    /// <summary>
    /// 显式转换方法名（相对 <see cref="PayloadContractAttribute.Converter"/> 声明的类型）。
    /// 给出时优先于按属性类型的自动推断（枚举、自定义类型等无标准形态时使用）。
    /// </summary>
    /// <remarks>
    /// 方法须为 static、非泛型且恰有一个参数：参数为报文节点时传入节点，为字符串时传入其文本值。
    /// 返回值须可隐式转换为属性类型，否则报告诊断。
    /// </remarks>
    public string? Method { get; set; }
}
