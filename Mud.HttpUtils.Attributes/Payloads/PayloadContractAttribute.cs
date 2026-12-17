// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System;

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 声明类为外部报文的强类型载荷。
/// </summary>
/// <remarks>
/// 标注即由生成器产出 PayloadFieldMap 静态成员，可按载荷类逐个启用。
/// 目标类须为 partial 且不得手写同成员，否则报告诊断。
/// 泛型类、嵌套类、record 与非 class 形态不受支持。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class PayloadContractAttribute : Attribute
{
    /// <summary>初始化载荷契约声明。</summary>
    public PayloadContractAttribute()
    {
    }

    /// <summary>契约标识；留空则生成器取类简单名。</summary>
    public string? ContractId { get; set; }

    /// <summary>
    /// 转换器类型：其 public/internal static 方法被生成代码以
    /// <c>global::命名空间.类型.方法</c> 全限定形式调用。
    /// </summary>
    /// <remarks>
    /// 类上存在至少一个 <c>[PayloadField]</c> 属性时必填（否则报告 <c>PAYLOAD003</c>）；
    /// 零字段映射表（未知事件兜底载荷）可不指定。
    /// </remarks>
    public Type? Converter { get; set; }

    /// <summary>作用域回退节点名（报文布局差异，如 <c>BatchJob</c>）；无则留空。</summary>
    public string? ScopeFallback { get; set; }
}
