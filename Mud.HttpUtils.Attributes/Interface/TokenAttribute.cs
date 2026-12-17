// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Attributes;


/// <summary>
/// 标注参数、接口或方法使用令牌认证。
/// </summary>
/// <remarks>
/// 标注后生成代码取令牌并按 <see cref="InjectionMode"/> 注入；方法级标注覆盖接口级。
/// 本特性的字符串属性只接受键名与标识符，其值会原样写入生成的源码，禁止填入令牌值或任何机密。
/// 真实密钥只能由运行时经环境变量或密钥服务取得后由令牌提供器注入。
/// </remarks>
/// <example>
/// [HttpClientApi]
/// [Token("UserAccessToken", Scopes = "user:read")]
/// public interface IProfileApi
/// {
///     [Get("/api/user/profile")] Task&lt;Profile&gt; GetProfileAsync();
/// }
/// </example>
/// <param name="tokenType">令牌类型，同时作为 <see cref="TokenManagerKey"/> 的默认值。</param>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Interface | AttributeTargets.Method, AllowMultiple = false)]
public sealed class TokenAttribute(string tokenType = TokenTypes.AccessToken) : Attribute
{

    /// <summary>
    /// 获取或设置令牌类型。
    /// </summary>
    /// <value>默认为 <see cref="TokenTypes.AccessToken"/>。</value>
    public string TokenType { get; set; } = tokenType;

    /// <summary>
    /// 获取或设置令牌注入模式（请求头、查询参数等）。
    /// </summary>
    /// <value>默认为 <see cref="TokenInjectionMode.Header"/>。</value>
    public TokenInjectionMode InjectionMode { get; set; } = TokenInjectionMode.Header;

    /// <summary>
    /// 获取或设置令牌参数的名称。在 Header 模式下默认为 "Authorization"，在 Query 模式下可自定义。
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// 获取或设置令牌作用域，多个作用域以逗号分隔。
    /// </summary>
    /// <example>
    /// [Token(TokenType = "UserAccessToken", Scopes = "user:read,user:write")]
    /// Task&lt;Profile&gt; GetProfileAsync();
    /// </example>
    public string? Scopes { get; set; }

    /// <summary>
    /// 获取或设置令牌管理器的查找键。
    /// 当指定此值时，代码生成器将使用此键而非 TokenType 从 IMudAppContext 中查找令牌管理器。
    /// </summary>
    /// <remarks>
    /// 用于解耦业务概念（令牌类型）与技术查找键，多个令牌类型可映射到同一令牌管理器。
    /// 未指定时以 <see cref="TokenType"/> 作为查找键；主构造函数参数会同时设置两者。
    /// </remarks>
    public string? TokenManagerKey { get; set; } = tokenType;

    /// <summary>
    /// 获取或设置令牌注入时使用的认证方案（Scheme），仅 Header/Authorization 注入模式使用。
    /// 例如 "Bearer"、"Basic" 或自定义方案。
    /// </summary>
    /// <remarks>
    /// 留空时按注入模式回退：<see cref="TokenInjectionMode.BasicAuth"/> 用 "Basic"，其余用 "Bearer"。
    /// 生成的令牌注入代码与令牌恢复上下文均采用本值。
    /// </remarks>
    public string? Scheme { get; set; }

    /// <summary>
    /// 获取或设置一个值，该值指示此令牌是否需要用户 ID。
    /// </summary>
    /// <remarks>
    /// 当设置为 true 时，生成的代码将通过 ICurrentUserContext 获取当前用户 ID，
    /// 并将其传递给 ITokenProvider 以获取用户级令牌。
    /// 如果未显式指定，则根据 TokenType 自动推断：
    /// TokenType 为 "UserAccessToken" 时默认为 true，否则默认为 false。
    /// </remarks>
    public bool RequiresUserId { get; set; }

    /// <summary>
    /// 获取或设置 URL 承载令牌诊断的豁免理由。
    /// </summary>
    /// <remarks>
    /// 非空理由表示已确认该接口必须经 URL 承载令牌，分析器对该诊断予以豁免；空值不构成豁免，理由应写明原因。
    /// 标注本特性同时会把接口令牌类型显式设为 <see cref="TokenTypes.AccessToken"/>，并生成取令牌与注入代码。
    /// 不使用令牌的端点应改用声明式诊断豁免，而非填写理由。
    /// </remarks>
    /// <example>
    /// [Token(InjectionMode = TokenInjectionMode.Query, Name = "access_token",
    ///        Justification = "平台契约要求凭据置于 Query")]
    /// Task&lt;Data&gt; GetDataAsync();
    /// </example>
    public string? Justification { get; set; }

    /// <summary>
    /// 获取或设置是否在方法级关闭令牌认证。
    /// </summary>
    /// <remarks>
    /// 设为 true 时该方法不取令牌、不注入、不参与令牌恢复，即使接口级已标注 <see cref="TokenAttribute"/>。
    /// 此时其余令牌参数被忽略并触发编译警告；参数级标注忽略该项并告警。
    /// </remarks>
    /// <example>
    /// [Token]
    /// public interface IChannelsApi
    /// {
    ///     [Get("/cgi-bin/clear_quota/v2")] [Token(Disabled = true)] Task&lt;Result&gt; ClearQuotaAsync();
    /// }
    /// </example>
    /// <value>默认为 false（继承接口级令牌语义）。</value>
    public bool Disabled { get; set; }
}
