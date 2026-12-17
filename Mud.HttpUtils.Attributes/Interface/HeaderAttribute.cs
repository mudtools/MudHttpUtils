// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注参数、方法、接口或属性为请求头。
/// </summary>
/// <remarks>
/// 参数级取参数值，方法级与接口级添加固定请求头，接口属性级由实现类的属性值动态提供。
/// 可重复标注以添加多个请求头。
/// </remarks>
/// <example>
/// [Get("/api/users")]
/// Task&lt;List&lt;User&gt;&gt; GetUsersAsync([Header("X-API-Key")] string apiKey);
///
/// [Header("Accept", "application/json")] Task&lt;List&lt;User&gt;&gt; ListAsync();
/// </example>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Interface | AttributeTargets.Parameter | AttributeTargets.Property, AllowMultiple = true)]
public sealed class HeaderAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="HeaderAttribute"/> 类的新实例。
    /// </summary>
    public HeaderAttribute()
    {
    }

    /// <summary>
    /// 初始化 <see cref="HeaderAttribute"/> 类的新实例。
    /// </summary>
    /// <param name="name">请求头的名称。</param>
    public HeaderAttribute(string name)
    {
        Name = name;
    }

    /// <summary>
    /// 初始化 <see cref="HeaderAttribute"/> 类的新实例。
    /// </summary>
    /// <param name="name">请求头的名称。</param>
    /// <param name="value">请求头的值。</param>
    public HeaderAttribute(string name, object? value)
        : this(name) =>
        Value = value;

    /// <summary>
    /// 获取或设置请求头的名称。
    /// </summary>
    public string? Name { get; set; }

    private object? _field;

    /// <summary>
    /// 获取或设置请求头的值。
    /// </summary>
    /// <remarks>
    /// 设置此属性时会自动标记 <see cref="HasSetValue"/> 为 true。
    /// </remarks>
    public object? Value
    {
        get => _field;
        set
        {
            _field = value;
            HasSetValue = true;
        }
    }

    /// <summary>
    /// 获取或设置请求头的别名，用于映射到不同的请求头名称。
    /// </summary>
    public string? AliasAs { get; set; }

    /// <summary>
    /// 获取或设置一个值，该值指示是否替换已有的同名请求头。
    /// </summary>
    /// <value>默认为 false（追加模式）。</value>
    public bool Replace { get; set; }

    /// <summary>
    /// 获取或设置请求头值的格式化字符串。
    /// </summary>
    /// <remarks>
    /// 含占位符时按 <c>string.Format</c> 处理；值实现 <c>IFormattable</c> 时按其格式说明符处理，否则调用 <c>ToString</c>。
    /// </remarks>
    /// <example>
    /// [Get("/api/ping")]
    /// Task PingAsync([Header("X-Request-Id", FormatString = "N")] Guid requestId);
    /// </example>
    public string? FormatString { get; set; }

    /// <summary>
    /// 获取或设置格式化字符串的别名属性，等效于 <see cref="FormatString"/>。
    /// </summary>
    public string? Format
    {
        get => FormatString;
        set => FormatString = value;
    }

    /// <summary>
    /// 获取一个值，该值指示是否已设置 <see cref="Value"/> 属性。
    /// </summary>
    internal bool HasSetValue { get; private set; }
}
