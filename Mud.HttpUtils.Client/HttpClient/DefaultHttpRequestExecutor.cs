// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mud.HttpUtils.Helpers;
using Mud.HttpUtils.Observability;
using System.Text.Json;
using System.Xml.Serialization;

namespace Mud.HttpUtils;

/// <summary>执行 HTTP 请求并处理响应。</summary>
/// <remarks>
/// 无状态实现：客户端实例逐次由方法参数传入，可安全单例注册，多应用场景下无竞态。
/// net6.0+ 另有 httpVersion 与 httpVersionPolicy 可选参数，为 null 时沿用 HttpClient 默认值。
/// </remarks>
/// <param name="logger">日志记录器。</param>
/// <param name="cacheProvider">响应缓存提供器，可选。</param>
/// <param name="resilienceResolver">全局弹性策略解析器，可选。</param>
/// <param name="appResilienceResolver">按应用解析弹性策略，可选，优先于全局解析器。</param>
/// <param name="appContextHolder">应用上下文持有器，可选。</param>
/// <param name="appManager">应用管理器，可选，用于解析默认应用。</param>
/// <param name="contentSerializer">内容序列化器，可选，默认使用 <see cref="SystemTextJsonContentSerializer"/>。</param>
/// <param name="exceptionRedactor">异常擦除器，可选，为 null 时不擦除。</param>
/// <param name="maxExceptionContentLength">错误响应体最大读取字符数，为 null 时按 10240 处理；<c>0</c> 或负数表示不限制。</param>
/// <param name="captureRequestContent">是否在发送前捕获请求体，可选。</param>
/// <param name="maxSuccessResponseBytes">成功响应体最大字节数，<c>0</c> 表示不限制。</param>
/// <param name="sensitiveDataMasker">日志脱敏掩码器，可选。</param>
/// <param name="httpRequestMessageOptions">请求消息选项预设，可选。</param>
#pragma warning disable CS1573 // net6.0+ 专属参数 httpVersion / httpVersionPolicy 的说明见 <remarks>，无法逐 TFM 出具 <param> 标记
public class DefaultHttpRequestExecutor(
 ILogger<DefaultHttpRequestExecutor> logger,
 IHttpResponseCache? cacheProvider = null,
 IResiliencePolicyResolver? resilienceResolver = null,
 IAppResiliencePolicyResolver? appResilienceResolver = null,
 IAppContextHolder? appContextHolder = null,
 IAppManager<IMudAppContext>? appManager = null,
 IHttpContentSerializer? contentSerializer = null,
// Phase 2 运行时消费参数
 IExceptionRedactor? exceptionRedactor = null,
 int? maxExceptionContentLength = null,
 bool captureRequestContent = false,
// N-2：成功响应体最大字节数（0 = 不限制），与 EnhancedHttpClientOptions.MaxSuccessResponseBytes 同源
 long maxSuccessResponseBytes = 0,
// M2-#18：日志脱敏掩码器（与 EnhancedHttpClient.SanitizeContent 同一回退链）
 ISensitiveDataMasker? sensitiveDataMasker = null,
// Phase 3 运行时消费参数
#if NET6_0_OR_GREATER
 Version? httpVersion = null,
 System.Net.Http.HttpVersionPolicy? httpVersionPolicy = null,
#endif
 Dictionary<string, object?>? httpRequestMessageOptions = null) : IHttpRequestExecutor
{
#pragma warning restore CS1573 // net6.0+ 专属参数 httpVersion / httpVersionPolicy 的说明见 <remarks>
    private readonly IHttpResponseCache? _cacheProvider = cacheProvider;
    private readonly IResiliencePolicyResolver? _resilienceResolver = resilienceResolver;
    private readonly IAppResiliencePolicyResolver? _appResilienceResolver = appResilienceResolver;
    private readonly IAppContextHolder? _appContextHolder = appContextHolder;
    private readonly IAppManager<IMudAppContext>? _appManager = appManager;
    private readonly ILogger _logger = logger ?? NullLogger<DefaultHttpRequestExecutor>.Instance;
    private readonly IHttpContentSerializer _contentSerializer = contentSerializer ?? HttpContentSerializerFactory.CreateDefault();
    // Phase 2 字段
    private readonly IExceptionRedactor? _exceptionRedactor = exceptionRedactor;
    // N-1：统一默认值（10240），与 EnhancedHttpClient 路径一致；<= 0 表示不限制
    private readonly int _maxExceptionContentLength =
    maxExceptionContentLength ?? HttpExecutionConstants.DefaultMaxExceptionContentLength;
    private readonly bool _captureRequestContent = captureRequestContent;
    // 成功响应体守卫（0 = 不限制）
    private readonly long _maxSuccessResponseBytes = maxSuccessResponseBytes;
    // M2-#18：日志脱敏掩码器（与 EnhancedHttpClient 同一回退链 MessageSanitizer）
    private readonly ISensitiveDataMasker? _sensitiveDataMasker = sensitiveDataMasker;
    // AM2-05：缺少应用上下文告警的一次性闸门（实例级 ⇒ 每宿主一次）
    private int _warnedMissingContext;
#if NET6_0_OR_GREATER
    private readonly Version? _httpVersion = httpVersion;
    private readonly System.Net.Http.HttpVersionPolicy? _httpVersionPolicy = httpVersionPolicy;
#endif
    private readonly Dictionary<string, object?>? _httpRequestMessageOptions = httpRequestMessageOptions;

    /// <summary>解析当前请求的应用键。</summary>
    /// <param name="request">当前请求；为 <c>null</c> 时跳过请求属性这一级。</param>
    /// <returns>应用键；三级都不可得时返回 <c>null</c>。</returns>
    /// <remarks>
    /// 优先级为请求属性、环境上下文、默认应用。请求属性由生成代码在方法入口写入，
    /// 保证方法入口与执行期使用同一应用维度；本方法是唯一解析点，每请求最多解析一次默认应用。
    /// </remarks>
    private string? ResolveRequestAppKey(HttpRequestMessage? request)
    {
        if (request is not null && TryReadAppKeyFromRequest(request, out var stamped))
            return stamped;

        var currentAppKey = _appContextHolder?.Current?.AppKey;
        if (!string.IsNullOrEmpty(currentAppKey))
            return currentAppKey;

        return TryGetDefaultAppKey();
    }

    /// <summary>读取生成代码写入请求属性的应用维度键。</summary>
    private static bool TryReadAppKeyFromRequest(HttpRequestMessage request, out string? appKey)
    {
#if NETSTANDARD2_0
        if (request.Properties.TryGetValue(HttpExecutionConstants.AppKeyPropertyKey, out var raw)
            && raw is string text && text.Length > 0)
        {
            appKey = text;
            return true;
        }
#else
        if (request.Options.TryGetValue(
                new HttpRequestOptionsKey<string>(HttpExecutionConstants.AppKeyPropertyKey), out var text)
            && !string.IsNullOrEmpty(text))
        {
            appKey = text;
            return true;
        }
#endif
        appKey = null;
        return false;
    }

    /// <summary>取注册表的默认应用键。</summary>
    /// <remarks>
    /// 默认应用键非空时异常一律上抛，不做静默降级；键为空时仅捕获"注册表中无可用应用"并每实例告警一次。
    /// </remarks>
    private string? TryGetDefaultAppKey()
    {
        if (_appManager is null)
            return null;

        if (!string.IsNullOrEmpty(_appManager.DefaultAppKey))
        {
            // 键非空：可能物化懒加载默认应用 —— 任何异常都必须上抛（不得静默降级）。
            return _appManager.GetDefaultApp().AppKey;
        }

        try
        {
            return _appManager.GetDefaultApp().AppKey;
        }
        catch (InvalidOperationException)
        {
            WarnMissingContextOnce();
            return null;
        }
    }

    /// <summary>告警请求缺少应用上下文，每实例仅一次。</summary>
    /// <remarks>用实例字段而非静态字段：本类型以单例注册，实例闸门即每宿主一次，测试与多容器之间互不影响。</remarks>
    private void WarnMissingContextOnce()
    {
        if (Interlocked.Exchange(ref _warnedMissingContext, 1) != 0)
            return;

        _logger.LogWarning(
            "请求缺少应用上下文且未配置默认应用：per-app 弹性策略与响应缓存的应用维度已退化为全局维度，"
            + "多租户宿主存在跨应用串用策略/缓存的风险。请在请求入口调用 UseAppScope(appKey)，"
            + "或确保注册表存在默认应用。");
    }

    /// <summary>解析请求应使用的弹性策略解析器。</summary>
    /// <param name="request">当前请求，用于读取方法入口写入的应用键。</param>
    /// <remarks>存在应用键且已注册按应用解析器时优先使用，否则回退全局解析器。</remarks>
    private IResiliencePolicyResolver? ResolveEffectiveResilienceResolver(HttpRequestMessage? request)
    {
        if (_appResilienceResolver != null)
        {
            var currentAppKey = ResolveRequestAppKey(request);
            if (!string.IsNullOrEmpty(currentAppKey))
            {
                var perAppResolver = _appResilienceResolver.ResolveResolver(currentAppKey!);
                if (perAppResolver != null)
                    return perAppResolver;
            }
        }

        return _resilienceResolver;
    }

    /// <summary>解析缓存键的应用维度前缀。</summary>
    /// <remarks>
    /// 缓存为进程级单例，键必须携带应用维度，否则切换应用后同名同参请求会跨应用串缓存。
    /// 取键口径与弹性策略解析一致，应用键为空时回退 <c>default</c>。
    /// </remarks>
    private string ResolveCurrentCacheScopeKey(HttpRequestMessage? request)
    {
        var currentAppKey = ResolveRequestAppKey(request);
        return string.IsNullOrEmpty(currentAppKey) ? "default" : currentAppKey!;
    }

    /// <summary>解析缓存键的作用域前缀。</summary>
    /// <param name="httpClient">本次请求实际执行的客户端实例，可为 null。</param>
    /// <param name="request">当前请求，用于解析应用键。</param>
    /// <returns>应用键；客户端实现了 <see cref="IHttpClientIdentity"/> 且名称非空时拼接客户端名。</returns>
    /// <remarks>
    /// 缓存为进程级单例，同名同参请求在不同客户端之间必须分键。客户端同名且仅凭据不同时仍共键，
    /// 此类场景应改用带应用维度隔离的模式或自定义缓存。
    /// </remarks>
    private string ResolveCacheScopePrefix(IBaseHttpClient? httpClient, HttpRequestMessage? request)
    {
        var appKey = ResolveCurrentCacheScopeKey(request);
        var clientName = (httpClient as IHttpClientIdentity)?.ClientName;
        return string.IsNullOrEmpty(clientName) ? appKey : appKey + "\u001F" + clientName;
    }

    /// <inheritdoc/>
    // XML 响应路径在 Native AOT 下不可达：AOT007（编译期）拒绝 XML 方法，ConstructorGenerator 在
    // AOT 上下文中将 XmlSerializer 字段改为抛 PlatformNotSupportedException 的属性。故此处压制 IL2026 是安全的。
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "XML 响应反序列化在 AOT 下不可达（AOT007 编译期拒绝 + ConstructorGenerator 运行期守卫）。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050",
    Justification = "同上：XmlSerializer 反序列化在 Native AOT 下不可达。")]
    public async Task<TResult?> SendAndDeserializeAsync<TResult>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ResponseDescriptor descriptor,
    object? jsonSerializerOptions,
    CancellationToken cancellationToken = default)
    {
        var encryptableClient = httpClient as IEncryptableHttpClient;

        // Phase 2 (T2.3)：发送前捕获请求体（启用时）
        string? capturedRequestContent = _captureRequestContent
        ? await CaptureRequestContentAsync(request, cancellationToken).ConfigureAwait(false)
        : null;

        // Phase 3 (T3.4/T3.5)：应用 HttpVersion 与请求消息选项
        ApplyRequestConfig(request);

        // 1. 发送请求
        using var response = await httpClient.SendRawAsync(request, cancellationToken).ConfigureAwait(false);

        // 2. 错误处理（非 AllowAnyStatusCode 模式）
        if (!descriptor.AllowAnyStatusCode && !response.IsSuccessStatusCode)
        {
            var errorContent = await ReadErrorContentLimitedAsync(response, cancellationToken).ConfigureAwait(false);
            // M2-#18：日志路径统一脱敏（URL 走 SensitiveUrlRedactor，内容走 masker 回退 MessageSanitizer）
            _logger.LogError("HTTP 请求失败: 状态码={StatusCode}, URI={RequestUri}, 响应内容={ErrorContent}",
            (int)response.StatusCode,
            Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()),
            MessageSanitizer.SanitizeWith(_sensitiveDataMasker, errorContent, 500));
            throw CreateApiException(response.StatusCode, errorContent, request.RequestUri?.ToString(), capturedRequestContent);
        }

        // 3. void 返回类型
        if (descriptor.IsVoidReturn)
            return default;

        // 4. 读取响应内容（成功响应体守卫）
        var rawContent = await ReadContentAsync(
        response, Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()), cancellationToken)
        .ConfigureAwait(false);

        // 5. string 返回类型特殊处理（不经过 JSON 反序列化）
        if (typeof(TResult) == typeof(string))
        {
            if (descriptor.EnableDecrypt && encryptableClient != null)
                rawContent = encryptableClient.DecryptContent(rawContent);
            return (TResult)(object)rawContent;
        }

        // 6. 解密（在反序列化之前解密原始内容）
        if (descriptor.EnableDecrypt && encryptableClient != null)
            rawContent = encryptableClient.DecryptContent(rawContent);

        // 7. 反序列化
        var isXml = IsXmlContentType(descriptor.ResponseContentType);
        TResult? result;

        if (isXml && descriptor.XmlSerializer is XmlSerializer xmlSerializer)
        {
            // chunked 空响应体（读为空串）返回 default，与 JSON 路径语义一致
            if (string.IsNullOrEmpty(rawContent))
                return default;
            try
            {
                using var reader = new StringReader(rawContent);
                result = xmlSerializer.Deserialize(reader) is TResult typed ? typed : default;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.Xml.XmlException)
            {
                throw CreateApiException(response.StatusCode,
                "Failed to deserialize XML response: " + ex.Message + ". Raw content: "
                + LimitedContentReader.TruncateForDiagnostics(rawContent, _maxExceptionContentLength),
                request.RequestUri?.ToString(), capturedRequestContent);
            }
        }
        else
        {
            try
            {
                // M3-#23：object? 直接透传给序列化器（由 SystemTextJsonContentSerializer 自行分派
                // JsonSerializerOptions / JsonTypeInfo<T>），删除 as 窄化 —— 否则 JsonTypeInfo 快路径不可达
                result = _contentSerializer.Deserialize<TResult>(rawContent, jsonSerializerOptions);
            }
            catch (JsonException ex)
            {
                throw CreateApiException(response.StatusCode,
                "Failed to deserialize JSON response: " + ex.Message + ". Raw content: "
                + LimitedContentReader.TruncateForDiagnostics(rawContent, _maxExceptionContentLength),
                request.RequestUri?.ToString(), capturedRequestContent);
            }
        }

        return result;
    }

    /// <inheritdoc/>
    // 同 SendAndDeserializeAsync：XML 路径在 AOT 下不可达，压制 IL2026 是安全的。
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "XML 响应反序列化在 AOT 下不可达（AOT007 编译期拒绝 + ConstructorGenerator 运行期守卫）。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050",
    Justification = "同上：XmlSerializer 反序列化在 Native AOT 下不可达。")]
    public async Task<Response<TInner>> SendAsResponseAsync<TInner>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ResponseDescriptor descriptor,
    object? jsonSerializerOptions,
    CancellationToken cancellationToken = default)
    {
        var encryptableClient = httpClient as IEncryptableHttpClient;

        using var response = await httpClient.SendRawAsync(request, cancellationToken).ConfigureAwait(false);
        var statusCode = response.StatusCode;
        var responseHeaders = response.Headers.ToDictionary(h => h.Key, h => h.Value.ToList());

        var isSuccess = (int)statusCode >= 200 && (int)statusCode <= 299;

        // 读取路径按状态码分流 —— 2xx 维持成功体守卫语义（SuccessResponseGuardStream），
        // 非 2xx 改走 ReadErrorContentLimitedAsync（受 MaxExceptionContentLength 三态约束）。
        // 原实现无条件 ReadContentAsync：在 maxSuccessResponseBytes=0（不限长）时错误体可被无限读取，
        // 且与 SendAndDeserializeAsync / SendAsync 的错误体限量口径不一致。
        var rawContent = isSuccess
        ? await ReadContentAsync(
        response, Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()), cancellationToken)
        .ConfigureAwait(false)
        : await ReadErrorContentLimitedAsync(response, cancellationToken).ConfigureAwait(false);

        if (isSuccess)
        {
            // void 内部类型（Response<void> 实际不可声明，此分支为防御性代码）
            if (typeof(TInner) == typeof(void))
                return new Response<TInner>(statusCode, default, rawContent, responseHeaders);

            // string 类型特殊处理
            if (typeof(TInner) == typeof(string))
            {
                var strContent = rawContent;
                if (descriptor.EnableDecrypt && encryptableClient != null)
                    strContent = encryptableClient.DecryptContent(strContent);
                return new Response<TInner>(statusCode, (TInner)(object)strContent, rawContent, responseHeaders);
            }

            // 解密（在反序列化之前解密原始内容）
            if (descriptor.EnableDecrypt && encryptableClient != null)
                rawContent = encryptableClient.DecryptContent(rawContent);

            // 反序列化
            TInner? content;
            try
            {
                var isXml = IsXmlContentType(descriptor.ResponseContentType);
                if (isXml && descriptor.XmlSerializer is XmlSerializer xmlSerializer)
                {
                    // chunked 空响应体（读为空串）返回 default，与 JSON 路径语义一致
                    if (string.IsNullOrEmpty(rawContent))
                    {
                        content = default;
                    }
                    else
                    {
                        using var reader = new StringReader(rawContent);
                        content = xmlSerializer.Deserialize(reader) is TInner typed ? typed : default;
                    }
                }
                else
                {
                    // M3-#23：object? 直接透传（同上，保留 JsonTypeInfo<T> 快路径可达性）
                    content = _contentSerializer.Deserialize<TInner>(rawContent, jsonSerializerOptions);
                }
            }
            catch (Exception ex) when (ex is JsonException
            or InvalidOperationException or System.Xml.XmlException)
            {
                var deserializerName = IsXmlContentType(descriptor.ResponseContentType)
                ? "XML" : "JSON";
                return new Response<TInner>(statusCode,
                $"Failed to deserialize {deserializerName} response: " + ex.Message + ". Raw content: "
                + LimitedContentReader.TruncateForDiagnostics(rawContent, _maxExceptionContentLength),
                responseHeaders);
            }

            return new Response<TInner>(statusCode, content, rawContent, responseHeaders);
        }
        else
        {
            return new Response<TInner>(statusCode, rawContent, responseHeaders);
        }
    }

    /// <inheritdoc/>
    public async Task SendAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ResponseDescriptor descriptor,
    CancellationToken cancellationToken = default)
    {
        // Phase 2 (T2.3)：发送前捕获请求体（启用时）
        string? capturedRequestContent = _captureRequestContent
        ? await CaptureRequestContentAsync(request, cancellationToken).ConfigureAwait(false)
        : null;

        // Phase 3 (T3.4/T3.5)：应用 HttpVersion 与请求消息选项
        ApplyRequestConfig(request);

        using var response = await httpClient.SendRawAsync(request, cancellationToken).ConfigureAwait(false);

        if (!descriptor.AllowAnyStatusCode && !response.IsSuccessStatusCode)
        {
            var errorContent = await ReadErrorContentLimitedAsync(response, cancellationToken).ConfigureAwait(false);
            // M2-#18：日志路径统一脱敏
            _logger.LogError("HTTP 请求失败: 状态码={StatusCode}, URI={RequestUri}, 响应内容={ErrorContent}",
            (int)response.StatusCode,
            Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()),
            MessageSanitizer.SanitizeWith(_sensitiveDataMasker, errorContent, 500));
            throw CreateApiException(response.StatusCode, errorContent, request.RequestUri?.ToString(), capturedRequestContent);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 与 <see cref="SendAndDeserializeAsync{TResult}"/> 保持一致的错误处理语义：
    /// 使用 <see cref="IBaseHttpClient.SendRawAsync"/> 发送请求（绕过底层 EnsureSuccessStatusCode），
    /// 然后基于 <paramref name="descriptor"/> 决定是否对非 2xx 状态码抛出 <see cref="ApiException"/>。
    /// 当 <paramref name="descriptor"/> 为 null 时，默认检查状态码（等价于 AllowAnyStatusCode=false）。
    /// </remarks>
    public async Task<byte[]?> DownloadAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ResponseDescriptor? descriptor = null,
    CancellationToken cancellationToken = default)
    {
        // Phase 2 (T2.3)：发送前捕获请求体（启用时）
        string? capturedRequestContent = _captureRequestContent
        ? await CaptureRequestContentAsync(request, cancellationToken).ConfigureAwait(false)
        : null;

        // Phase 3 (T3.4/T3.5)：应用 HttpVersion 与请求消息选项
        ApplyRequestConfig(request);

        using var response = await httpClient.SendRawAsync(request, cancellationToken).ConfigureAwait(false);

        // 错误处理：descriptor 为 null 时默认检查状态码，与普通方法语义一致
        var allowAnyStatusCode = descriptor?.AllowAnyStatusCode ?? false;
        if (!allowAnyStatusCode && !response.IsSuccessStatusCode)
        {
            var errorContent = await ReadErrorContentLimitedAsync(response, cancellationToken).ConfigureAwait(false);
            // M2-#18：日志路径统一脱敏
            _logger.LogError("HTTP 下载请求失败: 状态码={StatusCode}, URI={RequestUri}, 响应内容={ErrorContent}",
            (int)response.StatusCode,
            Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()),
            MessageSanitizer.SanitizeWith(_sensitiveDataMasker, errorContent, 500));
            throw CreateApiException(response.StatusCode, errorContent, request.RequestUri?.ToString(), capturedRequestContent);
        }

        // 下载阶段可观测性：测量响应体读取耗时与字节数（HTTP 请求层已由 SendRawAsync 采集）
        var clientName = MudHttpObservability.GetClientName(request);
        MudHttpObservability.RecordDownloadStarted(request, clientName);
        var sw = ValueStopwatch.StartNew();

        try
        {
            // 成功响应体守卫 —— Content-Length 预判 + 读取阶段守卫流（与 ReadContentAsync /
            // EnhancedHttpClient.DownloadFileAsync 语义一致），超限抛 ApiRequestException 防 OOM
            if (_maxSuccessResponseBytes > 0)
            {
                var contentLength = response.Content.Headers.ContentLength;
                if (contentLength > _maxSuccessResponseBytes)
                {
                    throw new ApiRequestException(
                    $"成功响应体大小 {contentLength.Value} 字节超过限制 {_maxSuccessResponseBytes} 字节",
                    requestUri: Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()));
                }

#if NET6_0_OR_GREATER
                var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
 var contentStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
                using var guardedContent = new StreamContent(
                new Helpers.SuccessResponseGuardStream(contentStream, _maxSuccessResponseBytes,
                Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString())));
                if (response.Content.Headers.ContentType != null)
                    guardedContent.Headers.ContentType = response.Content.Headers.ContentType;
#if NET6_0_OR_GREATER
                var bytes = await guardedContent.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
#else
 var bytes = await guardedContent.ReadAsByteArrayAsync().ConfigureAwait(false);
#endif
                var elapsed = sw.GetElapsedTime().TotalMilliseconds;
                MudHttpObservability.RecordDownloadCompleted(request, clientName, bytes?.Length ?? 0, elapsed);
                return bytes;
            }

#if NET6_0_OR_GREATER
            var unguardedBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
#else
 var unguardedBytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
#endif
            var elapsedMs2 = sw.GetElapsedTime().TotalMilliseconds;
            MudHttpObservability.RecordDownloadCompleted(request, clientName, unguardedBytes?.Length ?? 0, elapsedMs2);
            return unguardedBytes;
        }
        catch (Exception ex)
        {
            var elapsedMs = sw.GetElapsedTime().TotalMilliseconds;
            MudHttpObservability.RecordDownloadFailed(request, clientName, elapsedMs, ex, cancellationToken);
            throw;
        }
    }

    /// <inheritdoc/>
    public Task DownloadLargeAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    string filePath,
    bool overwrite = true,
    int bufferSize = 81920,
    ResponseDescriptor? descriptor = null,
    IProgress<long>? progress = null,
    CancellationToken cancellationToken = default)
    => DownloadLargeCoreAsync(request, httpClient, filePath, overwrite, bufferSize, descriptor, progress, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// F-1（M4）：文件下载方法级弹性编排版。Cache 对文件下载语义不适用（HTTPCLIENT030 已阻止
    /// <c>[Cache]</c> 与文件下载组合），故此处仅应用弹性策略（Retry/CircuitBreaker/Timeout），
    /// 编排口径与 <see cref="ExecuteAsync(HttpRequestMessage, IBaseHttpClient, ExecutionDescriptor, CancellationToken)"/> 保持一致。
    /// </remarks>
    public async Task DownloadLargeAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    string filePath,
    bool overwrite,
    int bufferSize,
    ExecutionDescriptor executionDescriptor,
    IProgress<long>? progress = null,
    CancellationToken cancellationToken = default)
    {
        var effectiveResolver = ResolveEffectiveResilienceResolver(request);
        if (executionDescriptor.Resilience != null && effectiveResolver != null)
        {
            // 设置 SkipResilience 标记，避免全局 ResilientHttpClient 双重包装弹性策略
            SetSkipResilienceFlag(request);
            StampResilienceAppKey(request); // P2-4：作用域键携带应用维度（跨应用隔离熔断计数）
            var policyWrapper = effectiveResolver.ResolvePolicyWrapper<object>(
            executionDescriptor.Resilience, request);

            if (policyWrapper != null)
            {
                Func<HttpRequestMessage, CancellationToken, Task<object>> coreExecute = async (req, ct) =>
                {
                    await DownloadLargeCoreAsync(req, httpClient, filePath, overwrite, bufferSize,
     executionDescriptor.Response, progress, ct).ConfigureAwait(false);
                    return null!;
                };

                await policyWrapper(coreExecute, cancellationToken).ConfigureAwait(false);
                return;
            }
        }

        await DownloadLargeCoreAsync(request, httpClient, filePath, overwrite, bufferSize,
        executionDescriptor.Response, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>下载缓冲区默认值（与 <c>DownloadLargeAsync</c> 的默认形参一致）。</summary>
    private const int DefaultDownloadBufferSize = 81920;

    /// <summary>
    /// 下载缓冲区上界（4 MiB）。
    /// 与生成器侧 <c>HttpClientGeneratorConstants.MaxSupportedDownloadBufferSize</c> **必须一致**，
    /// 由 <c>DownloadBufferSizeContractTests</c>（Client.Tests）守护。
    /// </summary>
    private const int MaxDownloadBufferSize = 4 * 1024 * 1024;

    /// <summary>
    /// 大文件下载核心实现（发送 + 状态校验 + 流式写盘）。
    /// 被非编排版（接口成员）与 编排版（<see cref="ExecutionDescriptor"/>）共用。
    /// </summary>
    private async Task DownloadLargeCoreAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    string filePath,
    bool overwrite,
    int bufferSize,
    ResponseDescriptor? descriptor,
    IProgress<long>? progress,
    CancellationToken cancellationToken)
    {
        // bufferSize 来自 [FilePath(BufferSize = …)]，生成器侧已夹取到上界并报
        // HTTPCLIENT036；此处对**任何调用方**（含绕过生成器手写调用本 API 的场景）再夹取一次，
        // 避免 new byte[bufferSize] / new FileStream(…, bufferSize, …) 直接 OOM 或抛
        // ArgumentOutOfRangeException。<= 0 归一回默认值（保持既有语义）。
        bufferSize = bufferSize <= 0 ? DefaultDownloadBufferSize : Math.Min(bufferSize, MaxDownloadBufferSize);

        // Phase 2 (T2.3)：发送前捕获请求体（启用时）
        string? capturedRequestContent = _captureRequestContent
        ? await CaptureRequestContentAsync(request, cancellationToken).ConfigureAwait(false)
        : null;

        // Phase 3 (T3.4/T3.5)：应用 HttpVersion 与请求消息选项
        ApplyRequestConfig(request);

        // 发送请求并检查状态码（与 DownloadAsync 保持一致的错误处理语义）
        using var response = await httpClient.SendRawAsync(request, cancellationToken).ConfigureAwait(false);

        var allowAnyStatusCode = descriptor?.AllowAnyStatusCode ?? false;
        if (!allowAnyStatusCode && !response.IsSuccessStatusCode)
        {
            var errorContent = await ReadErrorContentLimitedAsync(response, cancellationToken).ConfigureAwait(false);
            // M2-#18：日志路径统一脱敏
            _logger.LogError("HTTP 大文件下载请求失败: 状态码={StatusCode}, URI={RequestUri}, 响应内容={ErrorContent}",
            (int)response.StatusCode,
            Helpers.SensitiveUrlRedactor.RedactForRequest(request, request.RequestUri?.ToString()),
            MessageSanitizer.SanitizeWith(_sensitiveDataMasker, errorContent, 500));
            throw CreateApiException(response.StatusCode, errorContent, request.RequestUri?.ToString(), capturedRequestContent);
        }

        // 下载阶段可观测性：测量响应体下载与文件写入耗时和字节数（HTTP 请求层已由 SendRawAsync 采集）
        var clientName = MudHttpObservability.GetClientName(request);
        MudHttpObservability.RecordDownloadStarted(request, clientName);
        var sw = ValueStopwatch.StartNew();

        // Overwrite 语义与特性声明对齐（同 EnhancedHttpClient 口径）——
        // overwrite=true → 允许覆盖（FileMode.Create 截断）；
        // overwrite=false → 目标已存在时抛 IOException，原文件字节保持不变。
        // 半写防护——先写同目录临时文件，复制完成并关闭流后原子落盘：
        // 下载失败/取消仅可能残留 tmp（由 catch 尽力清理），最终路径永不出现半写文件。
        var tmpPath = filePath + ".mudtmp";
        var tmpMode = FileMode.Create; // tmp 为本组件自有残留文件，可安全复用/回收

        // 源生成器已对 [FilePath(BufferSize)] 做上界夹取并报 HTTPCLIENT036，
        // 但手写调用方可能直接调用 DownloadLargeAsync 传入任意 bufferSize。
        // 该值最终用于 new byte[bufferSize]（进度路径）与 FileStream(…, bufferSize, …) /
        // CopyToAsync(stream, bufferSize)，超大值会立即 OOM 或抛 ArgumentOutOfRangeException。
        // 语义与生成器侧一致：<= 0 归一为默认 81920，> 4 MiB 夹取到上界（零成本防御）。
        const int MaxSupportedBufferSize = 4 * 1024 * 1024;
        const int DefaultBufferSize = 81920;
        var effectiveBufferSize = bufferSize <= 0
        ? DefaultBufferSize
        : Math.Min(bufferSize, MaxSupportedBufferSize);

        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            // overwrite=false 时先快速失败（避免下载完成后才拒绝）；最终正确性由落盘阶段再次保证。
            if (!overwrite && File.Exists(filePath))
                throw new IOException($"文件已存在: {filePath}");

            long bytesWritten;

#if NET6_0_OR_GREATER
            await using (var fileStream = new FileStream(tmpPath, tmpMode, FileAccess.Write, FileShare.None, effectiveBufferSize, useAsync: true))
            {
                await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

                // 若调用方未提供 progress 回调，则直接 CopyToAsync，避免每 buffer 的进度报告开销
                if (progress == null)
                {
                    await contentStream.CopyToAsync(fileStream, effectiveBufferSize, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await CopyToWithProgressAsync(contentStream, fileStream, effectiveBufferSize, progress, 0, cancellationToken).ConfigureAwait(false);
                }
                bytesWritten = fileStream.Position;
            }
            // 流已关闭（Windows 下 File.Move 才可移动）；overwrite 语义由 Move 的 overwrite 参数强制
            File.Move(tmpPath, filePath, overwrite);
#else
 using (var fileStream = new FileStream(tmpPath, tmpMode, FileAccess.Write, FileShare.None, effectiveBufferSize))
 {
 using var contentStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

 if (progress == null)
 {
// G9-01：ns2.0 快速路径改为分块拷贝（逐块携带 CT）。原 CopyToAsync(stream, bufferSize)
// 无 CT 重载，取消令牌在大文件 body 拷贝主耗时段不被观察——取消要等下载完成才生效，
// 与 NET6+ 分支（CopyToAsync(ct)）构成跨 TFM 语义差异。
 bytesWritten = await CopyToWithCancellationAsync(contentStream, fileStream, effectiveBufferSize, cancellationToken).ConfigureAwait(false);
 }
 else
 {
 await CopyToWithProgressAsync(contentStream, fileStream, effectiveBufferSize, progress, 0, cancellationToken).ConfigureAwait(false);
 bytesWritten = fileStream.Position;
 }
 }
// netstandard2.0：File.Move 无 overwrite 重载；
// overwrite=false 且目标已存在 → Move 抛 IOException（与 CreateNew 语义一致）。
 if (overwrite && File.Exists(filePath))
 File.Delete(filePath);
 File.Move(tmpPath, filePath);
#endif

            var elapsedMs = sw.GetElapsedTime().TotalMilliseconds;
            // 以已写入字节数（而非 FileInfo.Length）报告，避免缓冲区未刷新导致读数为 0
            MudHttpObservability.RecordDownloadCompleted(request, clientName, bytesWritten, elapsedMs);
        }
        catch (Exception ex)
        {
            // 尽力清理临时文件；删除失败仅记录到调试输出，不掩盖原始异常。
            try
            {
                if (File.Exists(tmpPath))
                    File.Delete(tmpPath);
            }
            catch
            {
                System.Diagnostics.Debug.WriteLine($"[Mud.HttpUtils] 下载失败后清理临时文件失败: {tmpPath}");
            }
            var elapsedMs = sw.GetElapsedTime().TotalMilliseconds;
            MudHttpObservability.RecordDownloadFailed(request, clientName, elapsedMs, ex, cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// 将源流复制到目标流，并按 100ms 节流上报进度（与 <see cref="EnhancedHttpClient"/> 下载口径一致）。
    /// </summary>
    private static Task CopyToWithProgressAsync(
    Stream source,
    Stream destination,
    int bufferSize,
    IProgress<long> progress,
    long totalBytesWritten,
    CancellationToken cancellationToken)
    => ThrottledStreamCopier.CopyWithThrottledProgressAsync(
    source, destination, bufferSize, progress, totalBytesWritten, cancellationToken);

    /// <summary>逐个缓冲区拷贝流，每块前检查取消。</summary>
    /// <remarks>
    /// 取消延迟上限为一个缓冲区周期，语义与 <see cref="Stream.CopyToAsync(Stream, int, CancellationToken)"/> 对齐。
    /// 缓冲区受 4 MiB 上界约束，单次分配，不进入大对象堆。
    /// </remarks>
    internal static async Task<long> CopyToWithCancellationAsync(
    Stream source,
    Stream destination,
    int bufferSize,
    CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferSize];
        long total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;
            await destination.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
            total += read;
        }
        return total;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 流式路径同样应用请求配置，与反序列化及下载方法语义一致；
    /// 请求体捕获在枚举首次推进时执行，因为异步迭代器工厂方法无法 await。
    /// </remarks>
    public IAsyncEnumerable<TElement> SendAsAsyncEnumerable<TElement>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    object? jsonSerializerOptions,
    CancellationToken cancellationToken = default)
    {
        ApplyRequestConfig(request);
        return EnumerateWithCaptureAsync(
        request,
        ct => httpClient.SendAsAsyncEnumerable<TElement>(request, jsonSerializerOptions, ct),
        cancellationToken);
    }

#if NET8_0_OR_GREATER
    /// <inheritdoc/>
    /// <remarks>与接收序列化选项的重载同语义，走 <see cref="System.Text.Json.Serialization.Metadata.JsonTypeInfo{T}"/> 快路径。</remarks>
    public IAsyncEnumerable<TElement> SendAsAsyncEnumerable<TElement>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    System.Text.Json.Serialization.Metadata.JsonTypeInfo<TElement> jsonTypeInfo,
    CancellationToken cancellationToken = default)
    {
        ApplyRequestConfig(request);
        return EnumerateWithCaptureAsync(
        request,
        ct => httpClient.SendAsAsyncEnumerable<TElement>(request, jsonTypeInfo, ct),
        cancellationToken);
    }
#endif

    /// <summary>统一实现流式枚举，首次推进时捕获请求体。</summary>
    /// <param name="request">当前请求，用于捕获请求体。</param>
    /// <param name="streamFactory">已绑定具体重载与请求的流式枚举工厂。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>逐元素返回的异步枚举。</returns>
    private async IAsyncEnumerable<TElement> EnumerateWithCaptureAsync<TElement>(
    HttpRequestMessage request,
    Func<CancellationToken, IAsyncEnumerable<TElement>> streamFactory,
    [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (_captureRequestContent)
            await CaptureRequestContentAsync(request, cancellationToken).ConfigureAwait(false);

        await foreach (var item in streamFactory(cancellationToken).ConfigureAwait(false))
            yield return item;
    }

    /// <inheritdoc/>
    public async Task<TResult?> ExecuteAsync<TResult>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ExecutionDescriptor descriptor,
    object? jsonSerializerOptions,
    CancellationToken cancellationToken = default)
    {
        // byte[] 下载类型特殊处理：使用 DownloadAsync 而非 JSON 反序列化，支持 Cache/Resilience 编排
        if (typeof(TResult) == typeof(byte[]))
        {
            Func<HttpRequestMessage, CancellationToken, Task<byte[]?>> downloadExecute = (req, ct) =>
            DownloadAsync(req, httpClient, descriptor.Response, ct);

            var result = await ExecuteWithOrchestrationAsync<byte[]?>(
            request, httpClient, descriptor, cancellationToken, downloadExecute).ConfigureAwait(false);
            return (TResult?)(object?)result;
        }

        // 构建核心执行函数（接收 request 参数，由弹性策略包装器传入克隆或原始请求）
        // httpClient 通过闭包捕获，确保整个弹性策略重试链使用同一个 HttpClient 实例
        Func<HttpRequestMessage, CancellationToken, Task<TResult?>> coreExecute = (req, ct) =>
        SendAndDeserializeAsync<TResult>(req, httpClient, descriptor.Response, jsonSerializerOptions, ct);

        return await ExecuteWithOrchestrationAsync(
        request, httpClient, descriptor, cancellationToken, coreExecute).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Response<TInner>?> ExecuteAsResponseAsync<TInner>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ExecutionDescriptor descriptor,
    object? jsonSerializerOptions,
    CancellationToken cancellationToken = default)
    {
        // httpClient 通过闭包捕获，确保整个弹性策略重试链使用同一个 HttpClient 实例
        Func<HttpRequestMessage, CancellationToken, Task<Response<TInner>>> coreExecute = (req, ct) =>
        SendAsResponseAsync<TInner>(req, httpClient, descriptor.Response, jsonSerializerOptions, ct);

        return await ExecuteWithOrchestrationAsync(
        request, httpClient, descriptor, cancellationToken, coreExecute).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task ExecuteAsync(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ExecutionDescriptor descriptor,
    CancellationToken cancellationToken = default)
    {
        // void 返回类型：仅应用弹性策略（不缓存无返回值的结果）
        // httpClient 通过闭包捕获，确保整个弹性策略重试链使用同一个 HttpClient 实例
        var effectiveResolver = ResolveEffectiveResilienceResolver(request);
        if (descriptor.Resilience != null && effectiveResolver != null)
        {
            SetSkipResilienceFlag(request);
            StampResilienceAppKey(request); // P2-4：作用域键携带应用维度（跨应用隔离熔断计数）
            var policyWrapper = effectiveResolver.ResolvePolicyWrapper<object>(
            descriptor.Resilience, request);

            if (policyWrapper != null)
            {
                Func<HttpRequestMessage, CancellationToken, Task<object>> coreExecute = async (req, ct) =>
                {
                    await SendAsync(req, httpClient, descriptor.Response, ct).ConfigureAwait(false);
                    return null!;
                };

                await policyWrapper(coreExecute, cancellationToken).ConfigureAwait(false);
                return;
            }
        }

        await SendAsync(request, httpClient, descriptor.Response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>按描述符编排弹性策略与缓存。</summary>
    /// <remarks>
    /// 弹性策略只应用一次：本层在包装前设置跳过标记，外层全局装饰器据此不再重复包装。
    /// 缓存位于弹性策略之外，命中时不触发策略。核心执行经闭包捕获同一客户端实例，重试链不切换实例。
    /// </remarks>
    private async Task<TResult?> ExecuteWithOrchestrationAsync<TResult>(
    HttpRequestMessage request,
    IBaseHttpClient httpClient,
    ExecutionDescriptor descriptor,
    CancellationToken cancellationToken,
    Func<HttpRequestMessage, CancellationToken, Task<TResult>> coreExecute)
    {
        // 弹性策略包装（在缓存之前包装，使缓存命中时不触发弹性策略，缓存未命中时弹性策略保护实际请求）
        var effectiveResolver = ResolveEffectiveResilienceResolver(request);
        if (descriptor.Resilience != null && effectiveResolver != null)
        {
            // 设置 SkipResilience 标记，避免全局弹性策略双重包装
            SetSkipResilienceFlag(request);
            StampResilienceAppKey(request); // P2-4：作用域键携带应用维度（跨应用隔离熔断计数）

            var policyWrapper = effectiveResolver.ResolvePolicyWrapper<TResult>(
            descriptor.Resilience, request);

            if (policyWrapper != null)
            {
                // 弹性策略包装器内部在每次重试时克隆 request 并传给 coreExecute
                Task<TResult> ResilienceWrapped(CancellationToken ct) =>
                policyWrapper(coreExecute, ct);

                // 如果同时有缓存，缓存包裹弹性策略包装后的执行
                if (descriptor.Cache != null && _cacheProvider != null && descriptor.CacheKey != null)
                {
                    var expiration = TimeSpan.FromSeconds(descriptor.Cache.DurationSeconds);
                    // 透传滑动过期语义
                    // 键前置「应用维度 + 客户端维度」前缀，堵跨应用/跨客户端串缓存（与仅缓存路径口径一致）
                    var scopedKey = $"{ResolveCacheScopePrefix(httpClient, request)}\u001F{descriptor.CacheKey}";
                    return await _cacheProvider.GetOrFetchAsync(
                    scopedKey,
                    () => ResilienceWrapped(cancellationToken),
                    expiration,
                    descriptor.Cache.UseSlidingExpiration,
                    cancellationToken).ConfigureAwait(false);
                }

                return await ResilienceWrapped(cancellationToken).ConfigureAwait(false);
            }
        }

        // 仅缓存包装（无弹性策略，直接使用原始 request）
        if (descriptor.Cache != null && _cacheProvider != null && descriptor.CacheKey != null)
        {
            var expiration = TimeSpan.FromSeconds(descriptor.Cache.DurationSeconds);
            // 透传滑动过期语义
            // 键前置「应用维度 + 客户端维度」前缀，堵跨应用/跨客户端串缓存（与弹性+缓存路径口径一致）
            var scopedKey = $"{ResolveCacheScopePrefix(httpClient, request)}\u001F{descriptor.CacheKey}";
            return await _cacheProvider.GetOrFetchAsync(
            scopedKey,
            () => coreExecute(request, cancellationToken),
            expiration,
            descriptor.Cache.UseSlidingExpiration,
            cancellationToken).ConfigureAwait(false);
        }

        // 直接执行
        return await coreExecute(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>在请求上设置跳过标记。</summary>
    /// <remarks>外层全局弹性装饰器读取该标记后不再重复包装。</remarks>
    private static void SetSkipResilienceFlag(HttpRequestMessage request)
    {
#if NETSTANDARD2_0
 request.Properties[HttpExecutionConstants.SkipResiliencePropertyKey] = true;
#else
        request.Options.TryAdd(HttpExecutionConstants.SkipResiliencePropertyKey, true);
#endif
    }

    /// <summary>把应用键写入请求选项。</summary>
    /// <remarks>
    /// 弹性策略作用域键据此携带应用维度，多应用共用同名客户端与同一主机时熔断与超时计数互不共享。
    /// 生成代码已写入应用键时不覆盖；解析不到应用键时不写入。
    /// </remarks>
    private void StampResilienceAppKey(HttpRequestMessage request)
    {
        // AM2-12：生成代码已在方法入口写入 appKey 时不覆盖（它是"身份"的权威来源）。
        if (TryReadAppKeyFromRequest(request, out _))
            return;

        var appKey = ResolveRequestAppKey(request);
        if (string.IsNullOrEmpty(appKey))
            return;

#if NETSTANDARD2_0
 request.Properties[HttpExecutionConstants.AppKeyPropertyKey] = appKey!;
#else
        request.Options.Set(new HttpRequestOptionsKey<string>(HttpExecutionConstants.AppKeyPropertyKey), appKey!);
#endif
    }

    /// <summary>读取成功响应体字符串。</summary>
    /// <remarks>启用大小守卫时按 Content-Length 预判并在读取阶段校验，超限抛 <see cref="ApiRequestException"/>。</remarks>
    private async Task<string> ReadContentAsync(
    HttpResponseMessage response, string? requestUri, CancellationToken cancellationToken)
    {
        if (_maxSuccessResponseBytes > 0)
        {
            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength > _maxSuccessResponseBytes)
            {
                throw new ApiRequestException(
                $"成功响应体大小 {contentLength.Value} 字节超过限制 {_maxSuccessResponseBytes} 字节",
                requestUri: requestUri);
            }

#if NET6_0_OR_GREATER
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#else
 var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
            using var guardedContent = new StreamContent(
            new Helpers.SuccessResponseGuardStream(stream, _maxSuccessResponseBytes, requestUri));
            if (response.Content.Headers.ContentType != null)
                guardedContent.Headers.ContentType = response.Content.Headers.ContentType;
#if NET6_0_OR_GREATER
            return await guardedContent.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
 return await guardedContent.ReadAsStringAsync().ConfigureAwait(false);
#endif
        }

#if NET6_0_OR_GREATER
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
 return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
    }

    /// <summary>
    /// 按上限读取错误响应体（Phase 2 T2.2 / M1-#1）：在 读取阶段 限制字符数，
    /// 无论响应是否携带 Content-Length（chunked 场景）均不会超读，防 OOM。
    /// </summary>
    private async Task<string> ReadErrorContentLimitedAsync(
    HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var (content, _) = await LimitedContentReader
        .ReadLimitedStringAsync(response.Content, _maxExceptionContentLength, cancellationToken)
        .ConfigureAwait(false);
        return content;
    }

    /// <summary>
    /// Phase 2 (T2.3)：捕获请求体字符串（发送前调用）。
    /// 读取失败不影响请求发送，返回 null。捕获长度受 MaxExceptionContentLength 约束（#16）。
    /// 非可重放内容（<see cref="IRequestContentReplayHint.IsReplayable"/> == false）自动跳过捕获。
    /// 取消令牌透传（原 <see cref="CancellationToken.None"/> 改为外层 token）。
    /// </summary>
    private async Task<string?> CaptureRequestContentAsync(
    HttpRequestMessage? request, CancellationToken cancellationToken)
    {
        if (request?.Content == null) return null;

        // 不可重放内容跳过捕获 —— 读取会耗尽一次性源流，随后发送将得到空/截断请求体
        if (!RequestContentCaptureUtils.CanCapture(request.Content, _logger))
            return null;

        try
        {
            var (content, _) = await LimitedContentReader
            .ReadLimitedStringAsync(request.Content, _maxExceptionContentLength, cancellationToken)
            .ConfigureAwait(false);
            return content;
        }
        catch
        {
            // 读取失败不影响请求发送
            return null;
        }
    }

    /// <summary>
    /// Phase 3 (T3.4/T3.5)：将 HttpVersion、HttpVersionPolicy 和 HttpRequestMessageOptions 应用到请求消息。
    /// 在请求发送前调用，确保生成代码路径也能消费这些配置。
    /// </summary>
    private void ApplyRequestConfig(HttpRequestMessage request)
    {
#if NET6_0_OR_GREATER
        if (_httpVersion != null)
            request.Version = _httpVersion;
        if (_httpVersionPolicy != null)
            request.VersionPolicy = _httpVersionPolicy.Value;
#endif
        if (_httpRequestMessageOptions != null)
        {
            foreach (var kvp in _httpRequestMessageOptions)
            {
#if NETSTANDARD2_0
 request.Properties[kvp.Key] = kvp.Value;
#else
                request.Options.TryAdd(kvp.Key, kvp.Value);
#endif
            }
        }
    }

    /// <summary>
    /// Phase 2 (T2.1/T2.2/T2.3)：创建 ApiException 并应用 ExceptionRedactor、RequestContent 捕获。
    /// </summary>
    /// <param name="statusCode">HTTP 状态码。</param>
    /// <param name="errorContent">错误响应内容（由 <see cref="ReadErrorContentLimitedAsync"/> 限量读取，截断时含 <c>...[已截断]</c> 标记）。</param>
    /// <param name="requestUri">请求 URI。</param>
    /// <param name="capturedRequestContent">捕获的请求体（可为 null，长度同样受限）。</param>
    /// <returns>已应用擦除的 ApiException。</returns>
    private ApiException CreateApiException(
    System.Net.HttpStatusCode statusCode,
    string? errorContent,
    string? requestUri,
    string? capturedRequestContent = null)
    {
        // 异常对象中的 RequestUri 与 ApiRequestException 口径统一，剥离 userinfo 并掩码敏感 query 值。
        var ex = new ApiException(statusCode, errorContent ?? string.Empty, Helpers.SensitiveUrlRedactor.Redact(requestUri));

        // Phase 2 (T2.3)：设置捕获的请求体
        if (capturedRequestContent != null)
            ex.RequestContent = capturedRequestContent;

        // Phase 2 (T2.1)：在抛出前调用 ExceptionRedactor 擦除敏感数据
        _exceptionRedactor?.Redact(ex);

        // M3-#20：统一写入结构化状态码，供 ns2.0 的重试判定（ShouldRetry → Data["HttpStatusCode"]）使用，
        // 与 EnhancedHttpClient.EnsureSuccessStatusCodeAsync 路径保持同一数据源约定
        ex.Data["HttpStatusCode"] = (int)statusCode;

        return ex;
    }

    private static bool IsXmlContentType(string? contentType)
    {
        if (string.IsNullOrEmpty(contentType))
            return false;
        return contentType!.IndexOf("xml", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
