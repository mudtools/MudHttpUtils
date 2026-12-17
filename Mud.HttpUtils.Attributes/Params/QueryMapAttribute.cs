// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 查询参数序列化方法
/// </summary>
public enum QuerySerializationMethod
{
    /// <summary>
    /// 使用 ToString() 序列化（默认）
    /// </summary>
    ToString,

    /// <summary>
    /// 使用 JSON 序列化
    /// </summary>
    Json
}

/// <summary>
/// 标注参数将其属性展开为查询参数。
/// </summary>
/// <remarks>
/// 参数类型为普通 POCO 或实现 <see cref="IQueryParameter"/>；嵌套属性名以 <see cref="PropertySeparator"/> 连接。
/// </remarks>
/// <example>
/// public class SearchCriteria { public string? Keyword { get; set; } }
///
/// [Get("/api/search")]
/// Task&lt;SearchResult&gt; SearchAsync([QueryMap] SearchCriteria criteria);
/// </example>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, AllowMultiple = false)]
public sealed class QueryMapAttribute : Attribute
{
    /// <summary>
    /// 获取或设置属性名称分隔符，用于嵌套属性。
    /// </summary>
    /// <value>默认为 "_"（下划线）。</value>
    public string PropertySeparator { get; set; } = "_";

    /// <summary>
    /// 获取或设置查询参数的序列化方法。
    /// </summary>
    /// <value>默认为 <see cref="QuerySerializationMethod.ToString"/>。</value>
    public QuerySerializationMethod SerializationMethod { get; set; } = QuerySerializationMethod.ToString;

    /// <summary>
    /// 获取或设置一个值，该值指示是否对查询参数值进行 URL 编码。
    /// </summary>
    /// <value>默认为 true（启用 URL 编码）。</value>
    public bool UrlEncode { get; set; } = true;

    /// <summary>
    /// 获取或设置一个值，该值指示是否包含值为 null 的属性。
    /// </summary>
    /// <value>默认为 false（不包含 null 值属性）。</value>
    public bool IncludeNullValues { get; set; }
}
