// -----------------------------------------------------------------------
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 诊断 ID 的唯一来源。
/// </summary>
/// <remarks>
/// <para>
/// 纯字符串常量，不引用任何 Roslyn 命名空间：本文件被 Generator 直接编译，也被 CodeFixes 以 Compile Include
/// 链接编译，两侧共用同一份 ID。无 Roslyn 依赖是加载隔离的前提，不得引入。
/// </para>
/// </remarks>
internal static class DiagnosticIds
{
    // ── HttpClient API 生成器（代码修复器需感知） ──

    /// <summary>HTTPCLIENT005：URL 模板格式无效。</summary>
    public const string HttpClientInvalidUrlTemplate = "HTTPCLIENT005";

    /// <summary>HTTPCLIENT007：HttpClient 与 TokenManage 互斥。</summary>
    public const string HttpClientAndTokenManagerMutuallyExclusive = "HTTPCLIENT007";

    /// <summary>HTTPCLIENT033：同一编译含两个及以上接口时命名客户端绑定脱节。</summary>
    public const string HttpClientNamedClientBindingMismatch = "HTTPCLIENT033";

    /// <summary>HTTPCLIENT034：[Cache(VaryByUser=true)] 但接口无用户身份来源，键退化为 user:anonymous。</summary>
    public const string HttpClientVaryByUserWithoutIdentity = "HTTPCLIENT034";

    // ── 生成器面向消费方的 AOT 接入提示 ──

    /// <summary>MUDGEN301：IAsyncEnumerable 流式方法生成的调用恒传 null JsonTypeInfo，AOT 下需接入 JsonSerializerContext。</summary>
    public const string AsyncEnumerableAotJsonTypeInfoMissing = "MUDGEN301";

    // ── AOT JSON 序列化 ──

    /// <summary>AOT004：DTO 未被任何 JsonSerializerContext 覆盖。</summary>
    public const string AotDtoNotCoveredByContext = "AOT004";

    /// <summary>AOT005：查询参数类型使用 JSON 序列化但未被 Context 覆盖。</summary>
    public const string AotQueryParameterNotInContext = "AOT005";

    /// <summary>AOT006：[HttpJsonSerializable] 类型未被任何 JsonSerializerContext 覆盖。</summary>
    public const string AotJsonSerializableNotCovered = "AOT006";

    /// <summary>AOT007：Native AOT 上下文下使用 XML 序列化。</summary>
    public const string AotXmlNotSupported = "AOT007";

    // ── 接口规范 / DI 生命周期（MUD 系列，由本程序集内的分析器报告） ──

    /// <summary>MUD001：接口方法缺少 HTTP 方法特性。</summary>
    public const string MudMethodMissingHttpMethodAttribute = "MUD001";

    /// <summary>MUD002：接口方法返回类型不受生成器支持。</summary>
    public const string MudMethodInvalidReturnType = "MUD002";

    /// <summary>MUD004：ITokenManager 实现未注册为 Singleton。</summary>
    public const string MudNonSingletonTokenManager = "MUD004";

    /// <summary>MUD005：Token 注入模式使用 Query（令牌进入 URL，代理/访问日志/浏览器历史不可控）。</summary>
    public const string MudQueryTokenInjectionMode = "MUD005";

    // ── 载荷字段映射生成器（PAYLOAD*，由 PayloadFieldMapGenerator 报告） ──

    /// <summary>PAYLOAD001：载荷字段映射生成内部错误（生成器兜底，带 NotConfigurable）。</summary>
    public const string PayloadGenerationError = "PAYLOAD001";

    /// <summary>PAYLOAD002：载荷契约类必须为 partial。</summary>
    public const string PayloadContractTypeNotPartial = "PAYLOAD002";

    /// <summary>PAYLOAD003：未指定 Converter 类型。</summary>
    public const string PayloadConverterNotSpecified = "PAYLOAD003";

    /// <summary>PAYLOAD004：转换器上找不到指定的转换方法。</summary>
    public const string PayloadConverterMethodNotFound = "PAYLOAD004";

    /// <summary>PAYLOAD005：转换方法返回值不可赋给目标属性。</summary>
    public const string PayloadConverterReturnTypeMismatch = "PAYLOAD005";

    /// <summary>PAYLOAD006：字段映射声明非法。</summary>
    public const string PayloadFieldDeclarationInvalid = "PAYLOAD006";

    /// <summary>PAYLOAD007：无法按属性类型推断字段形态。</summary>
    public const string PayloadFieldFormatNotInferable = "PAYLOAD007";

    /// <summary>PAYLOAD008：手写 PayloadFieldMap 与 [PayloadContract] 冲突。</summary>
    public const string PayloadHandwrittenMapConflict = "PAYLOAD008";

    /// <summary>PAYLOAD009：载荷契约类形态不受支持（泛型 / 嵌套 / record / 非 class）。</summary>
    public const string PayloadContractTypeShapeUnsupported = "PAYLOAD009";
}
