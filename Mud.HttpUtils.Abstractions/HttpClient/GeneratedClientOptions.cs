// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 配置源生成 API 客户端的无 DI 工厂选项。
/// </summary>
/// <remarks>
/// 供 <see cref="RestService.ForGenerated{T}(HttpClient, GeneratedClientOptions?)"/> 使用。属性均为可选，但默认模式接口要求 <see cref="AppContext"/> 非 null，否则工厂委托抛 <see cref="InvalidOperationException"/>。无 DI 路径不产生日志、不执行请求/响应拦截；AOT 场景须经 <see cref="ContentSerializer"/> 提供源生成 JSON 元数据。
/// </remarks>
public sealed class GeneratedClientOptions : IEnhancedClientConfig
{
    /// <summary>
    /// 获取或设置 HTTP 内容序列化器。
    /// </summary>
    /// <value>HTTP 内容序列化器实例。为 null 时使用 <c>SystemTextJsonContentSerializer</c> 默认实例。</value>
    /// <remarks>
    /// AOT 场景下应提供含 <c>TypeInfoResolver</c> 的序列化器实例，确保 JSON 源生成元数据可用。
    /// </remarks>
    public IHttpContentSerializer? ContentSerializer { get; set; }

    /// <summary>
    /// 获取或设置请求拦截器。
    /// </summary>
    /// <remarks>
    /// 无 DI 路径不启用拦截器；需要拦截时请改用 DI 路径注册 <see cref="IHttpRequestInterceptor"/>。
    /// </remarks>
    public IHttpRequestInterceptor? RequestInterceptor { get; set; }

    /// <summary>
    /// 获取或设置响应拦截器。
    /// </summary>
    /// <remarks>
    /// 无 DI 路径不启用拦截器，语义同 <see cref="RequestInterceptor"/>。
    /// </remarks>
    public IHttpResponseInterceptor? ResponseInterceptor { get; set; }

    /// <summary>
    /// 获取或设置 HTTP 响应缓存提供器。
    /// </summary>
    public IHttpResponseCache? CacheProvider { get; set; }

    /// <summary>
    /// 获取或设置弹性策略解析器。
    /// </summary>
    public IResiliencePolicyResolver? ResilienceResolver { get; set; }

    /// <summary>
    /// 获取或设置应用级弹性策略解析器（按应用键维度提供弹性策略隔离）。
    /// </summary>
    /// <value>默认为 <c>null</c>（不启用应用级弹性隔离，仅使用 <see cref="ResilienceResolver"/>）。</value>
    /// <remarks>
    /// 为 null 时仅使用 <see cref="ResilienceResolver"/>；非 null 时按应用键隔离弹性策略。
    /// </remarks>
    public IAppResiliencePolicyResolver? AppResilienceResolver { get; set; }

    /// <summary>
    /// 获取或设置敏感数据掩码器。
    /// </summary>
    /// <remarks>
    /// 已接线至 <c>DefaultHttpRequestExecutor</c>（错误响应日志脱敏）。
    /// </remarks>
    public ISensitiveDataMasker? SensitiveDataMasker { get; set; }

    /// <summary>
    /// 获取或设置应用切换授权器。为 null 时不执行授权判定（仅存在性校验）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="SensitiveDataMasker"/> 同为"可选服务从容器或选项注入"的能力。
    /// 仅对声明了应用切换能力的生成模式（默认模式 / TokenManage 模式）生效。
    /// </remarks>
    public IAppAccessAuthorizer? AppAccessAuthorizer { get; set; }

    /// <summary>
    /// 获取或设置应用上下文实例。
    /// </summary>
    /// <value>应用上下文实例。默认模式下为必需（为 null 时工厂委托抛出异常），因为 <see cref="IMudAppContext"/> 没有通用默认实现。</value>
    /// <remarks>
    /// <para>
    /// 仅用于源生成的默认模式接口（未声明 <c>TokenManager</c> 或 <c>HttpClient</c> 包装类型）。
    /// 消费方需自行构造 <see cref="IMudAppContext"/> 实现并赋值。
    /// </para>
    /// <para>
    /// HttpClient / TokenManager 模式接口不通过 ModuleInitializer 注册，此属性对它们无意义。
    /// </para>
    /// </remarks>
    public IMudAppContext? AppContext { get; set; }

    /// <summary>
    /// 获取或设置应用上下文持有器。
    /// </summary>
    /// <value>应用上下文持有器实例。为 null 时工厂委托创建默认 <c>AsyncLocalAppContextSwitcher</c> 实例。</value>
    /// <remarks>
    /// 仅用于源生成的默认模式接口。为 null 时由工厂委托内部创建 <c>AsyncLocalAppContextSwitcher</c>（位于 <c>Mud.HttpUtils.Client</c>）。
    /// </remarks>
    public IAppContextHolder? AppContextHolder { get; set; }

    /// <summary>
    /// 获取或设置应用管理器（承载全部应用上下文注册表，支撑 UseApp / BeginScope 等应用切换能力）。
    /// </summary>
    /// <value>默认为 <c>null</c>（不启用应用切换能力）。</value>
    /// <remarks>
    /// 为 null 时不启用应用切换能力。
    /// </remarks>
    public IAppManager<IMudAppContext>? AppManager { get; set; }

    /// <summary>
    /// 获取或设置异常擦除器（在异常传播前清除敏感数据）。
    /// </summary>
    /// <value>默认为 <c>null</c>（不执行擦除）。</value>
    public IExceptionRedactor? ExceptionRedactor { get; set; }

    /// <summary>
    /// 获取或设置错误响应体最大读取字符数（防止恶意/超大错误响应导致 OOM）。
    /// </summary>
    /// <value>默认为 <c>null</c>（使用默认上限 <c>10240</c> 字符；设为 <c>0</c> 或负数表示不限制）。</value>
    public int? MaxExceptionContentLength { get; set; }

    /// <summary>
    /// 获取或设置成功响应体的最大字节数守卫（<c>0</c> = 不限制）。
    /// </summary>
    /// <value>默认为 <c>0</c>（不限制）。</value>
    /// <remarks>
    /// 超限时抛 <see cref="ApiRequestException"/>；大文件下载请用流式接口，不受此守卫约束。
    /// </remarks>
    public long MaxSuccessResponseBytes { get; set; }

    /// <summary>
    /// 获取或设置是否在发送前捕获请求体字符串（用于异常调试）。
    /// </summary>
    /// <value>默认为 <c>false</c>（不捕获）。</value>
    public bool CaptureRequestContent { get; set; }

    /// <summary>
    /// 获取或设置实例级"仅生成模式"覆盖（仅影响异常消息的措辞，见备注）。
    /// </summary>
    /// <value>
    /// <c>null</c>（默认）= 生效值取全局 <see cref="RestService.GeneratedOnlyMode"/>；
    /// <c>true</c> = 生效值恒为「仅生成模式」；
    /// <c>false</c> = 生效值恒为「非仅生成模式」。
    /// </value>
    /// <remarks>
    /// 只影响工厂委托未注册时的失败消息措辞，不影响成功路径：注册后三种取值都直接返回实现实例。
    /// </remarks>
    public bool? GeneratedOnlyMode { get; set; }

#if NET6_0_OR_GREATER
    /// <summary>
    /// 获取或设置 HTTP 版本（应用到生成的请求消息）。
    /// </summary>
    /// <value>默认为 <c>null</c>（使用 HttpClient 默认版本）。</value>
    public Version? HttpVersion { get; set; }

    /// <summary>
    /// 获取或设置 HTTP 版本策略。
    /// </summary>
    /// <value>默认为 <c>null</c>（使用 HttpClient 默认策略）。</value>
    public System.Net.Http.HttpVersionPolicy? HttpVersionPolicy { get; set; }
#endif

    /// <summary>
    /// 获取或设置写入 <see cref="System.Net.Http.HttpRequestMessage"/> 的键值对预设。
    /// </summary>
    /// <value>默认为 <c>null</c>（不预设）。</value>
    public Dictionary<string, object?>? HttpRequestMessageOptions { get; set; }

#if NET8_0_OR_GREATER
    /// <summary>
    /// 获取或设置 Native AOT 下的 JSON 类型解析器。
    /// </summary>
    /// <value>默认为 <c>null</c>（不生效）。</value>
    /// <remarks>
    /// 无 DI 路径不读取本属性；JSON 元数据由 <see cref="ContentSerializer"/> 携带的解析器决定，仅设置本属性不产生效果。
    /// </remarks>
    public System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? JsonTypeInfoResolver { get; set; }
#endif
}
