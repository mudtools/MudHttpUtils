// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Mud.HttpUtils.Payloads;

/// <summary>
/// 外部报文的通用节点投影。
/// </summary>
/// <remarks>
/// 消费方只需提供原始报文到本类型的一次性适配器，上游即可对具体报文格式零依赖，并保持 AOT 与裁剪安全。
/// 实例构造后不可变（子节点与属性在构造期复制冻结），可安全共享与缓存。
/// </remarks>
public sealed class PayloadNode
{
    private static readonly PayloadNode[] EmptyNodes = new PayloadNode[0];

    private static readonly IReadOnlyDictionary<string, string> EmptyAttributes =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(0, StringComparer.Ordinal));

    private readonly PayloadNode[] _children;

    /// <summary>
    /// 构造节点。
    /// </summary>
    /// <param name="name">节点名（XML 元素名或 JSON 键）。</param>
    /// <param name="value">节点文本；无文本时传 <c>null</c>。</param>
    /// <param name="children">子节点，顺序即源顺序；<c>null</c> 或空表示叶节点。</param>
    /// <param name="attributes">属性集；<c>null</c> 或空表示无属性。</param>
    /// <remarks>构造器公开，便于消费方在测试中直接构造节点而无需引入具体报文格式依赖。</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="children"/> 含 null 元素。</exception>
    public PayloadNode(
        string name,
        string? value = null,
        IReadOnlyList<PayloadNode>? children = null,
        IReadOnlyDictionary<string, string>? attributes = null)
    {
        if (name == null)
            throw new ArgumentNullException(nameof(name));

        Name = name;
        Value = value;

        if (children == null || children.Count == 0)
        {
            _children = EmptyNodes;
        }
        else
        {
            var copy = new PayloadNode[children.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                copy[i] = children[i]
                    ?? throw new ArgumentException("子节点不得为 null。", nameof(children));
            }

            _children = copy;
        }

        if (attributes == null || attributes.Count == 0)
        {
            Attributes = EmptyAttributes;
        }
        else
        {
            var copy = new Dictionary<string, string>(attributes.Count, StringComparer.Ordinal);
            foreach (var pair in attributes)
                copy[pair.Key] = pair.Value;

            Attributes = new ReadOnlyDictionary<string, string>(copy);
        }
    }

    /// <summary>节点名（XML 元素名 / JSON 键）。</summary>
    public string Name { get; }

    /// <summary>节点文本（对应 <c>XElement.Value</c> 的全后代文本语义）；无文本时为 <see langword="null"/>。</summary>
    public string? Value { get; }

    /// <summary>子节点（保持源顺序；无子节点时为空只读列表）。</summary>
    public IReadOnlyList<PayloadNode> Children => _children;

    /// <summary>属性集（XML 属性 / JSON 同层伴生字段；无属性时为空只读字典）。</summary>
    public IReadOnlyDictionary<string, string> Attributes { get; }

    /// <summary>
    /// 按名取直接子节点（名称区分大小写）；不存在返回 <see langword="null"/>（不抛异常）。
    /// </summary>
    /// <param name="name">子节点名。</param>
    /// <remarks>同名子节点只返回第一个；缺失与畸形输入统一按默认值处理，不抛异常。</remarks>
    public PayloadNode? Child(string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        for (var i = 0; i < _children.Length; i++)
        {
            if (string.Equals(_children[i].Name, name, StringComparison.Ordinal))
                return _children[i];
        }

        return null;
    }

    /// <summary>是否含指定名的直接子节点。</summary>
    /// <param name="name">子节点名。</param>
    /// <returns>存在返回 <see langword="true"/>。</returns>
    public bool Has(string name) => Child(name) != null;

    /// <summary>叶节点便捷工厂（测试与「标量字段」用例最常用）。</summary>
    /// <param name="name">节点名。</param>
    /// <param name="value">节点文本。</param>
    /// <returns>无子节点、无属性的节点。</returns>
    public static PayloadNode Leaf(string name, string? value = null) => new PayloadNode(name, value);
}
