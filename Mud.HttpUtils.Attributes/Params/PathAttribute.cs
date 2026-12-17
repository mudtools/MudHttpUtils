// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注参数或属性为 URL 路径参数。
/// </summary>
/// <remarks>
/// 值替换请求 URI 中的同名占位符；名称、格式化字符串与 URL 编码可配置。
/// </remarks>
/// <example>
/// [Get("/api/users/{id}")]
/// Task&lt;User&gt; GetUserAsync([Path] int id);
///
/// [Get("/api/reports/{reportDate}")]
/// Task&lt;Report&gt; GetReportAsync([Path(FormatString = "yyyy-MM-dd")] DateTime date);
/// </example>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, AllowMultiple = false)]
public sealed class PathAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="PathAttribute"/> 类的新实例。
    /// </summary>
    public PathAttribute()
    {
    }

    /// <summary>
    /// 初始化 <see cref="PathAttribute"/> 类的新实例。
    /// </summary>
    /// <param name="formatString">格式化字符串，用于格式化参数值（如日期格式 "yyyy-MM-dd"）。</param>
    public PathAttribute(string? formatString) =>
        FormatString = formatString;

    /// <summary>
    /// 获取或设置路径参数的名称（占位符名称）。
    /// </summary>
    /// <remarks>
    /// 如果未指定，则使用参数名称作为占位符名称。
    /// </remarks>
    public string? Name { get; set; }

    /// <summary>
    /// 获取或设置路径参数值的格式化字符串。
    /// </summary>
    /// <remarks>
    /// 含占位符时按 <c>string.Format</c> 处理；值实现 <c>IFormattable</c> 时按其格式说明符处理，否则调用 <c>ToString</c>。
    /// </remarks>
    /// <example>
    /// [Get("/api/reports/{reportDate}")]
    /// Task&lt;Report&gt; GetReportAsync([Path(FormatString = "yyyy-MM-dd")] DateTime date);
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
    /// 获取或设置是否对路径参数值做 URL 编码。
    /// </summary>
    /// <value>默认为 true。</value>
    /// <remarks>
    /// 关闭编码可传递含 / 的路径段或完整路径，但须确保值可信，避免 URL 注入。
    /// </remarks>
    /// <example>
    /// [Get("/api/resource/{path}")]
    /// Task GetResourceAsync([Path(UrlEncode = false)] string path);
    /// </example>
    public bool UrlEncode { get; set; } = true;
}
