// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Mud.HttpUtils.Client;
using System.Diagnostics;
using System.Text.Json;
#if NET6_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif

namespace Mud.HttpUtils;

/// <summary>
/// Mud.HttpUtils.Client 服务注册扩展方法。
/// </summary>
public static class HttpClientServiceCollectionExtensions
{
    // SSRF 连接期校验启用引导的进程级一次性门控。
    // 已注册 IIpAddressPolicy（AddMudHttpClientSsrfProtection(IServiceCollection)）但命名客户端
    // 未启用 handler 级连接期校验时，记录一次 Info 引导日志（避免每次解析重复刷屏）。
    private static int _ssrfGuidanceLogged;

#if NET6_0_OR_GREATER
    // 显式 opt-in（AddMudHttpClientSsrfProtection(builder)）登记表。
    // 以 IServiceCollection（容器）为弱键、客户端名为值 —— 与 builder 实例解耦
    //（同一名称重复 AddMudHttpClient 会产生新 builder 实例，但容器与名称不变），
    // 且不跨容器污染（不同 ServiceCollection 互不影响）。
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IServiceCollection, HashSet<string>> _ssrfExplicitOptInClients = new();

    private static HashSet<string> SsrfExplicitOptInFor(IServiceCollection services)
    => _ssrfExplicitOptInClients.GetValue(services, _ => new HashSet<string>(StringComparer.Ordinal));

    /// <summary>
    /// 严格模式（<see cref="MudHttpClientOptions.AllowCustomBaseUrls"/>=false）下
    /// 为命名客户端自动接线连接期 SSRF 校验 primary handler。
    /// </summary>
    /// <remarks>
    /// <para>决策发生在 <b>handler 管道构建期</b>（每次管道重建，默认 2 分钟），与
    /// <see cref="CreateEnhancedClient"/> 同源口径：客户端配置节
    /// （<c>MudHttpClients:Clients:&lt;name&gt;.AllowCustomBaseUrls</c>）优先，其次编程式基线
    /// <see cref="EnhancedHttpClientOptions"/>（默认 false = 严格）。配置热更新随管道重建生效。</para>
    /// <para>非严格模式返回 <see cref="HttpClientHandler"/>（即工厂默认 primary handler 等价物），行为不变；
    /// 显式 opt-in 的 ConfigurePrimaryHttpMessageHandler 追加在本自动配置之后（后者胜出），
    /// 配合登记表实现幂等。</para>
    /// </remarks>
    private static void ConfigureSsrfPrimaryHandlerInStrictMode(IHttpClientBuilder builder, string clientName)
    {
        if (SsrfExplicitOptInFor(builder.Services).Contains(clientName))
            return;

        builder.ConfigurePrimaryHttpMessageHandler(sp =>
        {
            // 非严格模式同样关闭自动重定向（重定向逐跳复验统一由
            // EnhancedHttpClient.SendCoreAsync 手动循环承接），并保持与工厂默认 handler 等价。
            if (!IsStrictModeForClient(sp, clientName))
                return new HttpClientHandler { AllowAutoRedirect = false };

            var policy = sp.GetService<IIpAddressPolicy>() ?? new DefaultIpAddressPolicy();
            return new SsrfSafeSocketsHttpHandler(policy);
        });
    }

    /// <summary>
    /// 与 <see cref="CreateEnhancedClient"/> 同源的「严格模式」判定 ——
    /// 客户端配置节覆盖优先，未配置时回退编程式基线（默认严格）。
    /// </summary>
    private static bool IsStrictModeForClient(IServiceProvider sp, string clientName)
    {
        var clientsSection = sp.GetService<IOptionsMonitor<MudHttpClientApplicationOptions>>()
        ?.CurrentValue.Clients;
        if (clientsSection != null && clientsSection.TryGetValue(clientName, out var clientOptions))
            return !clientOptions.AllowCustomBaseUrls;

        var baseline = sp.GetService<IOptions<EnhancedHttpClientOptions>>()?.Value;
        return !(baseline?.AllowCustomBaseUrls ?? false);
    }

    /// <summary>
    /// SSRF 严格模式 + 空白名单组合的启动期提示（fail-closed 默认值的可观测性兜底）。
    /// </summary>
    /// <remarks>
    /// 严格模式客户端（<see cref="IsStrictModeForClient"/> 为 true）在连接期以
    /// <see cref="SsrfSafeSocketsHttpHandler"/> fail-closed 运行；若宿主未登记任何域名白名单，
    /// 其全部请求将在建连前被拦下且无任何提示（纯编程式注册宿主曾实证该静默故障面）。
    /// 本方法不改变任何行为：组合成立时给出一次性 Warning 与三个登记入口指引。
    /// 触发时机与 <see cref="AllowedDomainsReloader"/> 等同惯例——由首个客户端创建时
    /// （<see cref="CreateEnhancedClient"/> 强制解析 <see cref="SsrfStrictModeAllowlistStartupCheck"/>）驱动。
    /// </remarks>
    /// <param name="sp">服务提供程序（首个客户端创建时上下文）。</param>
    internal static void WarnIfStrictModeWithoutAllowlist(IServiceProvider sp)
    {
        // ① 已有任一口径的白名单登记 ⇒ 组合不成立。
        // GetAllowedDomains 为配置桶（MudHttpClients:AllowedDomains 种子）与运行期桶
        // （UrlValidator.AddAllowedDomain 追加语义）的并集快照，任一口径登记均可观测。
        if (UrlValidator.GetAllowedDomains().Count > 0)
            return;

        // ② 容器级自定义 IUrlValidator（默认实现由 AddMudHttpClientInfrastructure 以 TryAdd 注册）
        // ⇒ 白名单策略由宿主在实现内自管，不代判。
        // AM2-02 复核：本分支的"自管"前提在 3.1.0 及之前是**假的**（自定义实现从未被调用，
        // 于是这里既跳过了告警、又放过了未配置白名单的严格模式客户端 —— 双重掩盖）。
        // 现已由 EnhancedHttpClientOptions.UrlValidator 真正接入，前提成立，分支语义不变。
        var validator = sp.GetService<IUrlValidator>();
        if (validator != null && validator is not DefaultUrlValidator)
            return;

        // ③ 枚举面取 EnhancedHttpClientFactoryOptions.ClientFactories —— 注册期全部命名客户端的
        // 单一事实源（同时覆盖编程式 AddMudHttpClient 与配置驱动两种注册路径）。
        var factoryOptions = sp.GetService<IOptionsMonitor<EnhancedHttpClientFactoryOptions>>()?.CurrentValue;
        if (factoryOptions?.ClientFactories is null || factoryOptions.ClientFactories.Count == 0)
            return;

        var strictClients = factoryOptions.ClientFactories.Keys
            .Where(name => IsStrictModeForClient(sp, name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
        if (strictClients.Count == 0)
            return;

        var logger = sp.GetService<ILoggerFactory>()
            ?.CreateLogger("Mud.HttpUtils.HttpClientServiceCollectionExtensions");
        if (logger is null)
            return;

        MudHttpClientLog.SsrfStrictModeWithoutAllowlist(logger, string.Join(", ", strictClients));
    }
#endif

    /// <summary>
    /// 添加基于 <see cref="IHttpClientFactory"/> 的 <see cref="HttpClientFactoryEnhancedClient"/> 到依赖注入容器，
    /// 并注册为 <see cref="IEnhancedHttpClient"/> 服务。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">Named HttpClient 的名称。</param>
    /// <param name="configureHttpClient">配置 HttpClient 的委托（可选）。</param>
    /// <param name="setAsDefault">是否将此客户端设为 IEnhancedHttpClient 的默认实现。</param>
    /// <returns><see cref="IHttpClientBuilder"/>（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IHttpClientBuilder AddMudHttpClient(
    this IServiceCollection services,
    string clientName,
    Action<HttpClient>? configureHttpClient = null,
    bool setAsDefault = false)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentNullException(nameof(clientName));

        var httpClientBuilder = configureHttpClient != null
        ? services.AddHttpClient(clientName, configureHttpClient)
        : services.AddHttpClient(clientName);

        // 注册分布式追踪与指标采集 DelegatingHandler
        // 无 ActivityListener/MeterListener 订阅时零开销。
        // 去重协议（标记先行）：EnhancedHttpClient 外层观察窗口通过 IsObserved 检查后立即 MarkObserved，
        // 因此组合路径上本 Handler 判定 __mud_observed 已存在而整体短路，单次请求仅外层采集一次；
        // 工厂裸用 HttpClient（无 Enhanced 包装）时无标记，由本 Handler 照常采集。
        // TracingDelegatingHandler 为无状态设计，使用单例实例避免每次请求创建新对象，降低 GC 压力。
        // IHttpClientFactory 要求每个 handler 管道使用独立的 DelegatingHandler 实例（InnerHandler 不可重复设置）。
        // 使用工厂委托每次创建新实例，Handler 管道生命周期由 IHttpClientFactory 管理（默认 2 分钟）。
        // TracingDelegatingHandler 本身无状态（所有数据从 request 参数获取），新实例不增加运行时开销。
        httpClientBuilder.AddHttpMessageHandler(() => new TracingDelegatingHandler());

        // R-P2-05（C5）：默认注册敏感字段异常擦除器 —— 未注册时 ApiException 会长期持有
        // 请求体 / 响应体明文（含 access_token、password、client_secret 等），随异常日志与 APM 外泄。
        // TryAddSingleton 语义：宿主先显式注册 IExceptionRedactor 时以其为准。
        services.TryAddSingleton<IExceptionRedactor, DefaultSensitiveFieldExceptionRedactor>();

        // 将原硬编码的容量(1000)与 TTL(60秒)改为从 IOptions<MudHttpClientApplicationOptions> 读取，
        // 支持通过配置文件自定义。仍保持 TryAddSingleton 语义，用户可手动注册 IHttpResponseCache 抢占。
        services.TryAddSingleton<IHttpResponseCache>(sp =>
        {
            var appOptions = sp.GetService<IOptions<MudHttpClientApplicationOptions>>()?.Value;
            var cacheOptions = appOptions?.ResponseCache;
            var maxCacheSize = cacheOptions?.MaxCacheSize ?? ResponseCacheOptions.DefaultMaxCacheSize;
            var cleanupInterval = cacheOptions?.CleanupIntervalSeconds ?? ResponseCacheOptions.DefaultCleanupIntervalSeconds;
            return new MemoryHttpResponseCache(maxCacheSize, cleanupInterval);
        });

        // A1 修复：任何客户端注册路径都能用多应用
        services.AddMudHttpAppContextHolder();

        RegisterNamedClient(services, clientName, setAsDefault);

#if NET6_0_OR_GREATER
        // 严格模式（AllowCustomBaseUrls=false）下默认启用连接期 SSRF 校验，
        // 补齐纵深防御：URL 层校验期与建连期解析结果可能不一致（DNS rebinding TOCTOU）。
        // 幂等：该 builder 所属容器 + 客户端名已显式调用 AddMudHttpClientSsrfProtection(builder) 时跳过；
        // 非严格模式在 handler 构建期回落工厂默认 handler，行为不变。
        ConfigureSsrfPrimaryHandlerInStrictMode(httpClientBuilder, clientName);
#else
// netstandard2.0 同样关闭主链路自动重定向，
// 重定向逐跳复验由 EnhancedHttpClient.SendCoreAsync 手动循环承接（跨 TFM 行为一致）。
 httpClientBuilder.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
 {
 AllowAutoRedirect = false,
 });
#endif

        return httpClientBuilder;
    }

    /// <summary>
    /// 注册 SSRF 防护的 IP 准入策略（M2-#8）。默认注册 <see cref="DefaultIpAddressPolicy"/>（拒绝私网/回环/链路本地地址，fail-closed）；
    /// 如需放行特定网段（如本地调试的 localhost），请自行注册 <see cref="IIpAddressPolicy"/> 替换。
    /// </summary>
    /// <remarks>
    /// 本方法仅注册策略，不改变任何 HttpClient 行为。如需<b>连接期校验</b>（在建立 TCP 连接时对实际建连 IP 执行准入校验，
    /// 根治 DNS rebinding TOCTOU），请在 <see cref="IHttpClientBuilder"/> 上继续调用
    /// <c>AddMudHttpClientSsrfProtection(IHttpClientBuilder)</c>（net6.0+）。
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    public static IServiceCollection AddMudHttpClientSsrfProtection(this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IIpAddressPolicy, DefaultIpAddressPolicy>();
        return services;
    }

#if NET6_0_OR_GREATER
    /// <summary>
    /// 为命中的 HttpClient 启用连接期 SSRF 校验（M2-#8.2，net6.0+）：在建立 TCP 连接时对实际建连的 IP 执行
    /// <see cref="IIpAddressPolicy.IsAllowed"/> 准入校验，根治 DNS rebinding TOCTOU（URL 校验期与建连期解析结果可能不一致）。
    /// </summary>
    /// <remarks>
    /// 需先注册 <see cref="IIpAddressPolicy"/>（可经 <see cref="AddMudHttpClientSsrfProtection(IServiceCollection)"/>
    /// 注册默认策略）。被策略拒绝的连接将抛出 <see cref="InvalidOperationException"/>。
    /// </remarks>
    /// <param name="builder">HttpClient 构建器。</param>
    /// <returns><see cref="IHttpClientBuilder"/>（链式调用）。</returns>
    public static IHttpClientBuilder AddMudHttpClientSsrfProtection(this IHttpClientBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        // M6-HC-03：登记显式 opt-in（按容器 + 客户端名），使严格模式自动接线跳过该客户端；
        // 本调用的 ConfigurePrimaryHttpMessageHandler 追加在自动配置之后（后者胜出），双保险幂等。
        lock (SsrfExplicitOptInFor(builder.Services))
        {
            SsrfExplicitOptInFor(builder.Services).Add(builder.Name);
        }

        builder.ConfigurePrimaryHttpMessageHandler(sp =>
        new SsrfSafeSocketsHttpHandler(sp.GetRequiredService<IIpAddressPolicy>()));
        return builder;
    }
#endif

    private static void RegisterNamedClient(
    IServiceCollection services,
    string clientName,
    bool setAsDefault)
    {
        // MT-23：重复注册同一 clientName 时，keyed 路径（AddKeyedSingleton，后者胜）与非 keyed 默认路径
        // （TryAddTransient，前者胜）会解析出**不同**实例，行为不确定；同时每次重复调用都会向
        // IHttpClientFactory 的 handler 管道再叠加一个 TracingDelegatingHandler。
        // 这里只做可观测性提示（不改变既有"胜者"语义，避免引入额外破坏性变更）。
        // 仅 net6+ 有 keyed 注册可供探测；netstandard2.0 路径不缓存，语义天然一致，无需检测。
#if NET6_0_OR_GREATER
        if (services.Any(d =>
        d.ServiceType == typeof(IEnhancedHttpClient)
        && d.IsKeyedService
        && d.ServiceKey is string key
        && string.Equals(key, clientName, StringComparison.Ordinal)))
        {
            Debug.WriteLine(
            $"[Mud.HttpUtils] 命名客户端 '{clientName}' 被重复注册。keyed 解析将使用最后一次注册，" +
            "非 keyed 的 IEnhancedHttpClient 默认解析仍指向第一次注册的客户端，二者可能不一致；" +
            "且 handler 管道会叠加重复的 TracingDelegatingHandler。请避免对同一名称多次调用 AddMudHttpClient。");
        }
#endif

#if NET6_0_OR_GREATER
        // keyed 解析回指 EnhancedHttpClientFactory 的缓存，使「命名客户端 = 进程内单例」
        // 的语义由**单缓存**承担：
        // · 修复前为 AddKeyedSingleton —— 容器永久缓存实例，配置热更新（InvalidateAll）对本路径无效；
        // · 改为 Transient + 回指工厂后，keyed 与工厂路径返回**同一实例**（同缓存），
        // 且配置变更 → InvalidateAll → 下一次解析真正重建实例并重新读取配置。
        services.AddKeyedTransient<IEnhancedHttpClient>(
        clientName,
        (sp, key) => sp.GetRequiredService<IEnhancedHttpClientFactory>().CreateClient(
        key as string ?? throw new InvalidOperationException("命名客户端的 keyed 解析键必须为非 null 字符串。")));
#endif

#if NET6_0_OR_GREATER
        // SSRF 严格模式 + 空白名单组合提示组件：按容器单例（每宿主只提示一次），
        // 由 CreateEnhancedClient 的强制解析驱动；连接期 SSRF 校验仅 net6+ 存在，故限定 net6+ 注册。
        services.TryAddSingleton<SsrfStrictModeAllowlistStartupCheck>();
#endif

        services.Configure<EnhancedHttpClientFactoryOptions>(options =>
        {
            options.ClientFactories[clientName] = sp => CreateEnhancedClient(sp, clientName);
        });

        services.TryAddSingleton<IEnhancedHttpClientFactory, EnhancedHttpClientFactory>();

        if (setAsDefault)
        {
            services.AddTransient<IEnhancedHttpClient>(sp => CreateEnhancedClient(sp, clientName));
        }
        else
        {
            services.TryAddTransient<IEnhancedHttpClient>(sp => CreateEnhancedClient(sp, clientName));
        }

        services.TryAddTransient<IBaseHttpClient>(sp => sp.GetRequiredService<IEnhancedHttpClient>());
        // 注册 IHttpContentSerializer：全量收敛的序列化抽象层。
        // 阶段 A3：经由 HttpContentSerializerFactory.CreateDefault 合并 MudHttpJsonContext.Default，
        // 修复原注册未合并库解析器的不一致（原仅 new SystemTextJsonContentSerializer(jsonOptions?.Value)）。
        services.TryAddSingleton<IHttpContentSerializer>(sp =>
        {
            var jsonOptions = sp.GetService<IOptions<JsonSerializerOptions>>();
            return HttpContentSerializerFactory.CreateDefault(jsonOptions?.Value);
        });
        // 注册 IHttpRequestExecutor：执行器为无状态设计，IBaseHttpClient 通过方法参数逐次传递。
        // 从 Transient 升级为 Singleton，避免无状态服务在每次解析时重复创建实例。
        // 依赖项（IHttpResponseCache、IResiliencePolicyResolver 等）均为 Singleton，生命周期匹配。
        services.TryAddSingleton<IHttpRequestExecutor>(sp =>
        {
            var logger = sp.GetService<ILogger<DefaultHttpRequestExecutor>>();
            var cacheProvider = sp.GetService<IHttpResponseCache>();
            var resilienceResolver = sp.GetService<IResiliencePolicyResolver>();
            var appResilienceResolver = sp.GetService<IAppResiliencePolicyResolver>();
            var appContextHolder = sp.GetService<IAppContextHolder>();
            var appManager = sp.GetService<IAppManager<IMudAppContext>>();
            var contentSerializer = sp.GetService<IHttpContentSerializer>();
            // Phase 2 (T2.1)：从 DI 解析异常擦除器（用户可通过 services.AddSingleton<IExceptionRedactor>() 注册）
            var exceptionRedactor = sp.GetService<IExceptionRedactor>();
            // M2-#18：从 DI 解析敏感数据掩码器（与 EnhancedHttpClient 的日志脱敏共用同一注册）
            var sensitiveDataMasker = sp.GetService<ISensitiveDataMasker>();
            // Phase 2 (T2.2/T2.3)：从 IOptions<EnhancedHttpClientOptions> 读取配置（如果已注册）
            var enhancedOptions = sp.GetService<IOptions<EnhancedHttpClientOptions>>()?.Value;
            return new DefaultHttpRequestExecutor(
     logger ?? NullLogger<DefaultHttpRequestExecutor>.Instance,
     cacheProvider, resilienceResolver, appResilienceResolver,
     appContextHolder, appManager, contentSerializer,
     exceptionRedactor: exceptionRedactor,
     maxExceptionContentLength: enhancedOptions?.MaxExceptionContentLength,
     captureRequestContent: enhancedOptions?.CaptureRequestContent ?? false,
     // 成功响应体守卫与 EnhancedHttpClient 路径同源同语义
     maxSuccessResponseBytes: enhancedOptions?.MaxSuccessResponseBytes ?? 0,
     sensitiveDataMasker: sensitiveDataMasker,
#if NET6_0_OR_GREATER
     httpVersion: enhancedOptions?.HttpVersion,
     httpVersionPolicy: enhancedOptions?.HttpVersionPolicy,
#endif
     httpRequestMessageOptions: enhancedOptions?.HttpRequestMessageOptions);
        });
        services.TryAddSingleton<IHttpClientResolver, HttpClientResolver>();
        // 注册 URL 参数格式化器（Phase 4.3）
        services.TryAddSingleton<IUrlParameterFormatter, DefaultUrlParameterFormatter>();
        services.TryAddSingleton<IUrlParameterKeyFormatter, CamelCaseUrlParameterKeyFormatter>();

        // B4：挂接 AppManagerDiagnostics 诊断出口，使订阅者异常可被 ILogger 记录。
        // AM2-14：接线改为可注销（owner 判定）—— 进程级静态槽在多容器下会互相覆盖，
        // 先释放的容器绝不能清掉仍在运行的容器的日志出口。
        services.TryAddSingleton<AppManagerDiagnosticsWiring>(sp =>
        new AppManagerDiagnosticsWiring(sp.GetService<ILogger<DefaultAppManager<IMudAppContext>>>()));
    }

    /// <summary>
    /// 把 <see cref="AppManagerDiagnostics"/> 的进程级静态出口接线到 <c>ILogger</c>，并在容器释放时按
    /// <b>所有者判定</b>注销（<b>AM2-14</b>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="AppManagerDiagnostics"/> 位于 <c>Abstractions</c>（无日志依赖），其槽位是 <c>static</c>。
    /// 多容器（多宿主 / 并行测试）场景下后接线者会覆盖先接线者，且容器释放后仍持有已死容器的
    /// <c>ILogger</c>（它会继续向已释放的日志管道写日志）。
    /// </para>
    /// <para>
    /// 因此接线时登记 <c>owner = this</c>，释放时仅当自己仍是 owner 才清空 —— 被接管的一方释放时为空操作，
    /// 存活容器的出口不受影响。
    /// </para>
    /// </remarks>
    internal sealed class AppManagerDiagnosticsWiring : IDisposable
    {
        /// <summary>按容器中的日志器接线；无日志器时为空操作（不占用 owner 槽）。</summary>
        /// <param name="logger">应用管理器日志器；为 <c>null</c> 时不接线。</param>
        public AppManagerDiagnosticsWiring(ILogger<DefaultAppManager<IMudAppContext>>? logger)
        {
            if (logger is null)
                return;

            AppManagerDiagnostics.Wire(this);
            AppManagerDiagnostics.SubscriberFailed = (ex, appKey, changeType) =>
                logger.LogWarning(ex,
                    "AppManager ConfigurationChanged 订阅者异常：AppKey={AppKey}, ChangeType={ChangeType}",
                    AppKeyValidator.ToSafeText(appKey), changeType);
            AppManagerDiagnostics.ContextDisposeFailed = (ex, appKey) =>
                logger.LogWarning(ex,
                    "AppManager 延迟释放旧应用上下文失败（已忽略）：AppKey={AppKey}",
                    AppKeyValidator.ToSafeText(appKey));
        }

        /// <inheritdoc />
        public void Dispose() => AppManagerDiagnostics.Unwire(this);
    }

    /// <summary>
    /// 添加基于 <see cref="IHttpClientFactory"/> 的 <see cref="HttpClientFactoryEnhancedClient"/> 到依赖注入容器，
    /// 并注册为 <see cref="IEnhancedHttpClient"/> 服务，同时配置 AES 加密选项。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">Named HttpClient 的名称。</param>
    /// <param name="configureEncryption">配置 AES 加密选项的委托。</param>
    /// <param name="configureHttpClient">配置 HttpClient 的委托（可选）。</param>
    /// <returns><see cref="IHttpClientBuilder"/>（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IHttpClientBuilder AddMudHttpClient(
    this IServiceCollection services,
    string clientName,
    Action<AesEncryptionOptions> configureEncryption,
    Action<HttpClient>? configureHttpClient = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configureEncryption == null)
            throw new ArgumentNullException(nameof(configureEncryption));

        services.Configure(configureEncryption);
        services.TryAddSingleton<IEncryptionProvider, DefaultAesEncryptionProvider>();

        return services.AddMudHttpClient(clientName, configureHttpClient);
    }

    /// <summary>
    /// 从 <see cref="IConfiguration"/> 绑定 AES 加密配置，并注册 <see cref="IEncryptionProvider"/>。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例，用于绑定 <see cref="AesEncryptionOptions"/>。</param>
    /// <param name="sectionPath">配置节点路径，默认 <see cref="AesEncryptionOptions.SectionName"/>。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    /// <example>
    /// appsettings.json：
    /// <code>
    /// {
    /// "MudHttpAesEncryption": {
    /// "Key": "base64-encoded-32-byte-key"
    /// }
    /// }
    /// </code>
    /// 代码：
    /// <code>
    /// builder.Services.AddMudHttpAesEncryptionFromConfiguration(builder.Configuration);
    /// </code>
    /// </example>
#if NET6_0_OR_GREATER
    [RequiresUnreferencedCode("IConfiguration 绑定使用反射。AOT 场景请改用 AddMudHttpAesEncryption(Action<AesEncryptionOptions>) 委托式重载。")]
#endif
#if NET7_0_OR_GREATER
    [RequiresDynamicCode("IConfiguration 绑定使用运行时反射，Native AOT 不支持。AOT 场景请改用委托式重载。")]
#endif
    public static IServiceCollection AddMudHttpAesEncryptionFromConfiguration(
    this IServiceCollection services,
    IConfiguration configuration,
    string sectionPath = AesEncryptionOptions.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        services.Configure<AesEncryptionOptions>(configuration.GetSection(sectionPath));
        // 注册校验器，在选项绑定时验证密钥长度有效性，使无效密钥在启动时即被检测
        services.TryAddSingleton<IValidateOptions<AesEncryptionOptions>, AesEncryptionOptionsValidator>();
        services.TryAddSingleton<IEncryptionProvider, DefaultAesEncryptionProvider>();
        return services;
    }

    /// <summary>
    /// 以编程式委托配置 AES 加密选项，并注册 <see cref="IEncryptionProvider"/>（AOT 友好，）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AddMudHttpAesEncryptionFromConfiguration"/> 等价，但不使用 <c>IConfiguration</c> 反射绑定，
    /// 因此可用于 Native AOT 场景（后者消息中引用的正是本重载）。
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">配置 AES 加密选项的委托（可选）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpAesEncryption(
    this IServiceCollection services,
    Action<AesEncryptionOptions>? configure = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        if (configure != null)
        {
            services.Configure(configure);
        }
        else
        {
            services.AddOptions<AesEncryptionOptions>();
        }

        services.TryAddSingleton<IValidateOptions<AesEncryptionOptions>, AesEncryptionOptionsValidator>();
        services.TryAddSingleton<IEncryptionProvider, DefaultAesEncryptionProvider>();
        return services;
    }

    /// <summary>
    /// 添加基于 <see cref="IHttpClientFactory"/> 的 <see cref="HttpClientFactoryEnhancedClient"/> 到依赖注入容器，
    /// 并注册为 <see cref="IEnhancedHttpClient"/> 服务，同时配置 HttpClient 的基础地址。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">Named HttpClient 的名称。</param>
    /// <param name="baseAddress">HttpClient 的基础地址。</param>
    /// <returns><see cref="IHttpClientBuilder"/>（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IHttpClientBuilder AddMudHttpClient(
    this IServiceCollection services,
    string clientName,
    string baseAddress)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentNullException(nameof(clientName));
        if (string.IsNullOrWhiteSpace(baseAddress))
            throw new ArgumentNullException(nameof(baseAddress));

        return services.AddMudHttpClient(clientName, client =>
        {
            client.BaseAddress = new Uri(baseAddress);
        });
    }

    /// <summary>
    /// 添加令牌主动刷新后台服务到依赖注入容器。
    /// netstandard2.0 使用 Timer 实现，.NET 6+ 使用 BackgroundService 实现。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configureOptions">配置刷新选项的委托（可选）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddTokenRefreshBackgroundService(
    this IServiceCollection services,
    Action<TokenRefreshBackgroundOptions>? configureOptions = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        if (configureOptions != null)
        {
            services.Configure(configureOptions);
        }
        else
        {
            services.AddOptions<TokenRefreshBackgroundOptions>();
        }
        // 注册校验器，检查 RetryDelaySeconds 与 RefreshIntervalSeconds 之间的交叉冲突
        services.TryAddSingleton<IValidateOptions<TokenRefreshBackgroundOptions>, TokenRefreshBackgroundOptionsValidator>();

        RegisterTokenRefreshService(services);

        return services;
    }

    /// <summary>
    /// 添加令牌主动刷新后台服务到依赖注入容器，从配置文件绑定选项。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="configurationSectionPath">配置节点路径，默认 "TokenRefreshBackground"。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
#if NET6_0_OR_GREATER
    [RequiresUnreferencedCode("IConfiguration 绑定使用反射。AOT 场景请改用 AddTokenRefreshBackgroundService(Action<TokenRefreshBackgroundOptions>) 委托式重载。")]
#endif
#if NET7_0_OR_GREATER
    [RequiresDynamicCode("IConfiguration 绑定使用运行时反射，Native AOT 不支持。AOT 场景请改用委托式重载。")]
#endif
    public static IServiceCollection AddTokenRefreshBackgroundService(
    this IServiceCollection services,
    IConfiguration configuration,
    string configurationSectionPath = TokenRefreshBackgroundOptions.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        services.AddOptions<TokenRefreshBackgroundOptions>()
        .Bind(configuration.GetSection(configurationSectionPath));
        // 注册校验器，检查 RetryDelaySeconds 与 RefreshIntervalSeconds 之间的交叉冲突
        services.TryAddSingleton<IValidateOptions<TokenRefreshBackgroundOptions>, TokenRefreshBackgroundOptionsValidator>();

        RegisterTokenRefreshService(services);

        return services;
    }

    /// <summary>
    /// 注册令牌刷新后台服务的内部实现。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <remarks>
    /// <para>NET6+：使用 <c>TokenRefreshHostedService</c>（基于 BackgroundService）。</para>
    /// <para>netstandard2.0：使用 <see cref="TokenRefreshBackgroundService"/>（基于 Timer）。</para>
    /// <para>
    /// NET6+ 中，先注册为单例，再通过工厂委托分别注册为 <see cref="Microsoft.Extensions.Hosting.IHostedService"/> 和
    /// <see cref="ITokenRefreshBackgroundService"/>，确保两个接口解析到同一实例。
    /// 此前仅注册为 IHostedService，导致无法通过 ITokenRefreshBackgroundService 直接注入，
    /// 消费方不得不使用 <c>GetServices&lt;IHostedService&gt;().OfType&lt;ITokenRefreshBackgroundService&gt;()</c> 变通方案。
    /// </para>
    /// <para>
    /// <b>B4 修复（幂等）</b>：以「具体实现类型是否已注册」作为守卫判据，重复调用本方法只生效一次。
    /// 此前使用 <c>AddSingleton</c> + <c>AddHostedService(工厂委托)</c> 均为非幂等注册，
    /// 多产品线各调用一次 <see cref="AddTokenRefreshBackgroundService(IServiceCollection, Action{TokenRefreshBackgroundOptions}?)"/>
    /// 会把同一个 <c>TokenRefreshHostedService</c> 注册为<b>多个</b> <c>IHostedService</c>，
    /// 宿主对同一实例重复 StartAsync ⇒ 多个刷新循环并发运行。
    /// </para>
    /// <para>
    /// 守卫必须落在「具体实现类型」上而非 <c>IHostedService</c> 上：后者无法区分"本服务"与宿主/其它组件注册的托管服务；
    /// 且守卫后仍以工厂委托解析同一单例，保持 <c>IHostedService</c> 与 <c>ITokenRefreshBackgroundService</c>
    /// 解析到同一实例的既有不变量。
    /// </para>
    /// </remarks>
    private static void RegisterTokenRefreshService(IServiceCollection services)
    {
#if NET6_0_OR_GREATER
        // B4：幂等守卫（同一容器内只注册一次；多产品线各自调用不会叠加多个 IHostedService）。
        if (services.Any(d => d.ServiceType == typeof(TokenRefreshHostedService)))
            return;

        // 先注册为单例，确保 IHostedService 和 ITokenRefreshBackgroundService 解析到同一实例
        services.AddSingleton<TokenRefreshHostedService>();
        // 注册为 IHostedService（生命周期由主机管理）
        services.AddHostedService(sp => sp.GetRequiredService<TokenRefreshHostedService>());
        // 同时暴露为 ITokenRefreshBackgroundService，供消费方直接注入
        services.AddSingleton<ITokenRefreshBackgroundService>(sp => sp.GetRequiredService<TokenRefreshHostedService>());
#else
// B4：netstandard2.0 分支此前为 AddSingleton<TService, TImpl>（同样非幂等，枚举 IEnumerable 时会产生多个 Timer 实例）。
// 改为「具体类型单例 + 接口工厂委托」，既幂等又保证接口与具体类型解析到同一实例。
 if (services.Any(d => d.ServiceType == typeof(TokenRefreshBackgroundService)))
 return;

 services.AddSingleton<TokenRefreshBackgroundService>();
 services.AddSingleton<ITokenRefreshBackgroundService>(sp => sp.GetRequiredService<TokenRefreshBackgroundService>());
#endif
    }

    /// <summary>
    /// 添加 HTTP 响应缓存服务到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="maxCacheSize">最大缓存条目数，默认 1000。</param>
    /// <param name="cleanupIntervalSeconds">清理间隔（秒），默认 60 秒。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddHttpResponseCache(
    this IServiceCollection services,
    int maxCacheSize = ResponseCacheOptions.DefaultMaxCacheSize,
    int cleanupIntervalSeconds = ResponseCacheOptions.DefaultCleanupIntervalSeconds)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IHttpResponseCache>(sp =>
        new MemoryHttpResponseCache(maxCacheSize, cleanupIntervalSeconds));

        // 登记显式注册标记，供 MudHttpClientApplicationOptionsPostConfigure 检测与配置节的双入口冲突。
        services.TryAddSingleton<ExplicitResponseCacheRegistration>();

        return services;
    }

    /// <summary>
    /// 注册自定义的敏感数据掩码器实现到依赖注入容器。
    /// </summary>
    /// <typeparam name="TMasker">敏感数据掩码器的实现类型，必须实现 <see cref="ISensitiveDataMasker"/> 接口。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 敏感数据掩码器用于在日志记录和错误消息中隐藏敏感信息（如密码、令牌、密钥等）。
    /// 使用此方法可以注册自定义的掩码器实现，以覆盖默认的掩码行为。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册自定义敏感数据掩码器
    /// services.AddSensitiveDataMasker&lt;CustomSensitiveDataMasker&gt;();
    /// </code>
    /// </example>
    public static IServiceCollection AddSensitiveDataMasker<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TMasker>(
    this IServiceCollection services)
    where TMasker : class, ISensitiveDataMasker
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ISensitiveDataMasker, TMasker>();
        return services;
    }

    /// <summary>
    /// 注册默认的敏感数据掩码器到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 此方法注册 <see cref="AotSafeSensitiveDataMasker"/> 作为默认的敏感数据掩码器实现（AOT 安全）。
    /// 敏感数据掩码器用于在日志记录和错误消息中隐藏敏感信息（如密码、令牌、密钥等）。
    /// <para>
    /// <b>Native AOT 注意</b>：<see cref="AotSafeSensitiveDataMasker"/> 使用编译期字典式注册，
    /// 消费方须通过 <c>Register&lt;T&gt;</c> 方法注册需要脱敏的 DTO 类型。
    /// 未注册的类型将返回 <c>[TypeName]</c> 而非真正脱敏。
    /// 如需使用反射遍历属性的原有行为（非 AOT 场景），请使用
    /// <c>AddSensitiveDataMasker&lt;DefaultSensitiveDataMasker&gt;()</c>。
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册 AOT 安全的默认敏感数据掩码器
    /// services.AddSensitiveDataMasker();
    ///
    /// // 注册后配置脱敏规则
    /// services.AddSingleton&lt;ISensitiveDataMasker&gt;(sp =>
    /// {
    /// var masker = new AotSafeSensitiveDataMasker();
    /// masker.Register&lt;UserDto&gt;(obj => /* ... */);
    /// return masker;
    /// });
    /// </code>
    /// </example>
    public static IServiceCollection AddSensitiveDataMasker(
    this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ISensitiveDataMasker, AotSafeSensitiveDataMasker>();
        return services;
    }

    /// <summary>
    /// 注册自定义的 HMAC 签名提供者实现到依赖注入容器。
    /// </summary>
    /// <typeparam name="TProvider">HMAC 签名提供者的实现类型，必须实现 <see cref="IHmacSignatureProvider"/> 接口。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// HMAC 签名提供者用于生成和验证 HTTP 请求的 HMAC 签名，以确保请求的完整性和真实性。
    /// 使用此方法可以注册自定义的签名提供者实现。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册自定义 HMAC 签名提供者
    /// services.AddHmacSignatureProvider&lt;CustomHmacSignatureProvider&gt;();
    /// </code>
    /// </example>
    public static IServiceCollection AddHmacSignatureProvider<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TProvider>(
    this IServiceCollection services)
    where TProvider : class, IHmacSignatureProvider
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IHmacSignatureProvider, TProvider>();
        return services;
    }

    /// <summary>
    /// 注册默认的 HMAC 签名提供者到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 此方法注册 <see cref="DefaultHmacSignatureProvider"/> 作为默认的 HMAC 签名提供者实现。
    /// HMAC 签名提供者用于生成和验证 HTTP 请求的 HMAC 签名。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册默认 HMAC 签名提供者
    /// services.AddHmacSignatureProvider();
    /// </code>
    /// </example>
    public static IServiceCollection AddHmacSignatureProvider(
    this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IHmacSignatureProvider, DefaultHmacSignatureProvider>();
        return services;
    }

    /// <summary>
    /// 注册默认的 HMAC 签名提供者，并指定是否启用防重放签名。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="requireAntiReplay">
    /// 为 <c>true</c> 时把 <c>X-Timestamp</c>（Unix 秒）与 <c>X-Nonce</c> 固定置于签名串首两行并写入请求头；
    /// 为 <c>false</c>（等效于无参重载）时维持原有确定性签名串。
    /// </param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 防重放收益依赖<b>服务端</b>实现 nonce 去重与时间窗校验；本提供者不保存任何 nonce 状态。
    /// </remarks>
    public static IServiceCollection AddHmacSignatureProvider(
    this IServiceCollection services,
    bool requireAntiReplay)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IHmacSignatureProvider>(new DefaultHmacSignatureProvider(requireAntiReplay));
        return services;
    }

    /// <summary>
    /// 注册自定义的 API 密钥提供者实现到依赖注入容器。
    /// </summary>
    /// <typeparam name="TProvider">API 密钥提供者的实现类型，必须实现 <see cref="IApiKeyProvider"/> 接口。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// API 密钥提供者用于获取 API 密钥，支持多种密钥存储和管理策略。
    /// 使用此方法可以注册自定义的密钥提供者实现。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册自定义 API 密钥提供者
    /// services.AddApiKeyProvider&lt;CustomApiKeyProvider&gt;();
    /// </code>
    /// </example>
    public static IServiceCollection AddApiKeyProvider<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TProvider>(
    this IServiceCollection services)
    where TProvider : class, IApiKeyProvider
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IApiKeyProvider, TProvider>();
        return services;
    }

    /// <summary>
    /// 注册默认的 API 密钥提供者到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 此方法注册 <see cref="DefaultApiKeyProvider"/> 作为默认的 API 密钥提供者实现。
    /// API 密钥提供者用于获取 API 密钥。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册默认 API 密钥提供者
    /// services.AddApiKeyProvider();
    /// </code>
    /// </example>
    public static IServiceCollection AddApiKeyProvider(
    this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IApiKeyProvider, DefaultApiKeyProvider>();
        return services;
    }

    /// <summary>
    /// 注册自定义的令牌提供者实现到依赖注入容器。
    /// </summary>
    /// <typeparam name="TProvider">令牌提供者的实现类型，必须实现 <see cref="ITokenProvider"/> 接口。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 令牌提供者用于获取 HTTP 请求所需的认证令牌，支持多种令牌获取和管理策略。
    /// 使用此方法可以注册自定义的令牌提供者实现。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册自定义令牌提供者
    /// services.AddTokenProvider&lt;CustomTokenProvider&gt;();
    /// </code>
    /// </example>
    public static IServiceCollection AddTokenProvider<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TProvider>(
    this IServiceCollection services)
    where TProvider : class, ITokenProvider
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ITokenProvider, TProvider>();
        services.TryAddSingleton<ICurrentUserContext, DefaultCurrentUserContext<CurrentUserInfo>>();
        return services;
    }

    /// <summary>
    /// 注册默认的令牌提供者到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 此方法注册 <see cref="DefaultTokenProvider"/> 作为默认的令牌提供者实现。
    /// 令牌提供者用于获取 HTTP 请求所需的认证令牌。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册默认令牌提供者
    /// services.AddTokenProvider();
    /// </code>
    /// </example>
    public static IServiceCollection AddTokenProvider(
    this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ITokenProvider, DefaultTokenProvider>();
        services.TryAddSingleton<ICurrentUserContext, DefaultCurrentUserContext<CurrentUserInfo>>();
        return services;
    }

    /// <summary>
    /// 注册自定义的当前用户上下文实现到依赖注入容器。
    /// </summary>
    /// <typeparam name="TContext">当前用户上下文的实现类型，必须实现 <see cref="ICurrentUserContext"/> 接口。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 当前用户上下文用于获取当前请求的用户信息，支持多种用户上下文获取策略。
    /// 使用此方法可以注册自定义的用户上下文实现。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册自定义当前用户上下文
    /// services.AddCurrentUserContext&lt;CustomUserContext&gt;();
    /// </code>
    /// </example>
    public static IServiceCollection AddCurrentUserContext<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TContext>(
    this IServiceCollection services)
    where TContext : class, ICurrentUserContext
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ICurrentUserContext, TContext>();
        // A1 修复：统一走 AddMudHttpAppContextHolder()，避免重复注册逻辑分叉。
        services.AddMudHttpAppContextHolder();
        return services;
    }

    /// <summary>
    /// 注册默认的当前用户上下文到依赖注入容器。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="services"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 此方法注册 <see cref="DefaultCurrentUserContext{TUser}"/> 作为默认的当前用户上下文实现。
    /// 当前用户上下文用于获取当前请求的用户信息。
    /// </remarks>
    /// <example>
    /// <code>
    /// // 注册默认当前用户上下文
    /// services.AddCurrentUserContext();
    /// </code>
    /// </example>
    public static IServiceCollection AddCurrentUserContext(
    this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<ICurrentUserContext, DefaultCurrentUserContext<CurrentUserInfo>>();
        services.AddMudHttpAppContextHolder();
        return services;
    }

    /// <summary>
    /// 注册宿主的 <see cref="IAppScopeSwitcher"/> 实现，并以<b>同一实例</b>暴露
    /// <see cref="IAppContextHolder"/> 与 <see cref="IAppScopeSwitcher"/> 两个契约（AM2-13）。
    /// </summary>
    /// <typeparam name="TSwitcher">切换器实现类型（须为无状态/单例语义）。</typeparam>
    /// <remarks>
    /// <para>
    /// <b>唯一真实缺口</b>：宿主实现 <see cref="IAppScopeSwitcher"/> 后，只能按具体类型或
    /// <see cref="IAppContextHolder"/> 解析，<b>无法按该契约解析</b>（<c>IAppScopeSwitcher</c> 从未被注册）。
    /// 注册顺序问题已由 G7 的 <see cref="DelegatingAppContextHolder"/> 治本，本方法不再重复解决。
    /// </para>
    /// <para>
    /// <b>为什么必须"同一实例"</b>：若 <see cref="IAppContextHolder"/> 与 <see cref="IAppScopeSwitcher"/>
    /// 各解析出一个实例，就会出现"两个 <see cref="AsyncLocal{T}"/> 互不可见"—— 这正是 G7 治过的病，
    /// 不能在这里重新种回来。故两处都转发到同一个 <typeparamref name="TSwitcher"/> 单例。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 <c>null</c>。</exception>
    public static IServiceCollection AddMudHttpAppScopeSwitcher<TSwitcher>(this IServiceCollection services)
        where TSwitcher : class, IAppScopeSwitcher
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.AddSingleton<TSwitcher>();
        services.AddSingleton<IAppContextHolder>(sp => sp.GetRequiredService<TSwitcher>());
        services.AddSingleton<IAppScopeSwitcher>(sp => sp.GetRequiredService<TSwitcher>());
        return services;
    }

    /// <summary>
    /// 注册默认的应用上下文持有器（<b>委托式适配器</b><see cref="DelegatingAppContextHolder"/>，单例）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 多应用（多租户）场景下必须注册：<c>DefaultHttpRequestExecutor</c> 依赖它才能解析当前应用的
    /// AppKey 并启用 per-app 弹性策略；生成的 API 客户端实现类也需要它才能切换应用上下文。
    /// </para>
    /// <para>
    /// <b>G7（F3/G8-A 顺序不变量的治本项）</b>：注册的是<b>委托式适配器</b>而非具体持有器类型。
    /// 适配器在首次访问时解析容器中<b>最后注册的其它 <see cref="IAppContextHolder"/></b> 并转发
    /// <see cref="IAppContextHolder.Current"/>（get）/ <c>SwitchTo</c> / <c>BeginScope</c>；
    /// 无其它实现时回退为内部的 <see cref="AsyncLocalAppContextSwitcher"/>（单应用零配置行为不变）。
    /// </para>
    /// </remarks>
    public static IServiceCollection AddMudHttpAppContextHolder(this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.TryAddSingleton<IAppContextHolder>(sp => new DelegatingAppContextHolder(sp));
        return services;
    }

    /// <summary>
    /// 注册 URL 验证器到 DI 容器。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 注册后，<see cref="EnhancedHttpClient"/> 的三条校验路径（绝对 URL、相对 URL 的 BaseAddress、
    /// 重定向逐跳复验）都经 <see cref="EnhancedHttpClientOptions.UrlValidator"/> 调用该实现。
    /// 未注册时回落 <see cref="UrlValidator"/> 静态门面（进程级策略），行为与历史一致。
    /// </para>
    /// <para>
    /// <b>AM2-02 勘误</b>：此前本文档声称"<see cref="UrlValidator"/> 静态方法的调用将被转发到 DI 实例"，
    /// 该转发<b>从未实现</b>，宿主注册的自定义实现被静默忽略。现由
    /// <c>CreateEnhancedClient</c> 从容器回填 <see cref="EnhancedHttpClientOptions.UrlValidator"/> 真正接入。
    /// </para>
    /// <para>
    /// 若需临时恢复 3.1.0 及之前的行为（自定义实现不生效），<b>移除本方法或自定义实现的注册</b>即可 ——
    /// DI 会回退到 <see cref="DefaultUrlValidator"/> 或直接回落到静态门面，语义精确，不需要额外开关。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    public static IServiceCollection AddMudHttpUrlValidator(this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        RegisterDefaultUrlValidator(services);
        return services;
    }

    /// <summary>
    /// 统一注册默认 <see cref="IUrlValidator"/>（单一注册口径，CR-01）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 此前 <see cref="AddMudHttpUrlValidator"/> 与基础设施装配各有一处
    /// <c>TryAddSingleton&lt;IUrlValidator, DefaultUrlValidator&gt;()</c>，两处口径可能漂移。
    /// 现收敛到本 helper，两处均调用；<c>TryAdd</c> 保证幂等且不覆盖宿主已注册的自定义实现。
    /// </para>
    /// </remarks>
    private static void RegisterDefaultUrlValidator(IServiceCollection services)
    {
        services.TryAddSingleton<IUrlValidator, DefaultUrlValidator>();
    }

    private static HttpClientFactoryEnhancedClient CreateEnhancedClient(IServiceProvider sp, string clientName)
    {
        var factory = sp.GetRequiredService<IHttpClientFactory>();
        var encryptionProvider = sp.GetService<IEncryptionProvider>();

        // AM2-15：客户端名同时用作 keyed service 键与日志字段；不合规（空格/中文等）只告警不阻断。
        // 放在"首个客户端创建时"与 AllowedDomainsReloader / SsrfStrictModeAllowlistStartupCheck 同惯例。
        if (!AppKey.IsValid(clientName))
        {
            var nameLogger = sp.GetService<ILoggerFactory>()?.CreateLogger("Mud.HttpUtils.HttpClient");
            if (nameLogger is not null)
                MudHttpClientLog.NonConformingClientNameWarning(nameLogger, AppKey.ToSafeText(clientName));
        }

        // CFG-01：以编程式配置（IOptions<EnhancedHttpClientOptions>）为基线克隆出「每客户端独立实例」，
        // 修正原实现 new EnhancedHttpClientOptions() 丢弃全部编程式配置（RequestBodySerialization /
        // UrlResolution / JsonTypeInfoResolver 等静默失效）的反直觉行为。
        // 克隆（而非直接使用 IOptions.Value）保证后续覆盖不污染共享单例，避免多客户端串味。
        var options = EnhancedHttpClientOptionsCloner.Clone(
        sp.GetService<IOptions<EnhancedHttpClientOptions>>()?.Value);

        // DI 解析项覆盖（服务依赖必须来自容器，优先级高于编程式配置）
        options.Logger = sp.GetService<ILogger<HttpClientFactoryEnhancedClient>>();
        options.RequestInterceptors = sp.GetServices<IHttpRequestInterceptor>();
        options.ResponseInterceptors = sp.GetServices<IHttpResponseInterceptor>();
        options.SensitiveDataMasker = sp.GetService<ISensitiveDataMasker>();
        options.AppAccessAuthorizer = sp.GetService<IAppAccessAuthorizer>();
        // R-P2-05（C5）：异常擦除器同样从容器解析，使 EnhancedHttpClient 路径与生成代码路径
        // （DefaultHttpRequestExecutor）行为一致 —— 否则"默认擦除"只覆盖一半调用面。
        // 与相邻行同口径：服务依赖来自容器，优先级高于编程式配置。
        options.ExceptionRedactor = sp.GetService<IExceptionRedactor>();
        // AM2-02：容器级 URL 验证器（SSRF 白名单）。null ⇒ EnhancedHttpClient 回落静态门面。
        options.UrlValidator = sp.GetService<IUrlValidator>();

        // CFG-08：强制解析白名单热更新订阅者（惰性单例），确保首个客户端创建时即建立订阅。
        _ = sp.GetService<AllowedDomainsReloader>();

        // 强制解析「只注册未解析」的接线组件。
        // 二者此前仅 TryAddSingleton 注册，全仓无任何解析点 ⇒ 构造逻辑从未执行：
        // · AppManagerDiagnosticsWiring —— AppManagerDiagnostics.SubscriberFailed 恒为 null，
        // DefaultAppManager.OnConfigurationChanged 的订阅者异常被完全静默吞掉；
        // · EnhancedHttpClientFactoryChangeNotifier —— 从不订阅 IOptionsMonitor.OnChange，
        // keyed Singleton 客户端缓存永不失效，AllowCustomBaseUrls / BaseAddress / DefaultHeaders
        // 的热更新完全不生效（CHANGELOG 声称其已生效，与实现不符）。
        _ = sp.GetService<AppManagerDiagnosticsWiring>();
#if NET6_0_OR_GREATER
        _ = sp.GetService<EnhancedHttpClientFactoryChangeNotifier>();

        // SSRF 严格模式 + 空白名单组合提示组件：按容器单例（每宿主只提示一次），
        // 连接期 SSRF 校验仅 net6+ 存在，故强制解析同样限定 net6+。
        _ = sp.GetService<SsrfStrictModeAllowlistStartupCheck>();
#endif

        var optionsMonitor = sp.GetService<IOptionsMonitor<MudHttpClientApplicationOptions>>();
        if (optionsMonitor != null)
        {
            var appOptions = optionsMonitor.CurrentValue;
            if (appOptions.Clients.TryGetValue(clientName, out var clientOptions))
            {
                // CFG-19：覆盖是单向的（配置节未设置时也会被重置为 false），记录 Debug 便于排查。
                if (options.AllowCustomBaseUrls != clientOptions.AllowCustomBaseUrls && options.Logger != null)
                {
                    MudHttpClientLog.AllowCustomBaseUrlsOverridden(
                    options.Logger, clientName, clientOptions.AllowCustomBaseUrls, options.AllowCustomBaseUrls);
                }
                options.AllowCustomBaseUrls = clientOptions.AllowCustomBaseUrls;
            }
        }

        var jsonOptions = sp.GetService<IOptions<JsonSerializerOptions>>();
        var contentSerializer = sp.GetService<IHttpContentSerializer>();

        // SSRF 连接期校验启用引导（一次性 Info）。
        // 已注册 IIpAddressPolicy（AddMudHttpClientSsrfProtection(IServiceCollection)）但命名客户端未
        // 在 builder 上启用 handler 级连接期校验（AddMudHttpClientSsrfProtection(builder)）时，提示启用，
        // 以对实际建连 IP 执行准入校验、根治 DNS rebinding TOCTOU。
        // 严格模式客户端已由注册路径自动接线（ConfigureSsrfPrimaryHandlerInStrictMode），
        // 不再提示；仅非严格模式（AllowCustomBaseUrls=true）客户端维持引导。
        if (options.Logger != null
        && _ssrfGuidanceLogged == 0
        && sp.GetService<IIpAddressPolicy>() != null
#if NET6_0_OR_GREATER
        && !IsStrictModeForClient(sp, clientName)
#endif
        )
        {
            if (Interlocked.Exchange(ref _ssrfGuidanceLogged, 1) == 0)
                MudHttpClientLog.SsrfGuidance(options.Logger);
        }

        return new HttpClientFactoryEnhancedClient(factory, clientName, encryptionProvider, options, jsonOptions: jsonOptions, contentSerializer: contentSerializer);
    }

    /// <summary>
    /// 从 IConfiguration 自动绑定多个 HTTP 客户端应用配置。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="sectionPath">配置节点路径，默认 "MudHttpClients"。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    /// <remarks>
    /// 配置格式示例（appsettings.json）：
    /// <code>
    /// {
    /// "MudHttpClients": {
    /// "DefaultClientName": "user-api",
    /// "Clients": {
    /// "user-api": {
    /// "BaseAddress": "https://user-api.example.com",
    /// "TimeoutSeconds": 30,
    /// "DefaultHeaders": { "X-Api-Version": "v1" },
    /// "AllowCustomBaseUrls": false
    /// },
    /// "order-api": {
    /// "BaseAddress": "https://order-api.example.com",
    /// "TimeoutSeconds": 60,
    /// "AllowCustomBaseUrls": true
    /// }
    /// }
    /// }
    /// }
    /// </code>
    /// </remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Microsoft.Extensions.Configuration.ConfigurationBinder", "IL2026:RequiresUnreferencedCode",
    Justification = "配置绑定路径在 AOT 下需通过委托式重载 AddMudHttpClients(Action<MudHttpClientApplicationOptions>) 替代。选项类型的公共属性在 AOT 下不会被裁剪（均为简单类型）。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode",
    Justification = "配置绑定路径在 AOT 下需通过委托式重载替代。")]
#endif
    public static IServiceCollection AddMudHttpClientsFromConfiguration(
    this IServiceCollection services,
    IConfiguration configuration,
    string sectionPath = MudHttpClientApplicationOptions.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        var section = configuration.GetSection(sectionPath);
        if (!section.Exists())
        {
            // 原实现完全静默，配置节名拼写错误时宿主无从察觉（"配了却没生效"的常见根因）。
            // 此处无 ILogger 可用（容器尚未构建），退化为 Debug 输出：Debug 构建可见、Release 零成本。
            Debug.WriteLine(
            $"[Mud.HttpUtils] 配置节 '{sectionPath}' 不存在，AddMudHttpClientsFromConfiguration 未注册任何命名客户端。请确认配置节名拼写。");
            return services;
        }

        // 将配置注册到 DI，以便 CreateEnhancedClient 可以读取 AllowCustomBaseUrls 等属性
        // 使用 Configure<T>(IConfiguration) 重载（而非 section.Bind 的 Action<T> 重载），
        // 以注册 ConfigurationChangeTokenSource，支持 IOptionsMonitor<T> 热更新。
        services.Configure<MudHttpClientApplicationOptions>(section);

        var options = new MudHttpClientApplicationOptions();
        section.Bind(options);

        AddMudHttpClientInfrastructure(services, options);

        return services;
    }

    /// <summary>
    /// 以编程式委托配置多命名客户端（AOT 友好），等价于
    /// <see cref="AddMudHttpClientsFromConfiguration"/> 但不使用 <see cref="IConfiguration"/> 反射绑定。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">配置多客户端选项的委托。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 或 <paramref name="configure"/> 为 null 时抛出。</exception>
    /// <remarks>
    /// <para>
    /// Native AOT 场景的推荐入口：多处 <c>RequiresUnreferencedCode</c> /
    /// <c>RequiresDynamicCode</c> 的 <c>Justification</c> 文本已引用本重载作为 AOT 替代路径
    /// （此前该重载并不存在，属文档与实现不符）。
    /// </para>
    /// <para>
    /// 注意：编程式委托不产生 <c>ConfigurationChangeTokenSource</c>，因此
    /// <see cref="MudHttpClientApplicationOptions"/> 的**后续**热更新不生效（首值即终值）。
    /// 需要配置热更新请改用 <see cref="AddMudHttpClientsFromConfiguration"/>。
    /// </para>
    /// </remarks>
    public static IServiceCollection AddMudHttpClients(
    this IServiceCollection services,
    Action<MudHttpClientApplicationOptions> configure)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));

        services.Configure(configure);

        // 构造一次快照用于注册命名客户端（与配置入口同构）。
        var options = new MudHttpClientApplicationOptions();
        configure(options);

        AddMudHttpClientInfrastructure(services, options);

        return services;
    }

    /// <summary>
    /// G9：注册"由 <see cref="IAppManager{TAppContext}"/> 派生"的令牌管理器注册表 ——
    /// 解析键（tokenManagerKey）时按<b>当前应用上下文的 AppKey</b> 定位应用，再由应用上下文解析令牌管理器。
    /// </summary>
    /// <typeparam name="TAppContext">应用上下文类型。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null。</exception>
    /// <remarks>
    /// <para>
    /// 上游已有 <see cref="ITokenManagerRegistry"/> 与 <see cref="DelegateTokenManagerRegistry"/>；
    /// 缺的正是这条"从 AppManager 派生"的接线助手（此前各下游只能各自内嵌一个私有注册表实现，
    /// 且多为单槽 ⇒ 新增独立令牌类型时 <c>Resolve</c> 返回 null，errcode 自愈静默失效）。
    /// </para>
    /// <para>
    /// 解析结果为 <c>null</c> 时调用方应保持既有回落（不抛异常）：无当前应用上下文、
    /// 应用未注册或该应用不提供该令牌类型均返回 <c>null</c>。
    /// </para>
    /// <para>内部以 <see cref="AddTokenManagerRegistry"/>（<c>TryAdd</c>）注册，与宿主自定义注册表共存。</para>
    /// </remarks>
    public static IServiceCollection AddAppScopedTokenManagerRegistry<TAppContext>(
    this IServiceCollection services)
    where TAppContext : IMudAppContext
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        // 委托签名只接受 tokenManagerKey（无 IServiceProvider），故以工厂委托捕获 sp；
        // TryAddSingleton 与 AddTokenManagerRegistry 的既有语义一致（不覆盖宿主注册）。
        // B-1 诊断 A：TryAdd 会静默丢弃后注册者，此处登记"被忽略"事实，由启动期校验告警（EventId 194）。
        NoteTokenManagerRegistryRegistrationSuppressed(services);
        services.TryAddSingleton<ITokenManagerRegistry>(sp =>
        new DelegateTokenManagerRegistry(tokenManagerKey =>
        {
            var holder = sp.GetService<IAppContextHolder>();
            var appManager = sp.GetService<IAppManager<TAppContext>>();

            var appKey = holder?.Current?.AppKey;
            if (string.IsNullOrEmpty(appKey) || appManager is null)
                return null;

            // TryGetApp 而非 GetApp：应用不存在时返回 null（由调用方回落），不得抛异常。
            return appManager.TryGetApp(appKey!, out var context) && context is not null
     ? context.GetTokenManager(tokenManagerKey)
     : null;
        }));

        return services;
    }

    /// <summary>
    /// F3：显式注册多客户端的<b>共用基础设施</b>与逐客户端注册逻辑
    /// （配置入口 / 委托入口共用，保证两条路径行为一致）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为何公开（F3）</b>：此前本方法为 <c>private</c>，仅由
    /// <c>AddMudHttpClientsFromConfiguration</c> / <c>AddMudHttpClients</c> 内部调用。
    /// 消费方若需在"注册自定义服务"之前先行建立框架基础设施，此前<b>只能依赖调用顺序</b>这一隐性契约。
    /// </para>
    /// <para>
    /// <b><c>TryAdd</c> 语义（务必阅读）</b>：本方法内的服务均通过 <c>TryAdd*</c> 注册 ——
    /// <b>"先注册者胜"，不会覆盖消费方已显式注册的实现</b>。本方法<b>不</b>把该语义反转为"后注册者胜"
    /// （那会静默覆盖消费方的有意注册）。推荐调用序：① 消费方自定义实现 → ② 本方法 → ③ 命名客户端注册。
    /// </para>
    /// <para>
    /// 幂等：内部注册全部为 <c>TryAdd</c>，多次调用不会叠加重复注册。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="options">多客户端选项快照。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 或 <paramref name="options"/> 为 null。</exception>
    public static IServiceCollection AddMudHttpClientInfrastructure(
    this IServiceCollection services,
    MudHttpClientApplicationOptions options)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        // A1 修复：配置入口即隐式声明"多应用/多租户"意图，自动补齐上下文持有器，
        // 避免 per-app 能力因缺少一次 AddCurrentUserContext 调用而静默失效。
        services.AddMudHttpAppContextHolder();

        // CFG-02：启动期校验（DefaultClientName 指向无 BaseAddress 客户端 → Fail）+ 后置警告（其余跳过项）。
        services.TryAddSingleton<IValidateOptions<MudHttpClientApplicationOptions>, MudHttpClientApplicationOptionsValidator>();
        services.TryAddSingleton<IPostConfigureOptions<MudHttpClientApplicationOptions>, MudHttpClientApplicationOptionsPostConfigure>();

        // A1/P0：多应用管理接线自检注册
        services.TryAddSingleton<IValidateOptions<MudHttpAppManagementOptions>, MudHttpAppManagementOptionsValidator>();
#if NET6_0_OR_GREATER
        services.AddOptions<MudHttpAppManagementOptions>().ValidateOnStart();
#endif
        // 挂接真正的启动期接线自检（消费三个 Require* 开关与 RegisteredAppKeys）。
        // 默认全部为「仅告警」，不阻断既有宿主的启动。
        services.AddMudHttpAppManagementStartupValidation();

        // ITokenCache<T> 的 DI 回退注册（ITokenStore 自动桥接；显式注册优先，见方法 remarks）。
        services.TryAddTokenCacheStoreFallback();

        // D4：注册配置变更通知器，使 keyed Singleton 客户端在配置变更时失效缓存。
        // 订阅的建立由 CreateEnhancedClient 中的强制解析驱动（与 AllowedDomainsReloader 同惯例），
        // 保证「首个客户端被创建」之前订阅一定存在；组件本身为单例，随容器释放退订。
#if NET6_0_OR_GREATER
        services.TryAddSingleton<EnhancedHttpClientFactoryChangeNotifier>();
#endif

        // C4-P2：注册 URL 验证器到 DI（CR-01：与 AddMudHttpUrlValidator 共用单一注册口径）。
        RegisterDefaultUrlValidator(services);

        // 自动配置全局域名白名单（种子值）。
        // G6：由"整体替换"改为**并集**——此前用 ConfigureAllowedDomains（进程级整体替换，并清空运行期桶），
        // 多产品线/多宿主各自注册时**后者清空前者**，SSRF 放行静默丢失。
        // 改为逐项 AddAllowedDomain（仅写运行期桶、不清理既有项）⇒ 多次注册为并集、且幂等。
        // ⚠️ 能力收窄（必须文档化）：SetConfigurationDomains 是 internal，消费方可用的完全替换入口只剩
        // UrlValidator.ConfigureAllowedDomains —— "通过配置删除某个域名"不再有公开的增量式路径。
        if (options.AllowedDomains.Count > 0)
        {
            foreach (var domain in options.AllowedDomains)
            {
                UrlValidator.AddAllowedDomain(domain);
            }
        }

        // 同步「白名单是否允许非 HTTPS」种子值（热更新路径由 AllowedDomainsReloader 重放）。
        UrlValidator.SetAllowInsecureWhitelistedDomains(options.AllowInsecureWhitelistedDomains);

        // 注册白名单热更新订阅者（首次同步应用 + 变更重放）。
        // 解析时机见 AllowedDomainsReloader（保证启动期解析）。
        services.TryAddSingleton<AllowedDomainsReloader>();

        foreach (var kvp in options.Clients)
        {
            var clientName = kvp.Key;
            var clientOptions = kvp.Value;

            // 原实现在缺少 BaseAddress 时直接 continue，导致该客户端的
            // TimeoutSeconds / DefaultHeaders / AllowCustomBaseUrls / AppKey 全部静默丢弃
            // （仅由 IPostConfigureOptions 记一条 Warning）。现在仍注册客户端，仅不设置 BaseAddress：
            // 超时与默认头照常生效；相对 URL 请求仍会按 HttpClient 语义失败并给出明确异常。
            var hasBaseAddress = !string.IsNullOrWhiteSpace(clientOptions.BaseAddress);
            var baseAddress = hasBaseAddress ? new Uri(clientOptions.BaseAddress!) : null;

            // 客户端名统一 Ordinal（与命名 HttpClient / keyed DI / _clientCache 一致）。
            var isDefault = string.Equals(clientName, options.DefaultClientName, StringComparison.Ordinal);

            services.AddMudHttpClient(clientName, client =>
            {
                if (baseAddress != null)
                    client.BaseAddress = baseAddress;

                if (clientOptions.TimeoutSeconds.HasValue)
                    client.Timeout = TimeSpan.FromSeconds(clientOptions.TimeoutSeconds.Value);

                if (clientOptions.DefaultHeaders != null)
                {
                    foreach (var header in clientOptions.DefaultHeaders)
                    {
                        client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }
            }, setAsDefault: isDefault);
        }

        return services;
    }

    /// <summary>
    /// 从 IConfiguration 绑定 OAuth2 令牌管理器配置。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="sectionPath">配置节点路径，默认 <see cref="OAuth2Options.SectionName"/>。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
#if NET6_0_OR_GREATER
    [RequiresUnreferencedCode("IConfiguration 绑定使用反射。AOT 场景请改用 AddMudHttpOAuth2(Action<OAuth2Options>) 委托式重载。")]
#endif
#if NET7_0_OR_GREATER
    [RequiresDynamicCode("IConfiguration 绑定使用运行时反射，Native AOT 不支持。AOT 场景请改用委托式重载。")]
#endif
    public static IServiceCollection AddMudHttpOAuth2FromConfiguration(
    this IServiceCollection services,
    IConfiguration configuration,
    string sectionPath = OAuth2Options.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        services.Configure<OAuth2Options>(configuration.GetSection(sectionPath));
        // 注册后置配置器，在选项绑定后检查 ClientSecret 与 ClientSecretProviderName 的互斥冲突
        services.TryAddSingleton<IPostConfigureOptions<OAuth2Options>>(sp =>
        new OAuth2OptionsPostConfigure(sp.GetService<ILogger<OAuth2OptionsPostConfigure>>()));
        // 注册校验器，在选项绑定时验证必填字段和端点 HTTPS 一致性
        services.TryAddSingleton<IValidateOptions<OAuth2Options>, OAuth2OptionsValidator>();
        return services;
    }

    /// <summary>
    /// 以编程式委托配置 OAuth2 选项（AOT 友好，）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="AddMudHttpOAuth2FromConfiguration"/> 等价，但不使用 <c>IConfiguration</c> 反射绑定，
    /// 因此可用于 Native AOT 场景（后者消息中引用的正是本重载）。
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">配置 OAuth2 选项的委托（可选）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpOAuth2(
    this IServiceCollection services,
    Action<OAuth2Options>? configure = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        if (configure != null)
        {
            services.Configure(configure);
        }
        else
        {
            services.AddOptions<OAuth2Options>();
        }

        services.TryAddSingleton<IPostConfigureOptions<OAuth2Options>>(sp =>
        new OAuth2OptionsPostConfigure(sp.GetService<ILogger<OAuth2OptionsPostConfigure>>()));
        services.TryAddSingleton<IValidateOptions<OAuth2Options>, OAuth2OptionsValidator>();
        return services;
    }

    /// <summary>
    /// 注册 <see cref="StandardOAuth2TokenManager"/> 及其专用命名 <see cref="HttpClient"/>（安全默认接线）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>为何需要本入口</b>：此前库内无 <see cref="StandardOAuth2TokenManager"/> 的注册入口，
    /// 宿主只能自建 <see cref="HttpClient"/> 并手工 new 出管理器 —— 绕过了库的 SSRF 保护，
    /// 且极易忘记"禁用自动重定向"（<c>client_secret</c> 位于 Basic 头，会随 30x 外发到第三方）。
    /// </para>
    /// <para><b>默认行为（安全但不收紧）</b>：</para>
    /// <list type="bullet">
    /// <item><description>端点校验与 2.0.x <b>逐字节一致</b>（默认放行私网 HTTPS）—— 内部 IdP 零影响。</description></item>
    /// <item><description>强制 <c>AllowAutoRedirect = false</c>（<b>默认即生效</b>，防凭据随重定向外发）。</description></item>
    /// <item><description><b>不</b>挂载 <see cref="TokenRecoveryDelegatingHandler"/>：令牌端点的 401 不应进入恢复链路（架构不变式 I2）。</description></item>
    /// <item><description>启动期强制校验选项（<see cref="OAuth2OptionsStartupValidator"/>，fail-fast）。</description></item>
    /// </list>
    /// <para>
    /// <b>可选收紧</b>：设置 <see cref="OAuth2Options.RestrictOAuth2EndpointsToPublicAddresses"/> = <c>true</c>
    /// 后额外安装连接期 IP 准入处理器（阻断 DNS 重绑定）。<b>仅在端点确为公网公共服务时开启</b>，
    /// 否则会直接打断内网 IdP。
    /// </para>
    /// <para>
    /// <b>与本方法的关系</b>：内部复用 <see cref="AddMudHttpOAuth2"/> 完成"配置 + 后置配置 + 校验器"接线，
    /// 不重复实现（避免两处口径分裂）。所有注册均用 <c>TryAdd*</c>，宿主既有注册优先。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="configureOptions">配置 OAuth2 选项的委托（可选；AOT 友好，不使用 IConfiguration 绑定）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpOAuth2TokenManager(
    this IServiceCollection services,
    Action<OAuth2Options>? configureOptions = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        // 复用既有接线（配置绑定 + 后置冲突告警 + 端点校验器），避免重复实现。
        services.AddMudHttpOAuth2(configureOptions);

        services.AddHttpClient(StandardOAuth2TokenManager.HttpClientName)
        .ConfigurePrimaryHttpMessageHandler(CreateOAuth2PrimaryHandler);

        services.TryAddSingleton<StandardOAuth2TokenManager>(sp => new StandardOAuth2TokenManager(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient(StandardOAuth2TokenManager.HttpClientName),
        sp.GetRequiredService<IOptionsMonitor<OAuth2Options>>(),
        sp.GetService<ILogger<StandardOAuth2TokenManager>>(),
        sp.GetService<ISecretProvider>(),
        sp.GetService<IHttpContentSerializer>()));

        services.TryAddSingleton<ITokenManager>(sp => sp.GetRequiredService<StandardOAuth2TokenManager>());

        // 启动期 fail-fast 校验端点配置；非 Host 场景不会启动，仍由懒校验兜底。
        services.AddHostedService<OAuth2OptionsStartupValidator>();

        return services;
    }

    /// <summary>
    /// 构造 OAuth2 令牌端点专用主处理器。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>默认</b>：普通 <see cref="HttpClientHandler"/> + <c>AllowAutoRedirect = false</c>。
    /// 刻意<b>不</b>默认安装 <c>SsrfSafeSocketsHttpHandler</c> —— 其依赖的
    /// <see cref="DefaultIpAddressPolicy"/> 为 <b>fail-closed（拒绝私网/回环/链路本地）</b>，
    /// 默认安装会直接打断内网 IdP。
    /// </para>
    /// <para>
    /// <b>收紧时</b>（<see cref="OAuth2Options.RestrictOAuth2EndpointsToPublicAddresses"/> = <c>true</c>）：
    /// 安装 <c>SsrfSafeSocketsHttpHandler</c> 以获得连接期 IP 准入（防 DNS 重绑定）；
    /// 该处理器为 <c>#if NET6_0_OR_GREATER</c> 门控，ns2.0 上退化为普通处理器（仅字符串校验生效）。
    /// </para>
    /// <para>
    /// <b>超时策略（实施期记录）</b>：刻意<b>不</b>设置 <c>Timeout = Timeout.InfiniteTimeSpan</c> ——
    /// <see cref="StandardOAuth2TokenManager"/> 自身不创建超时 CTS（仅透传调用方 CT），
    /// 关闭框架级超时会让"后台刷新 + 无取消令牌"路径失去唯一的时间上界。
    /// 需要定制超时的宿主可在命名客户端上自行设置。
    /// </para>
    /// </remarks>
    private static HttpMessageHandler CreateOAuth2PrimaryHandler(IServiceProvider serviceProvider)
    {
        var restrict = serviceProvider.GetService<IOptions<OAuth2Options>>()?.Value
        .RestrictOAuth2EndpointsToPublicAddresses == true;

#if NET6_0_OR_GREATER
        if (restrict)
        {
            return new SsrfSafeSocketsHttpHandler(
            serviceProvider.GetService<IIpAddressPolicy>() ?? new DefaultIpAddressPolicy());
        }
#endif

        _ = restrict;
        return new HttpClientHandler { AllowAutoRedirect = false };
    }

    /// <summary>
    /// 注册令牌管理器为单例生命周期。
    /// </summary>
    /// <typeparam name="TManager">令牌管理器实现类型，必须实现 <see cref="ITokenManager"/>（通常也应实现 <see cref="IUserTokenManager"/>）。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <param name="lifetime">注册生命周期，默认 <see cref="Microsoft.Extensions.DependencyInjection.ServiceLifetime.Singleton"/>。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null 时抛出。</exception>
    /// <remarks>
    /// <para>
    /// 令牌管理器是有状态组件（持有令牌缓存、单飞行锁、后台刷新定时器），其生命周期应与应用一致，
    /// 否则将破坏跨请求的令牌缓存与 single-flight 互斥。因此本方法默认强制 <see cref="Microsoft.Extensions.DependencyInjection.ServiceLifetime.Singleton"/>；
    /// 仅当你有充分理由（且能保证独立作用域内不共享缓存）时才可显式指定 <see cref="Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped"/>。
    /// </para>
    /// <para>同时注册为 <see cref="ITokenManager"/>；若 <typeparamref name="TManager"/> 实现 <see cref="IUserTokenManager"/>，
    /// 也会注册为 <see cref="IUserTokenManager"/>，确保按接口注入两处均解析到同一实例。</para>
    /// </remarks>
    public static IServiceCollection AddMudHttpTokenManager<
#if NET6_0_OR_GREATER
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
#endif
    TManager>(
    this IServiceCollection services,
    Microsoft.Extensions.DependencyInjection.ServiceLifetime lifetime = Microsoft.Extensions.DependencyInjection.ServiceLifetime.Singleton)
    where TManager : class, ITokenManager
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        // ITokenCache<T> 的 DI 回退注册（显式注册优先，自动桥接 ITokenStore）。
        services.TryAddTokenCacheStoreFallback();

        // B-1（诊断 B）：同类型重复注册会静默叠加（services.Add 非 TryAdd），登记后由启动期校验告警（EventId 195）。
        if (services.Any(d => d.ServiceType == typeof(TManager)))
            GetOrCreateTokenRegistrationDiagnostics(services).DuplicatedManagerTypes.Add(typeof(TManager));

        // 令牌管理器是有状态组件（持有令牌缓存、单飞行锁、后台刷新登记），
        // 三个服务类型必须解析到**同一实例**。此前三条注册均以 implementationType 描述，
        // MS.DI 的单例缓存键为 ServiceIdentifier（含 ServiceType），三条注册即三个独立实例，
        // 导致 ITokenManager 与 IUserTokenManager 分属两个缓存/两把锁/两份后台刷新登记，
        // 与本方法 XML 文档（上方 remarks）"确保按接口注入两处均解析到同一实例"的承诺矛盾。
        // 修正：具体类型注册一次，两个接口经工厂转发到同一实例。
        services.Add(new Microsoft.Extensions.DependencyInjection.ServiceDescriptor(typeof(TManager), typeof(TManager), lifetime));
        services.Add(new Microsoft.Extensions.DependencyInjection.ServiceDescriptor(
        typeof(ITokenManager), sp =>
        {
            // 只解析一次：Transient 生命周期下二次解析会产生两个实例。
            var manager = sp.GetRequiredService<TManager>();
            // 解析即校验"用户令牌缓存是否真的启用了加密"，未启用则发一次性显式告警。
            WarnIfUserTokenCacheIsPlaintext(sp, manager);
            return manager;
        }, lifetime));

        if (typeof(IUserTokenManager).IsAssignableFrom(typeof(TManager)))
        {
            services.Add(new Microsoft.Extensions.DependencyInjection.ServiceDescriptor(
            typeof(IUserTokenManager), sp =>
            {
                // 同 ITokenManager 通道：两条注入路径都可能被宿主使用，故两处都挂告警（内部幂等，只发一次）。
                var manager = sp.GetRequiredService<TManager>();
                WarnIfUserTokenCacheIsPlaintext(sp, manager);
                return manager;
            }, lifetime));
        }

        return services;
    }

    /// <summary>
    /// 已发出告警的管理器类型（每类型仅告警一次，避免 Scoped / Transient 生命周期下刷屏）。
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, byte> UserTokenCacheWarningsEmitted = new();

    /// <summary>
    /// 用户令牌管理器回退到<b>明文缓存</b>时的显式告警。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>问题</b>：未注入 <c>IEncryptionProvider</c> 时用户令牌静默以明文驻留内存，且无任何日志；
    /// 宿主即使注册了加密器，若其管理器的<b>公共</b>构造函数不接受 <c>IEncryptionProvider</c>，
    /// 容器也无法注入（基类的加密构造函数为 <c>protected</c>，仅派生类可转发）⇒ 加密"看似启用实则未生效"。
    /// </para>
    /// <para>
    /// <b>实现取舍</b>：以<b>实例状态</b>（<see cref="UserTokenManagerBase.UsesEncryptedCache"/>）判定，
    /// 而非反射构造函数签名 —— 后者在 AOT / 裁剪下需额外的 <c>DynamicallyAccessedMembers</c> 标注链，
    /// 且会产生"能接收但未注册"之类的误报。实例状态判定零误报且无反射。
    /// </para>
    /// <para>
    /// <b>自动启用说明</b>：只要派生管理器的公共构造函数接受 <c>IEncryptionProvider</c>，
    /// 容器的默认构造选择<b>本就会</b>注入它（基类已提供 <c>protected</c> 三元构造函数转发入口），
    /// 故本方法只负责诊断，不改变激活路径（避免引入 <c>ActivatorUtilities</c> 带来的裁剪风险）。
    /// </para>
    /// </remarks>
    private static void WarnIfUserTokenCacheIsPlaintext(IServiceProvider serviceProvider, ITokenManager manager)
    {
        // 仅对用户令牌管理器告警：租户令牌不走用户令牌缓存，加密与其无关（避免噪声）。
        if (manager is not UserTokenManagerBase userTokenManager || userTokenManager.UsesEncryptedCache)
            return;

        if (!UserTokenCacheWarningsEmitted.TryAdd(manager.GetType(), 0))
            return;

        var logger = serviceProvider.GetService<ILoggerFactory>()?.CreateLogger(manager.GetType());
        if (logger is null)
            return;

        if (serviceProvider.GetService<IEncryptionProvider>() is null)
        {
            MudHttpClientLog.UserTokenCachePlaintext(logger, manager.GetType().Name);
        }
        else
        {
            MudHttpClientLog.UserTokenCacheEncryptionIgnored(logger, manager.GetType().Name);
        }
    }

    /// <summary>
    /// SR-M6（P2.4，D9）注册令牌管理器查找注册表：401 恢复执行器按
    /// <see cref="TokenRecoveryContext.TokenManagerKey"/> 经 <see cref="ITokenManagerRegistry"/>
    /// 路由到正确的管理器实例（执行器跨应用共享场景的凭据错配防线）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="resolver">解析委托：键 → 令牌管理器；未知键返回 null（回退构造注入实例）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddTokenManagerRegistry(
    this IServiceCollection services,
    Func<string, ITokenManager?> resolver)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (resolver == null)
            throw new ArgumentNullException(nameof(resolver));

        // B-1 诊断 A：TryAdd 会静默丢弃后注册者，此处登记"被忽略"事实，由启动期校验告警（EventId 194）。
        NoteTokenManagerRegistryRegistrationSuppressed(services);
        services.TryAddSingleton<ITokenManagerRegistry>(new DelegateTokenManagerRegistry(resolver));
        return services;
    }

    /// <summary>
    /// B-1（诊断 C）：注册字典式 <see cref="TokenManagerKeyRegistry"/> 作为 <see cref="ITokenManagerRegistry"/>（下游私有注册表的官方替代）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">注册键 → 管理器映射的配置委托（可选；重复键在此阶段检出）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null。</exception>
    /// <remarks>
    /// <para>
    /// 注册表以 <see cref="TokenManagerKeyRegistry"/>（TryAdd）单例暴露，可直接解析后调用
    /// <see cref="TokenManagerKeyRegistry.Register(string, ITokenManager)"/>；
    /// <see cref="ITokenManagerRegistry"/> 经工厂转发到同一实例（两种解析路径同一对象）。
    /// </para>
    /// <para>
    /// 重复键按「记录 + 诊断 + 后键覆盖」处理（不在此处抛出），并自动挂接
    /// <see cref="AddMudHttpAppManagementStartupValidation"/> —— 启动期把重复键升级为
    /// Error 抛出（<c>MudHttpAppManagementOptions.AllowDuplicateTokenManagerKeys = false</c>，默认）
    /// 或降级 Warning（逃生开关）。
    /// </para>
    /// </remarks>
    public static IServiceCollection AddTokenManagerKeyRegistry(
    this IServiceCollection services,
    Action<TokenManagerKeyRegistry>? configure = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        NoteTokenManagerRegistryRegistrationSuppressed(services);
        services.TryAddSingleton(sp =>
        {
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Mud.HttpUtils.TokenManagerKeyRegistry");
            var registry = new TokenManagerKeyRegistry(
     throwOnDuplicateKey: false,
     duplicateKeyDiagnostics: message => logger?.LogWarning("{Message}", message));
            configure?.Invoke(registry);
            return registry;
        });
        services.TryAddSingleton<ITokenManagerRegistry>(sp => sp.GetRequiredService<TokenManagerKeyRegistry>());

        // 启动期升级出口（默认 Error 抛出 / 逃生开关 Warning）。
        services.AddMudHttpAppManagementStartupValidation();
        return services;
    }

    /// <summary>
    /// B-1（诊断 A）：登记「<see cref="ITokenManagerRegistry"/> 已注册、本次注册被 TryAdd 忽略」的事实
    /// （注册期无日志器，交由启动期校验输出 EventId 194 告警）。
    /// </summary>
    private static void NoteTokenManagerRegistryRegistrationSuppressed(IServiceCollection services)
    {
        if (!services.Any(d => d.ServiceType == typeof(ITokenManagerRegistry)))
            return;

        GetOrCreateTokenRegistrationDiagnostics(services).RegistryRegistrationSuppressed = true;
    }

    /// <summary>
    /// B-1（诊断 A/B）：注册期诊断事实的按容器暂存（随 <see cref="IServiceCollection"/> 隔离，不跨容器污染）。
    /// </summary>
    private static TokenManagerRegistrationDiagnostics GetOrCreateTokenRegistrationDiagnostics(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ImplementationInstance is TokenManagerRegistrationDiagnostics existing)
                return existing;
        }

        var created = new TokenManagerRegistrationDiagnostics();
        services.AddSingleton(created);
        return created;
    }

    /// <summary>
    /// <see cref="ITokenCache{T}"/> 的 DI 回退注册（<b>ITokenStore 自动桥接</b>，消除"手动桥接"暗门）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>装配语义（评审修订，2026-10-13）</b>：<c>AddMudHttpTokenManager&lt;T&gt;</c> 只注册管理器本身，
    /// 缓存经构造注入 <see cref="ITokenCache{T}"/>（<c>TokenManagerBase</c> 的缓存构造函数）——
    /// 因此自动桥接的落点是 <b>DI 回退注册</b>，而非"装配链内部包装"。
    /// </para>
    /// <para>
    /// <b>解析期决策（TryAdd 保证显式注册优先、与顺序无关）</b>：
    /// <list type="number">
    /// <item><description>宿主显式注册 <see cref="ITokenCache{T}"/> → 本回退不生效（显式优先，行为不变）；</description></item>
    /// <item><description>未显式注册缓存但注册了 store
    /// （<see cref="ITokenStore"/> / <see cref="IEncryptedTokenStore"/> → 租户维度，
    /// <see cref="IUserTokenStore"/> → 用户维度）→ 用既有便捷工厂
    /// <c>TokenStoreBackedTokenCache&lt;T&gt;.CreateForCredentialToken / CreateForUserTokenInfo</c> 自动桥接；</description></item>
    /// <item><description>两者皆无 → 维持现状语义：租户维度给 <c>ConcurrentDictionaryTokenCache</c>、
    /// 用户维度给 <c>MemoryCacheTokenCache</c>（有 <c>IEncryptionProvider</c> 时按
    /// <c>UserTokenManagerBase</c> 内建口径包 <c>EncryptedTokenCache</c>），
    /// 与管理器"内建内存缓存"行为一致。</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>生命周期 = Transient（实施修正，与评审修订的 TryAddSingleton 的差异）</b>：
    /// <see cref="ITokenCache{T}"/> 的缓存键为作用域键（<c>ScopeKeyBuilder</c>），<b>不含管理器身份</b> ——
    /// 若以 Singleton 产出单个共享实例，多个令牌管理器会共写同一键（如 <c>"default"</c>），
    /// 造成跨管理器令牌串扰（安全问题）。Transient 使<b>每个管理器实例持各自缓存</b>，
    /// 与"内建缓存"的隔离语义一致；store 侧的键命名空间由 storeKeyMapper / 各自 store 负责
    /// （与手动桥接路径的既有约定相同）。
    /// </para>
    /// <para>
    /// 自动桥接仅作用于<b>经构造注入</b> <see cref="ITokenCache{T}"/> 的管理器；
    /// 使用内建缓存（公共构造函数不接受缓存）的管理器不会消费本回退。
    /// </para>
    /// </remarks>
    private static void TryAddTokenCacheStoreFallback(this IServiceCollection services)
    {
        services.TryAdd(ServiceDescriptor.Describe(
        typeof(ITokenCache<CredentialToken>),
        sp => ResolveCredentialTokenCacheFallback(sp),
        ServiceLifetime.Transient));

        services.TryAdd(ServiceDescriptor.Describe(
        typeof(ITokenCache<UserTokenInfo>),
        sp => ResolveUserTokenCacheFallback(sp),
        ServiceLifetime.Transient));
    }

    /// <summary>
    /// B-2：租户维度（<see cref="CredentialToken"/>）回退缓存的解析期决策。
    /// </summary>
    private static ITokenCache<CredentialToken> ResolveCredentialTokenCacheFallback(IServiceProvider serviceProvider)
    {
        // IUserTokenStore 的无 userId 成员语义未定义（IUserTokenStore 契约规则 / C7），不得用于租户维度。
        var store = serviceProvider.GetService<ITokenStore>() ?? serviceProvider.GetService<IEncryptedTokenStore>();
        if (store != null && store is not IUserTokenStore)
        {
            var logger = CreateTokenStoreAutoBridgeLogger(serviceProvider);
            if (logger != null)
                MudHttpClientLog.TokenStoreAutoBridged(logger, store.GetType().Name);
            return TokenStoreBackedTokenCache<CredentialToken>.CreateForCredentialToken(store, logger: logger);
        }

        // 两者皆无：维持现状（管理器内建内存缓存同款实现）。
        return new ConcurrentDictionaryTokenCache<CredentialToken>();
    }

    /// <summary>
    /// B-2：用户维度（<see cref="UserTokenInfo"/>）回退缓存的解析期决策。
    /// </summary>
    private static ITokenCache<UserTokenInfo> ResolveUserTokenCacheFallback(IServiceProvider serviceProvider)
    {
        var userStore = serviceProvider.GetService<IUserTokenStore>();
        if (userStore != null)
        {
            var logger = CreateTokenStoreAutoBridgeLogger(serviceProvider);
            if (logger != null)
                MudHttpClientLog.TokenStoreAutoBridged(logger, userStore.GetType().Name);
            return TokenStoreBackedTokenCache<UserTokenInfo>.CreateForUserTokenInfo(userStore, logger: logger);
        }

        // 两者皆无：维持现状 —— 与 UserTokenManagerBase 内建口径一致
        //（MemoryCacheTokenCache；有 IEncryptionProvider 时包 EncryptedTokenCache）。
        var options = serviceProvider.GetService<IOptions<UserTokenCacheOptions>>()?.Value ?? new UserTokenCacheOptions();
        var encryption = serviceProvider.GetService<IEncryptionProvider>();
        if (encryption != null)
        {
            var stringCache = new MemoryCacheTokenCache<string>(
            options.SizeLimit, options.CleanupIntervalSeconds, options.CompactionPercentage);
            return new EncryptedTokenCache<UserTokenInfo>(stringCache, encryption);
        }

        return new MemoryCacheTokenCache<UserTokenInfo>(
        options.SizeLimit, options.CleanupIntervalSeconds, options.CompactionPercentage);
    }

    private static ILogger? CreateTokenStoreAutoBridgeLogger(IServiceProvider serviceProvider)
    => serviceProvider.GetService<ILoggerFactory>()?.CreateLogger("Mud.HttpUtils.TokenStoreAutoBridge");

    /// <summary>
    /// 以委托方式注册令牌恢复选项（AOT 安全入口：无反射、无 <c>Requires*</c> 标注）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">选项配置委托。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpTokenRecovery(
        this IServiceCollection services, Action<TokenRecoveryOptions> configure)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));

        services.Configure(configure);
        // 注册校验器，在选项绑定时验证 RecoveryMaxRetries 和 TokenScheme 的取值范围
        services.TryAddSingleton<IValidateOptions<TokenRecoveryOptions>, TokenRecoveryOptionsValidator>();
        return services;
    }

    /// <summary>
    /// 从 IConfiguration 绑定令牌恢复配置（AOT 安全：内部走纯 DTO 投影，对外无 <c>Requires*</c> 标注）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 绑定面收敛为 <see cref="TokenRecoveryConfiguration"/>（纯 DTO：基元 / 字符串 / 枚举），
    /// 使消费方启用配置绑定源生成器后不再产生不可抑制的 SYSLIB1100/1101 诊断
    /// （<see cref="TokenRecoveryOptions.TokenInvalidationDetector"/> 为接口类型属性，不可参与绑定，
    /// 属编程式注入面）。DTO 与选项基元成员逐字段同名同默认值，非法值仍经 setter 校验抛错。
    /// </para>
    /// <para>
    /// 热更新：显式挂接配置变更令牌源（<see cref="TokenRecoveryConfigurationChangeTokenSource"/>）——
    /// <c>Configure(Action)</c> 自身不带 reload token，不挂则配置变更不会触发委托重跑、
    /// <see cref="Microsoft.Extensions.Options.IOptionsMonitor{TokenRecoveryOptions}.CurrentValue"/> 停留旧值。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="sectionPath">配置节点路径，默认 <see cref="TokenRecoveryOptions.SectionName"/>。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Microsoft.Extensions.Configuration.ConfigurationBinder", "IL2026:RequiresUnreferencedCode",
        Justification = "绑定面为纯 DTO（TokenRecoveryConfiguration，仅基元/字符串/枚举成员）。Get<T>() 的反射绑定在库内收敛，诊断不流向调用方；调用方无 Requires 标注。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode",
        Justification = "同上：绑定面为纯 DTO，反射绑定在库内收敛，不流向调用方。")]
#endif
    public static IServiceCollection AddMudHttpTokenRecoveryFromConfiguration(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionPath = TokenRecoveryOptions.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        services.AddMudHttpTokenRecovery(o =>
        {
            var dto = configuration.GetSection(sectionPath).Get<TokenRecoveryConfiguration>();
            if (dto != null)
                o.Apply(dto);
        });

        // 热更新闭合：配置变更 ⇒ 令牌源失效 ⇒ 委托重跑（重新读 DTO 并 Apply）。
        services.AddSingleton<IOptionsChangeTokenSource<TokenRecoveryOptions>>(
            new TokenRecoveryConfigurationChangeTokenSource(configuration));

        // 注册 TokenRecoveryOptions 为可解析服务（使旧构造函数兼容），
        // 但 TokenRecoveryDelegatingHandler / TokenRecoveryExecutor 的 IOptionsMonitor 重载
        // 直接从 DI 解析 IOptionsMonitor<TokenRecoveryOptions>，实现热更新。
        // 使用 TryAddSingleton 避免覆盖已注册的 TokenRecoveryOptions
        services.TryAddSingleton(resolver => resolver.GetRequiredService<IOptions<TokenRecoveryOptions>>().Value);
        return services;
    }

    /// <summary>
    /// 令牌恢复配置的变更令牌源：以 <see cref="IConfiguration.GetReloadToken"/> 驱动
    /// <see cref="TokenRecoveryOptions"/> 的默认选项在配置变更时重建（补齐 DTO 投影路径的热更新闭环）。
    /// </summary>
    private sealed class TokenRecoveryConfigurationChangeTokenSource : IOptionsChangeTokenSource<TokenRecoveryOptions>
    {
        private readonly IConfiguration _configuration;

        public TokenRecoveryConfigurationChangeTokenSource(IConfiguration configuration)
            => _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

        public string? Name => Options.DefaultName;

        public IChangeToken GetChangeToken() => _configuration.GetReloadToken();
    }

    /// <summary>
    /// 从 IConfiguration 绑定用户令牌缓存配置。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="sectionPath">配置节点路径，默认 <see cref="UserTokenCacheOptions.SectionName"/>。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
#if NET6_0_OR_GREATER
    [RequiresUnreferencedCode("IConfiguration 绑定使用反射。AOT 场景请改用委托式重载或编程式配置。")]
#endif
#if NET7_0_OR_GREATER
    [RequiresDynamicCode("IConfiguration 绑定使用运行时反射，Native AOT 不支持。AOT 场景请改用委托式重载。")]
#endif
    public static IServiceCollection AddMudHttpUserTokenCacheFromConfiguration(
    this IServiceCollection services,
    IConfiguration configuration,
    string sectionPath = UserTokenCacheOptions.SectionName)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        services.Configure<UserTokenCacheOptions>(configuration.GetSection(sectionPath));
        return services;
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// 注册 JSON 序列化上下文（支持 Native AOT），将消费方 <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>
    /// 合并到全局 <see cref="JsonSerializerOptions"/> 中。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 此扩展方法封装了 <c>services.Configure&lt;JsonSerializerOptions&gt;(o =&gt; o.TypeInfoResolver = JsonTypeInfoResolver.Combine(o.TypeInfoResolver, context))</c>，
    /// 避免每个消费方手写 Combine 逻辑。
    /// </para>
    /// <para>
    /// 库内置 <see cref="HttpContentSerializerFactory"/> 会自动读取 <c>IOptions&lt;JsonSerializerOptions&gt;</c>
    /// 中的 <c>TypeInfoResolver</c>，并与库内置 <c>MudHttpJsonContext.Default</c> 合并。
    /// </para>
    /// <para>
    /// 亦可使用 <see cref="AddMudHttpContentSerializer"/> 直接注册带 context 的 <see cref="IHttpContentSerializer"/>，
    /// 无需经过 <c>IOptions&lt;JsonSerializerOptions&gt;</c> 间接配置。
    /// </para>
    /// <para>
    /// <b>多目标框架守卫</b>：<see cref="System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver"/> 仅在 .NET 8+ 存在。
    /// 消费方调用此方法时须用 <c>#if NET8_0_OR_GREATER</c> 包裹：
    /// <code>
    /// #if NET8_0_OR_GREATER
    /// services.AddMudHttpClientJsonContext(FeishuJsonContext.Default);
    /// #endif
    /// </code>
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="context">消费方的 JSON 序列化上下文（由 <c>HttpJsonContextScaffolder</c> 产出或手写）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpClientJsonContext(
    this IServiceCollection services,
    System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver context)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        services.Configure<JsonSerializerOptions>(o =>
        {
            o.TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(o.TypeInfoResolver, context);
        });
        return services;
    }

    /// <summary>
    /// 将多个 <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> 合并进全局
    /// <see cref="JsonSerializerOptions"/>（按传入顺序 Combine，<b>后者优先</b>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 面向「官方上下文 → 用户上下文」的多上下文合并链：一次表达完整链，<b>参数顺序即优先级
    /// （后者覆盖前者对同一类型的定义）</b>——实现上把每个新上下文前置到既有 resolver 链首
    /// （<c>Combine(新, 既有)</c>，链上首个非 null 命中者胜）。
    /// </para>
    /// <para>
    /// <b>JIT 下的反射兜底口径</b>：缺失反射兜底时，未被任何 context 覆盖的类型在 net8+ 上会抛
    /// <see cref="NotSupportedException"/>（源生成 resolver 不含该类型即失败），而低 TFM 行为可能不一致。
    /// 需要兜底的宿主应额外注册反射回退 resolver（如 <c>DefaultJsonTypeInfoResolver</c>）作为链尾，
    /// 或确保全部参与序列化的类型都被至少一个 context 覆盖。
    /// </para>
    /// <para>
    /// <b>多目标框架守卫</b>：<see cref="System.Text.Json.Serialization.JsonSerializerContext"/> 仅在 .NET 8+ 存在。
    /// 消费方调用此方法时须用 <c>#if NET8_0_OR_GREATER</c> 包裹。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="contexts">按优先级从低到高排列的 JSON 序列化上下文集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 或含 null 元素时抛出。</exception>
    public static IServiceCollection AddMudHttpClientJsonContexts(
        this IServiceCollection services,
        params System.Text.Json.Serialization.JsonSerializerContext[] contexts)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (contexts == null)
            throw new ArgumentNullException(nameof(contexts));

        foreach (var context in contexts)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(contexts), "上下文中不允许 null 元素。");

            services.Configure<JsonSerializerOptions>(o =>
            {
                // 前置而非追加：后传入的上下文在链首，对同一类型覆盖先传入者（"后者优先"）。
                o.TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(context, o.TypeInfoResolver);
            });
        }

        return services;
    }

    /// <summary>
    /// 直接注册带 <see cref="System.Text.Json.Serialization.JsonSerializerContext"/> 的 <see cref="IHttpContentSerializer"/>，
    /// 替代 <see cref="AddMudHttpClientJsonContext"/> 的间接配置方式。供生成类场景更直观地注入序列化器。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 此方法直接注册 <see cref="IHttpContentSerializer"/>，内部经由 <see cref="HttpContentSerializerFactory.CreateDefault"/>
    /// 合并消费方 context resolver 与库内置 <c>MudHttpJsonContext.Default</c>。
    /// </para>
    /// <para>
    /// 与 <see cref="AddMudHttpClientJsonContext"/> 的区别：后者通过 <c>IOptions&lt;JsonSerializerOptions&gt;</c> 间接配置 resolver，
    /// 而此方法直接创建带 context 的序列化器实例，语义更直观，且不依赖 <c>IOptions&lt;JsonSerializerOptions&gt;</c> 中间层。
    /// </para>
    /// <para>
    /// <b>多目标框架守卫</b>：<see cref="System.Text.Json.Serialization.JsonSerializerContext"/> 仅在 .NET 8+ 存在。
    /// 消费方调用此方法时须用 <c>#if NET8_0_OR_GREATER</c> 包裹。
    /// </para>
    /// </remarks>
    /// <param name="services">服务集合。</param>
    /// <param name="context">消费方的 JSON 序列化上下文（由 <c>HttpJsonContextScaffolder</c> 产出或手写）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpContentSerializer(
    this IServiceCollection services,
    System.Text.Json.Serialization.JsonSerializerContext context)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        services.TryAddSingleton<IHttpContentSerializer>(_ =>
        HttpContentSerializerFactory.CreateDefault(context.Options, context));
        return services;
    }
#endif

    /// <summary>
    /// 注册源生成的 API 客户端基础设施（AOT 安全，无反射回退）。
    /// </summary>
    /// <typeparam name="T">标记了 <c>[HttpClientApi]</c> 特性的接口类型。</typeparam>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">Named HttpClient 的名称。</param>
    /// <param name="configureHttpClient">配置 HttpClient 的委托（可选）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <remarks>
    /// <para>
    /// 此方法为 <b>AOT 严格生成优先</b>入口，不标注 <c>[RequiresUnreferencedCode]</c>，
    /// 不使用反射回退。注册的基础设施包括：
    /// <list type="bullet">
    /// <item><description><see cref="IEnhancedHttpClient"/>（经 IHttpClientFactory 创建）</description></item>
    /// <item><description><see cref="IBaseHttpClient"/>（指向 IEnhancedHttpClient）</description></item>
    /// <item><description><see cref="IHttpContentSerializer"/>（SystemTextJsonContentSerializer）</description></item>
    /// <item><description><see cref="IHttpRequestExecutor"/>（DefaultHttpRequestExecutor）</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>注意</b>：此方法仅注册基础设施。<typeparamref name="T"/> 的实际实现注册由源生成器
    /// 自动生成的 <c>AddWebApiHttpClient()</c> 方法完成。使用方式：
    /// <code>
    /// services.AddMudHttpGeneratedClient&lt;IUserApi&gt;("default", c => c.BaseAddress = new Uri("https://api.example.com"));
    /// services.AddWebApiHttpClient(); // 源生成器自动生成
    /// </code>
    /// </para>
    /// <para>
    /// 解析 API 客户端时使用 <see cref="RestService.ForGenerated{T}(IServiceProvider)"/>：
    /// <code>
    /// var userApi = RestService.ForGenerated&lt;IUserApi&gt;(serviceProvider);
    /// </code>
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    public static IServiceCollection AddMudHttpGeneratedClient<T>(
    this IServiceCollection services,
    string clientName,
    Action<HttpClient>? configureHttpClient = null) where T : class
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentNullException(nameof(clientName));

        // 注册 HttpClient 基础设施（复用 AddMudHttpClient 的基础设施注册逻辑，
        // 包括 IEnhancedHttpClient / IBaseHttpClient / IHttpContentSerializer / IHttpRequestExecutor 等）
        services.AddMudHttpClient(clientName, configureHttpClient, setAsDefault: true);

        return services;
    }

    /// <summary>
    /// 手动校验多应用管理接线完整性（供 netstandard2.0 宿主与单元测试调用）。
    /// </summary>
    /// <param name="serviceProvider">服务提供者。</param>
    /// <exception cref="InvalidOperationException">接线不完整时抛出，消息列出缺失项与修复指引。</exception>
    /// <remarks>
    /// <para>
    /// 检查项：
    /// <list type="bullet">
    /// <item><description><see cref="IAppContextHolder"/> 是否注册（缺失则 per-app 弹性隔离不可用）</description></item>
    /// <item><description><see cref="IAppManager{IMudAppContext}"/> 是否注册（缺失则应用切换不可用）</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// .NET 6+ 宿主可通过 <c>ValidateOnStart</c> 自动执行；netstandard2.0 宿主需在启动后手动调用本方法。
    /// </para>
    /// </remarks>
    public static void ValidateMudHttpAppManagement(this IServiceProvider serviceProvider)
    {
        if (serviceProvider == null)
            throw new ArgumentNullException(nameof(serviceProvider));

        var errors = new List<string>();

        // 检查 IAppContextHolder
        var appContextHolder = serviceProvider.GetService<IAppContextHolder>();
        if (appContextHolder == null)
        {
            errors.Add(
            "IAppContextHolder 未注册。多应用/多租户场景下必须注册，" +
            "请调用 services.AddMudHttpAppContextHolder() 或使用配置入口 AddMudHttpClientsFromConfiguration 自动补齐。");
        }

        // 检查 IAppManager<IMudAppContext>
        var appManager = serviceProvider.GetService<IAppManager<IMudAppContext>>();
        if (appManager == null)
        {
            errors.Add(
            "IAppManager<IMudAppContext> 未注册。应用切换（UseApp/BeginScope）依赖此服务，" +
            "请注册 DefaultAppManager<IMudAppContext> 或自定义实现。");
        }

        // 检查 IAppAccessAuthorizer（多租户场景必须）
        var authorizer = serviceProvider.GetService<IAppAccessAuthorizer>();
        if (authorizer == null)
        {
            errors.Add(
            "IAppAccessAuthorizer 未注册。多租户场景下必须注册授权器以防止跨租户越权，" +
            "请调用 services.AddSingleton<IAppAccessAuthorizer, YourAuthorizer>()。");
        }

        // B-1（诊断 C）：TokenManagerKeyRegistry 重复键检查 —— 默认 Error（随本次校验一起抛出），
        // 逃生开关（AllowDuplicateTokenManagerKeys = true）降级为 Warning。
        if (serviceProvider.GetService<ITokenManagerRegistry>() is TokenManagerKeyRegistry keyRegistry && keyRegistry.DuplicateKeys.Count > 0)
        {
            var duplicateKeyMessage =
            "TokenManagerKeyRegistry 存在重复令牌管理器键（序数比较）：" +
            string.Join(", ", keyRegistry.DuplicateKeys.OrderBy(k => k, StringComparer.Ordinal).Select(k => AppKeyValidator.ToSafeText(k))) +
            "。重复键会让 Resolve 命中错误的管理器、errcode 令牌自愈静默失效；请改用唯一键，" +
            "或有意按「后键覆盖」复用键时设置 MudHttpAppManagementOptions.AllowDuplicateTokenManagerKeys = true。";

            var allowDuplicates = serviceProvider.GetService<IOptions<MudHttpAppManagementOptions>>()?.Value?.AllowDuplicateTokenManagerKeys == true;
            if (allowDuplicates)
            {
                serviceProvider.GetService<ILoggerFactory>()
                ?.CreateLogger("Mud.HttpUtils.HttpClientServiceCollectionExtensions")
                ?.LogWarning("{Message}", duplicateKeyMessage);
            }
            else
            {
                errors.Add(duplicateKeyMessage);
            }
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
            "多应用管理接线不完整：\n" + string.Join("\n", errors.Select((e, i) => $" {i + 1}. {e}")));
        }

        // 治理方案 S0-3：已注册但未接入管理器管线的存储注册检查 —— 以 Warning 提示（不是错误：宿主可能确实在自建流水线中使用它）。
        WarnIfUnusedTokenStoreRegistered(serviceProvider);
    }

    /// <summary>
    /// 检测「已注册令牌存储（持久化 SPI）但未接入自动桥接」的状态并给出指引（EventId 191，Warning）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 自动桥接（<see cref="TryAddTokenCacheStoreFallback"/>）落地后，"注册了 store 但未桥接"
    /// 只剩两种情形：① 宿主<b>显式</b>注册了 <c>ITokenCache&lt;T&gt;</c>（显式优先，覆盖自动桥接），
    /// store 由宿主自理；② 容器中解析不到任何 <c>ITokenCache&lt;T&gt;</c>（自动桥接未落地）。
    /// 该状态意味着持久化能力被静默旁路，属配置错误信号 ⇒ 以 <b>Warning</b> 提示（按成因参数化区分两者）。
    /// 若解析到的缓存已是 <c>TokenStoreBackedTokenCache&lt;T&gt;</c>（自动/手动桥接均已接入）则不提示。
    /// </para>
    /// <para>刻意不抛异常：显式注册是宿主的有意行为，仅提示不阻断。</para>
    /// </remarks>
    private static void WarnIfUnusedTokenStoreRegistered(IServiceProvider serviceProvider)
    {
        string? registeredStoreName;
        string? cause;
        try
        {
            registeredStoreName = serviceProvider.GetService<ITokenStore>()?.GetType().Name
            ?? serviceProvider.GetService<IEncryptedTokenStore>()?.GetType().Name;
            registeredStoreName ??= serviceProvider.GetService<IUserTokenStore>()?.GetType().Name;

            if (registeredStoreName is null)
                return;

            var credentialCache = serviceProvider.GetService<ITokenCache<CredentialToken>>();
            var userCache = serviceProvider.GetService<ITokenCache<UserTokenInfo>>();

            // 已桥接（自动桥接 / 手动桥接）⇒ 无需提示。
            if (credentialCache is TokenStoreBackedTokenCache<CredentialToken>
            || userCache is TokenStoreBackedTokenCache<UserTokenInfo>)
                return;

            // 成因区分：解析到非桥接的 ITokenCache<T> 实现 ⇒ 显式覆盖；否则 ⇒ 无缓存消费解析。
            cause = credentialCache != null || userCache != null
            ? "宿主显式注册了 ITokenCache<T>（显式注册优先，自动桥接不生效）"
            : "容器中解析不到 ITokenCache<T>（自动桥接未落地）";
        }
        catch
        {
            // 存储解析失败不应让"接线自检"本身成为故障源。
            return;
        }

        // 注意：HttpClientServiceCollectionExtensions 是静态类，不能作为泛型类型参数，故用字符串类别。
        // 类别名沿用本扩展的命名空间（与其它库内日志口径一致）。
        var logger = serviceProvider.GetService<ILoggerFactory>()
        ?.CreateLogger("Mud.HttpUtils.HttpClientServiceCollectionExtensions");
        if (logger is null)
            return;

        MudHttpClientLog.TokenStoreRegistrationIgnored(logger, registeredStoreName!, cause!);
    }

    /// <summary>
    /// 把多应用管理接线自检挂接为启动期托管服务，使 <see cref="MudHttpAppManagementOptions"/>
    /// 的三个开关（<c>RequireAppContextHolder</c> / <c>RequireAppManager</c> / <c>RequireAppAccessAuthorizer</c>）
    /// 与 <c>RegisteredAppKeys</c> 真正被消费。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException">参数为 null 时抛出。</exception>
    /// <remarks>
    /// <para>
    /// 与 <see cref="ValidateMudHttpAppManagement"/>（手动调用、三项全为必需、缺失即抛）不同，
    /// 本方法按 <see cref="MudHttpAppManagementOptions"/> 的开关决定「阻断启动」还是「仅记 Warning」，
    /// 便于单应用宿主与多租户宿主各取所需。
    /// </para>
    /// <para>
    /// 已由 <c>AddMudHttpClientsFromConfiguration</c> 自动挂接。
    /// </para>
    /// </remarks>
    public static IServiceCollection AddMudHttpAppManagementStartupValidation(this IServiceCollection services)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        services.AddOptions<MudHttpAppManagementOptions>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, AppManagementStartupValidator>());
        return services;
    }
}
