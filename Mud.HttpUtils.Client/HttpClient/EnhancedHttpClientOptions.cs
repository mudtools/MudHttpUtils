// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using System.Text.Json.Serialization;

namespace Mud.HttpUtils;

/// <summary>配置增强型 HTTP 客户端。</summary>
/// <remarks>
/// 含接口与委托类型属性，无法从配置绑定，仅供编程式配置；经配置注册时
/// <see cref="AllowCustomBaseUrls"/> 会被 <see cref="MudHttpClientOptions.AllowCustomBaseUrls"/> 覆盖。
/// </remarks>
public sealed class EnhancedHttpClientOptions : IEnhancedClientConfig
{
    /// <summary>
    /// 获取或设置日志记录器。
    /// </summary>
    /// <value>日志记录器实例,默认为 <c>null</c>。</value>
    public ILogger? Logger { get; set; }

    /// <summary>
    /// 获取或设置请求拦截器集合。
    /// </summary>
    /// <value>请求拦截器集合,默认为 <c>null</c>。</value>
    public IEnumerable<IHttpRequestInterceptor>? RequestInterceptors { get; set; }

    /// <summary>
    /// 获取或设置响应拦截器集合。
    /// </summary>
    /// <value>响应拦截器集合,默认为 <c>null</c>。</value>
    public IEnumerable<IHttpResponseInterceptor>? ResponseInterceptors { get; set; }

    /// <summary>
    /// 获取或设置敏感数据掩码器。
    /// </summary>
    /// <value>敏感数据掩码器实例,默认为 <c>null</c>。</value>
    public ISensitiveDataMasker? SensitiveDataMasker { get; set; }

    /// <summary>
    /// 获取或设置应用切换授权器。为 null 时不执行授权判定（仅存在性校验）。
    /// </summary>
    /// <remarks>
    /// 多租户场景下必须注册，否则外部传入的 appKey 可跨租户读取他人应用上下文。
    /// </remarks>
    public IAppAccessAuthorizer? AppAccessAuthorizer { get; set; }

    /// <summary>获取或设置 URL 校验器。</summary>
    /// <value>默认为 <c>null</c>，回落进程级静态门面 <see cref="UrlValidator"/>。</value>
    /// <remarks>
    /// 容器注册的 <see cref="IUrlValidator"/> 实现经 DI 路径回填到本属性，是替换默认校验策略的唯一入口。
    /// 自定义白名单或按租户隔离校验时应注册实现。
    /// </remarks>
    public IUrlValidator? UrlValidator { get; set; }

    /// <summary>
    /// 获取或设置是否允许自定义基础URL。
    /// </summary>
    /// <value>如果允许自定义基础URL则为 <c>true</c>;否则为 <c>false</c>。默认为 <c>false</c>。</value>
    /// <remarks>
    /// 启用此选项允许请求使用与 <see cref="HttpClient.BaseAddress"/> 不同的域名,
    /// 但可能带来安全风险(如SSRF攻击),请谨慎使用。
    /// </remarks>
    public bool AllowCustomBaseUrls { get; set; }

    /// <summary>
    /// 获取或设置请求体序列化模式。
    /// </summary>
    /// <value>默认为 <see cref="RequestBodySerializationMode.Default"/>（现有同步行为，向后兼容）。</value>
    /// <remarks>
    /// <para>
    /// 设置为 <see cref="RequestBodySerializationMode.Buffered"/> 或 <see cref="RequestBodySerializationMode.Streamed"/>
    /// 时，要求配置的 <see cref="IHttpContentSerializer"/> 实现 <see cref="ISynchronousContentSerializer"/>，
    /// 以启用 STJ 源生成 fast-path。
    /// </para>
    /// </remarks>
    public RequestBodySerializationMode RequestBodySerialization { get; set; } = RequestBodySerializationMode.Default;

    /// <summary>
    /// 获取或设置异常擦除器（在异常传播前清除敏感数据）。
    /// </summary>
    /// <value>默认为 <c>null</c>（不执行擦除）。</value>
    public IExceptionRedactor? ExceptionRedactor { get; set; }

    /// <summary>获取或设置错误响应体最大读取字符数。</summary>
    /// <value>默认为 <c>null</c>（按 10240 字符处理）；<c>0</c> 或负数表示不限制。</value>
    /// <remarks>
    /// 上限在读取阶段生效，响应不带 Content-Length 时同样不会超读；截断内容末尾带标记。
    /// 同时约束 <see cref="CaptureRequestContent"/> 捕获的请求体长度。
    /// </remarks>
    public int? MaxExceptionContentLength { get; set; }

    /// <summary>
    /// 获取或设置是否在发送前捕获请求体字符串（用于异常调试）。
    /// </summary>
    /// <value>默认为 <c>false</c>（不捕获）。</value>
    /// <remarks>
    /// 捕获的请求体长度受 <see cref="MaxExceptionContentLength"/> 约束（0/负数 = 不限制）。
    /// </remarks>
    public bool CaptureRequestContent { get; set; }

    /// <summary>
    /// 获取或设置 URL 解析模式。
    /// </summary>
    /// <value>默认为 <see cref="UrlResolutionMode.Default"/>（向后兼容）。</value>
    public UrlResolutionMode UrlResolution { get; set; } = UrlResolutionMode.Default;

    /// <summary>获取或设置成功响应体最大字节数。</summary>
    /// <value>默认为 <c>0</c>（不限制）。</value>
    /// <remarks>
    /// 设为正数后，响应体超限抛 <see cref="ApiRequestException"/>：按 Content-Length 预判并在读取过程中校验，不缓冲超限内容。
    /// 大文件下载请用流式落盘接口，不受本守卫约束。
    /// </remarks>
    public long MaxSuccessResponseBytes { get; set; }

#if NET6_0_OR_GREATER
    /// <summary>获取或设置 HTTP 版本。</summary>
    /// <value>默认为 <c>null</c>，不干预请求版本（构造默认 1.1）。</value>
    /// <remarks>
    /// 本库自建请求并调用 SendAsync，<see cref="HttpClient.DefaultRequestVersion"/> 不生效；
    /// 需要 HTTP/2 或 HTTP/3 时须经本属性显式配置。
    /// </remarks>
    public Version? HttpVersion { get; set; }

    /// <summary>
    /// 获取或设置 HTTP 版本策略。
    /// </summary>
    /// <value>默认为 <c>null</c>（不干预，保持 <see cref="System.Net.Http.HttpRequestMessage"/> 的构造默认值 <c>RequestVersionOrLower</c>）。</value>
    /// <remarks>语义与 <see cref="HttpVersion"/> 一致，见其备注。</remarks>
    public System.Net.Http.HttpVersionPolicy? HttpVersionPolicy { get; set; }
#endif

    /// <summary>
    /// 获取或设置写入 <see cref="System.Net.Http.HttpRequestMessage"/> 的键值对预设。
    /// </summary>
    /// <value>默认为 <c>null</c>（不预设）。</value>
    /// <remarks>
    /// 在构建请求时将这些键值对写入 <c>HttpRequestMessage.Options</c>（net6+）或 <c>HttpRequestMessage.Properties</c>（netstandard2.0）。
    /// </remarks>
    public Dictionary<string, object?>? HttpRequestMessageOptions { get; set; }

#if NET8_0_OR_GREATER
    /// <summary>获取或设置 Native AOT 用的 JSON 类型解析器。</summary>
    /// <value>默认为 <c>null</c>；注入后内置 JSON 方法使用源生成元数据。</value>
    /// <remarks>
    /// 与 DI 注入的 <see cref="Microsoft.Extensions.Options.IOptions{T}"/> 二选一即可；
    /// 两者皆无则退回反射，此时不具备 AOT 与裁剪安全性。
    /// </remarks>
    public System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? JsonTypeInfoResolver { get; set; }
#endif

    /// <summary>获取或设置 JSON 编码器。</summary>
    /// <value>默认为 <c>null</c>，沿用 STJ 默认转义。</value>
    /// <remarks>
    /// 需要非 ASCII 原样传输时设为 <see cref="System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping"/>；
    /// 本属性优先于 DI 注入的全局编码器，且只影响当前客户端。
    /// </remarks>
    public System.Text.Encodings.Web.JavaScriptEncoder? JsonEncoder { get; set; }

    /// <summary>创建含接口属性的浅拷贝。</summary>
    /// <returns>新的选项实例；集合与接口属性与原实例共享引用。</returns>
    /// <remarks>供消费方复用既有配置；DI 路径使用的内部克隆会跳过由 DI 解析覆盖的属性，两者勿混用。</remarks>
    public EnhancedHttpClientOptions Clone() => new()
    {
        // DI 解析面（Cloner 刻意不拷贝，本方法必须拷贝）
        Logger = Logger,
        RequestInterceptors = RequestInterceptors,
        ResponseInterceptors = ResponseInterceptors,
        SensitiveDataMasker = SensitiveDataMasker,
        AppAccessAuthorizer = AppAccessAuthorizer,
        UrlValidator = UrlValidator,
        // 运行期配置面
        AllowCustomBaseUrls = AllowCustomBaseUrls,
        RequestBodySerialization = RequestBodySerialization,
        ExceptionRedactor = ExceptionRedactor,
        MaxExceptionContentLength = MaxExceptionContentLength,
        CaptureRequestContent = CaptureRequestContent,
        UrlResolution = UrlResolution,
        MaxSuccessResponseBytes = MaxSuccessResponseBytes,
        HttpRequestMessageOptions = HttpRequestMessageOptions,
#if NET6_0_OR_GREATER
        HttpVersion = HttpVersion,
        HttpVersionPolicy = HttpVersionPolicy,
#endif
#if NET8_0_OR_GREATER
        JsonTypeInfoResolver = JsonTypeInfoResolver,
#endif
        JsonEncoder = JsonEncoder,
    };
}
