// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注接口由源代码生成器生成 HTTP 客户端实现。
/// </summary>
/// <remarks>
/// 配合方法级 HTTP 方法与参数特性声明式定义 API。基地址在依赖注入注册时给出，不在接口上声明。
/// 生成的实现类按本特性的属性配置内容类型、超时、分组与命名。
/// </remarks>
/// <example>
/// [HttpClientApi(HttpClient = "UserApi", Timeout = 30)]
/// public interface IUserApi
/// {
///     [Get("/api/users/{id}")] Task&lt;User&gt; GetUserAsync(int id);
/// }
/// </example>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false)]
public sealed class HttpClientApiAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="HttpClientApiAttribute"/> 类的新实例。
    /// </summary>
    public HttpClientApiAttribute()
    {
    }

    /// <summary>
    /// 获取或设置请求的默认内容类型。
    /// </summary>
    /// <value>默认为 "application/json"。</value>
    public string ContentType { get; set; } = "application/json";

    /// <summary>
    /// 未显式设置 <see cref="Timeout"/> 时的默认请求超时时间（秒）。
    /// </summary>
    /// <remarks>
    /// 生成器以本常量作为默认值来源，产出的命名客户端超时以此为准。
    /// 手动注册的命名客户端不受影响，仍使用 HttpClient 自身默认超时。
    /// </remarks>
    public const int DefaultTimeoutSeconds = 50;

    /// <summary>
    /// 获取或设置请求超时时间（秒）。
    /// </summary>
    /// <value>默认为 50 秒（<see cref="DefaultTimeoutSeconds"/>）。</value>
    public int Timeout { get; set; } = DefaultTimeoutSeconds;

    /// <summary>
    /// 获取或设置服务注册组名称，用于将客户端分组管理。
    /// </summary>
    public string? RegistryGroupName { get; set; }

    /// <summary>
    /// 获取或设置令牌管理器名称，指定用于该客户端的令牌管理策略。
    /// </summary>
    public string? TokenManage { get; set; }

    /// <summary>
    /// 获取或设置 HttpClient 实例名称，用于引用已注册的 HttpClient。
    /// </summary>
    public string? HttpClient { get; set; }

    /// <summary>
    /// 获取或设置一个值，该值指示此接口生成的类是否为抽象类。
    /// </summary>
    /// <remarks>
    /// 抽象类不会生成完整的实现代码，通常用作基类供其他接口继承。
    /// </remarks>
    public bool IsAbstract { get; set; }

    /// <summary>
    /// 获取或设置继承来源，用于标识此接口继承自哪个接口。
    /// </summary>
    public string? InheritedFrom { get; set; }
}
