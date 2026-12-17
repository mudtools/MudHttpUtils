// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;


/// <summary>
/// 生成器常量配置
/// </summary>
internal static class HttpClientGeneratorConstants
{
    public static readonly string[] TokenAttributeNames = ["TokenAttribute", "Token"];

    public static readonly string[] IgnoreGeneratorAttributeNames = ["IgnoreGeneratorAttribute", "IgnoreGenerator"];

    /// <summary>
    /// HttpClientApi特性名称数组
    /// </summary>
    public static string[] HttpClientApiAttributeNames = ["HttpClientApiAttribute", "HttpClientApi"];

    /// <summary>
    /// 支持的HTTP方法名称数组
    /// </summary>
    public static readonly string[] SupportedHttpMethods = ["Get", "GetAttribute", "Post", "PostAttribute", "Put", "PutAttribute", "Delete", "DeleteAttribute", "Patch", "PatchAttribute", "Head", "HeadAttribute", "Options", "OptionsAttribute"];

    /// <summary>
    /// [Phase5 优化 3.3] 支持的HTTP方法名称 HashSet，用于 O(1) 查找。
    /// </summary>
    public static readonly HashSet<string> SupportedHttpMethodsSet = new(SupportedHttpMethods, StringComparer.Ordinal);

    /// <summary>
    /// 路径参数特性名（长名 + 短名）。
    /// </summary>
    /// <remarks>
    /// 原集合含 <c>"RouteAttribute"</c>/<c>"Route"</c> 两个**幻影条目** ——
    /// <c>Mud.HttpUtils.Attributes</c> 中不存在 <c>RouteAttribute</c> 类型（全仓无 <c>class RouteAttribute</c>），
    /// 「早期文档的别名」从来不可能命中，属纯负债。已删除（`Generator/README.md` 已自认不存在 <c>[Route]</c>）。
    /// </remarks>
    public static readonly HashSet<string> PathAttributes = new HashSet<string>(StringComparer.Ordinal) { "PathAttribute", "Path" };
    public const string QueryAttribute = "QueryAttribute";
    public const string ArrayQueryAttribute = "ArrayQueryAttribute";
    public const string HeaderAttribute = "HeaderAttribute";
    public const string HeaderCollectionAttribute = "HeaderCollectionAttribute";
    public const string BodyAttribute = "BodyAttribute";
    public const string FormContentAttribute = "FormContentAttribute";
    public const string FilePathAttribute = "FilePathAttribute";
    public const string UploadAttribute = "UploadAttribute";
    public const string MultipartFormAttribute = "MultipartFormAttribute";
    public const string FormAttribute = "FormAttribute";
    public const string QueryMapAttribute = "QueryMapAttribute";
    public const string RawQueryStringAttribute = "RawQueryStringAttribute";

    /// <summary>
    /// 库契约 <c>ICurrentUserId</c> 的元数据全名（Abstractions 内定义，非泛型）。
    /// 供 <c>DetectICurrentUserId</c> 做 <see cref="Compilation.GetTypeByMetadataName(string)"/> 精确匹配——
    /// 简单名匹配会把消费方自定义同名异源接口误判为库契约实现（触发 CurrentUserId 成员发射）。
    /// </summary>
    public const string CurrentUserIdMetadataName = "Mud.HttpUtils.ICurrentUserId";

    // Token注入模式
    public const string TokenInjectionModeHeader = "Header";
    public const string TokenInjectionModeQuery = "Query";
    public const string TokenInjectionModePath = "Path";
    public const string TokenInjectionModeApiKey = "ApiKey";
    public const string TokenInjectionModeHmacSignature = "HmacSignature";
    public const string TokenInjectionModeBasicAuth = "BasicAuth";
    public const string TokenInjectionModeCookie = "Cookie";

    // Body加密相关命名参数
    public const string BodyEnableEncryptProperty = "EnableEncrypt";
    public const string BodyEncryptSerializeTypeProperty = "EncryptSerializeType";
    public const string BodyEncryptPropertyNameProperty = "EncryptPropertyName";

    // Token相关命名参数
    public const string TokenInjectionModeProperty = "InjectionMode";
    public const string TokenNameProperty = "Name";

    // HttpMethod响应相关命名参数
    public const string HttpMethodContentTypeProperty = "ContentType";
    public const string HttpMethodResponseContentTypeProperty = "ResponseContentType";
    public const string HttpMethodResponseEnableDecryptProperty = "ResponseEnableDecrypt";

    public const string TimeoutProperty = "Timeout";
    public const string RegistryGroupNameProperty = "RegistryGroupName";
    public const string TokenManageProperty = "TokenManage";
    public const string HttpClientProperty = "HttpClient";
    public const string IsAbstractProperty = "IsAbstract";
    public const string InheritedFromProperty = "InheritedFrom";
    // BaseAddressProperty 为死常量（全仓仅定义、无读取），已删除。
    // [HttpClientApi(BaseAddress = …)] 使用处会直接产生编译错误 CS0619（属性标注 [Obsolete(error: true)]）。

    // 原 BasePathAttributeNames 常量已删除（全仓零引用；真实判定为硬编码，
    // 见 InterfaceImplementationGenerator.ExtractBasePath：「BasePathAttribute」/「BasePath」）。

    public static readonly string[] AllowAnyStatusCodeAttributeNames = ["AllowAnyStatusCodeAttribute", "AllowAnyStatusCode"];

    public static readonly string[] CacheAttributeNames = ["CacheAttribute", "Cache"];

    public static readonly string[] InterfaceQueryAttributeNames = ["InterfaceQueryAttribute", "InterfaceQuery"];
    public static readonly string[] InterfacePathAttributeNames = ["InterfacePathAttribute", "InterfacePath"];
    public static readonly string[] HeaderMergeAttributeNames = ["HeaderMergeAttribute", "HeaderMerge"];
    public static readonly string[] SerializationMethodAttributeNames = ["SerializationMethodAttribute", "SerializationMethod"];

    /// <summary>接口级「允许未匹配路由占位符」标记特性名。</summary>
    public static readonly string[] AllowUnmatchedRouteParametersAttributeNames = ["AllowUnmatchedRouteParametersAttribute", "AllowUnmatchedRouteParameters"];

    public static readonly string[] RetryAttributeNames = ["RetryAttribute", "Retry"];
    public static readonly string[] CircuitBreakerAttributeNames = ["CircuitBreakerAttribute", "CircuitBreaker"];
    public static readonly string[] TimeoutAttributeNames = ["TimeoutAttribute", "Timeout"];

    /// <summary>
    /// 已知 HTTP 参数特性名集合（长名与短名）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 唯一来源：参数未标注其中任一特性时按类型推断默认特性（简单类型走 Query、复杂类型走 Body）。
    /// 刻意不含 Cache、Retry、CircuitBreaker、Timeout 等非参数级特性，纳入会改变自动推断行为。
    /// </para>
    /// </remarks>
    public static readonly HashSet<string> HttpParameterAttributeNames = new(StringComparer.Ordinal)
    {
        // Path（与 PathAttributes 保持同源；已移除 Route* 幻影条目）
        "PathAttribute", "Path",
        // Query 系列
        "QueryAttribute", "Query",
        "ArrayQueryAttribute", "ArrayQuery",
        "QueryMapAttribute", "QueryMap",
        "RawQueryStringAttribute", "RawQueryString",
        // Header
        "HeaderAttribute", "Header",
        // Body 系列
        "BodyAttribute", "Body",
        "FormContentAttribute", "FormContent",
        "MultipartFormAttribute", "MultipartForm",
        "UploadAttribute", "Upload",
        "FormAttribute", "Form",
        "FilePathAttribute", "FilePath",
        // Token
        "TokenAttribute", "Token"
    };

    // Resilience相关命名参数
    public const string RetryMaxRetriesProperty = "MaxRetries";
    public const string RetryDelayMillisecondsProperty = "DelayMilliseconds";
    public const string RetryUseExponentialBackoffProperty = "UseExponentialBackoff";
    public const string CircuitBreakerFailureThresholdProperty = "FailureThreshold";
    public const string CircuitBreakerBreakDurationSecondsProperty = "BreakDurationSeconds";
    public const string CircuitBreakerSamplingDurationSecondsProperty = "SamplingDurationSeconds";
    public const string CircuitBreakerMinimumThroughputProperty = "MinimumThroughput";
    public const string TimeoutMillisecondsProperty = "TimeoutMilliseconds";

    // Cache相关命名参数
    public const string CacheDurationSecondsProperty = "DurationSeconds";
    public const string CacheKeyTemplateProperty = "CacheKeyTemplate";
    public const string CacheVaryByUserProperty = "VaryByUser";
    public const string CacheUseSlidingExpirationProperty = "UseSlidingExpiration";

    // 默认值
    /// <summary>
    /// 未显式配置超时时的默认秒数。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 与 HttpClientApiAttribute.DefaultTimeoutSeconds 保持一致，由默认值一致性测试守护。
    /// </para>
    /// </remarks>
    public const int DefaultHttpClientTimeoutSeconds = 50;

    // 以下 3 个死常量已删除（全仓词边界检索确认「仅定义处命中」，属纯负债）：
    //   · BasePathAttributeNames —— 真实判定为硬编码（InterfaceImplementationGenerator.ExtractBasePath）
    //   · DefaultTokenManageInterface = "ITokenManage" —— 无消费且**值错误**（真实约定见 BaseClassValidator：「ITokenManager」）
    //   · DefaultWrapSuffix = "Wrap" —— 真实判定为硬编码（BaseClassValidator.IsGeneratedClass）
    public const string DefaultContentType = "application/json";
    public const string ImplementationNamespaceSuffix = "Internal";

    /// <summary>
    /// 文件下载默认缓冲区大小（字节）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 与运行库 DefaultHttpRequestExecutor 的下载默认值一致。
    /// </para>
    /// </remarks>
    public const int DefaultDownloadBufferSize = 81920;

    /// <summary>
    /// 文件下载缓冲区的支持上界（4 MiB）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 特性 setter 不会被 Roslyn 实例化，超大值只能在生成器侧夹取（HTTPCLIENT036）并由运行库二次夹取。
    /// </para>
    /// </remarks>
    public const int MaxSupportedDownloadBufferSize = 4 * 1024 * 1024;
}
