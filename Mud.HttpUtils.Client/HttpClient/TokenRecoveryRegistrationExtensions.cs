// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>提供令牌恢复的 DI 注册入口。</summary>
/// <remarks>
/// 提供 Handler 形态与 EnhancedClient 形态两种接入：单应用可用 Handler 管道，多应用必须用 EnhancedClient 形态，
/// 否则会撞上 <see cref="ITokenManager"/> 与 HttpClient 的循环依赖。
/// 注册均以 TryAdd 语义进行，可与下游手工注册共存；实例经工厂委托构造，避免构造函数二义性。
/// </remarks>
public static class TokenRecoveryRegistrationExtensions
{
    /// <summary>注册 <see cref="TokenRecoveryExecutor"/>。</summary>
    /// <param name="services">服务集合。</param>
    /// <param name="disableUserTokenInference">
    /// 置 <c>true</c> 时不注入 <see cref="IUserTokenManager"/> 与
    /// <see cref="ICurrentUserContext"/>：恢复链路只按租户级令牌工作，不推断用户级刷新。
    /// </param>
    /// <returns>服务集合，用于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 为 null。</exception>
    public static IServiceCollection AddTokenRecoveryExecutor(
    this IServiceCollection services,
    bool disableUserTokenInference = false)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        // 确保 IOptionsMonitor<TokenRecoveryOptions> 可解析（AddOptions 幂等）。
        services.AddOptions<TokenRecoveryOptions>();
        services.TryAddSingleton<IValidateOptions<TokenRecoveryOptions>, TokenRecoveryOptionsValidator>();
        services.TryAddSingleton(sp => CreateExecutor(sp, disableUserTokenInference));
        return services;
    }

    /// <summary>把令牌恢复挂入命名客户端的 Handler 管道。</summary>
    /// <param name="builder">命名客户端构建器。</param>
    /// <param name="disableUserTokenInference">禁用用户级令牌推断，见 <see cref="AddTokenRecoveryExecutor"/>。</param>
    /// <returns>客户端构建器，用于链式调用。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> 为 null。</exception>
    /// <remarks>仅适用于单应用或无循环依赖场景；多应用请用 EnhancedClient 形态。</remarks>
    public static IHttpClientBuilder AddTokenRecoveryHandler(
    this IHttpClientBuilder builder,
    bool disableUserTokenInference = false)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        builder.Services.AddOptions<TokenRecoveryOptions>();
        builder.Services.TryAddSingleton<IValidateOptions<TokenRecoveryOptions>, TokenRecoveryOptionsValidator>();

        return builder.AddHttpMessageHandler(sp => disableUserTokenInference
        ? new TokenRecoveryDelegatingHandler(
        sp.GetRequiredService<ITokenManager>(),
        sp.GetRequiredService<IOptionsMonitor<TokenRecoveryOptions>>(),
        sp.GetService<ILogger<TokenRecoveryDelegatingHandler>>(),
        sp.GetService<IAppContextHolder>(),
        sp.GetService<MudMultiTenantOptions>())
        : new TokenRecoveryDelegatingHandler(
        sp.GetRequiredService<ITokenManager>(),
        sp.GetService<IUserTokenManager>(),
        sp.GetService<ICurrentUserContext>(),
        sp.GetRequiredService<IOptionsMonitor<TokenRecoveryOptions>>(),
        sp.GetService<ILogger<TokenRecoveryDelegatingHandler>>(),
        sp.GetService<ITokenManagerRegistry>(),
        sp.GetService<IAppContextHolder>(),
        sp.GetService<MudMultiTenantOptions>()));
    }

    /// <summary>
    /// G4：EnhancedClient 形态——为指定命名客户端登记"带令牌恢复"的创建委托
    /// （写入既有 <see cref="EnhancedHttpClientFactoryOptions.ClientFactories"/> 委托表，
    /// 之后 <see cref="IEnhancedHttpClientFactory.CreateClient"/> 返回的即带恢复能力的客户端）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">命名客户端名称。</param>
    /// <param name="disableUserTokenInference">禁用用户级令牌推断（见 <see cref="AddTokenRecoveryExecutor"/>）。默认 <c>false</c>。</param>
    /// <param name="options">该客户端的可选配置（为 null 时使用默认 <see cref="EnhancedHttpClientOptions"/>）。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 或 <paramref name="clientName"/> 为 null/空白。</exception>
    /// <remarks>多应用场景请优先使用本方法（Handler 形态会撞循环依赖）。执行器以 <c>TryAdd</c> 注册，与下游手工注册共存。</remarks>
    public static IServiceCollection AddTokenRecoveryClient(
    this IServiceCollection services,
    string clientName,
    bool disableUserTokenInference = false,
    EnhancedHttpClientOptions? options = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentException("客户端名称不能为 null 或空白。", nameof(clientName));

        services.AddTokenRecoveryExecutor(disableUserTokenInference);
        services.Configure<EnhancedHttpClientFactoryOptions>(factoryOptions =>
        {
            factoryOptions.ClientFactories[clientName] =
     sp => CreateTokenRecoveryClientCore(sp, clientName, sp.GetRequiredService<TokenRecoveryExecutor>(), options);
        });

        return services;
    }

    /// <summary>
    /// G4：EnhancedClient 形态——使用下游自行构造的 <see cref="TokenRecoveryExecutor"/>
    /// （对齐"下游手工 new + 传 null"的既有接入方式，但不再需要手工拼装客户端）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="clientName">命名客户端名称。</param>
    /// <param name="executor">令牌恢复执行器（下游自行装配）。</param>
    /// <param name="options">该客户端的可选配置。</param>
    /// <returns>服务集合（链式调用）。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> / <paramref name="executor"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="clientName"/> 为 null 或空白。</exception>
    public static IServiceCollection AddTokenRecoveryClient(
    this IServiceCollection services,
    string clientName,
    TokenRecoveryExecutor executor,
    EnhancedHttpClientOptions? options = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentException("客户端名称不能为 null 或空白。", nameof(clientName));
        if (executor == null)
            throw new ArgumentNullException(nameof(executor));

        // TryAdd：下游可能已手工 AddSingleton<TokenRecoveryExecutor>，不得产生双实例。
        services.TryAddSingleton(executor);
        services.Configure<EnhancedHttpClientFactoryOptions>(factoryOptions =>
        {
            factoryOptions.ClientFactories[clientName] =
     sp => CreateTokenRecoveryClientCore(sp, clientName, executor, options);
        });

        return services;
    }

    /// <summary>直接创建带令牌恢复能力的客户端。</summary>
    /// <param name="factory">客户端工厂，本方法不改动其缓存。</param>
    /// <param name="serviceProvider">服务提供程序，用于解析 <see cref="IHttpClientFactory"/> 与可选加密提供器。</param>
    /// <param name="clientName">命名客户端名称。</param>
    /// <param name="executor">令牌恢复执行器。</param>
    /// <param name="options">该客户端的可选配置。</param>
    /// <returns>带 401 与业务错误码恢复能力的 <see cref="IEnhancedHttpClient"/> 实例，由调用方持有。</returns>
    /// <exception cref="ArgumentNullException">任一必填参数为 null。</exception>
    /// <remarks>
    /// 以扩展方法提供而非接口成员：<see cref="TokenRecoveryExecutor"/> 位于本包，接口无法声明该形参，
    /// 且向既有接口加成员会破坏实现方。
    /// </remarks>
    public static IEnhancedHttpClient CreateTokenRecoveryClient(
    this IEnhancedHttpClientFactory factory,
    IServiceProvider serviceProvider,
    string clientName,
    TokenRecoveryExecutor executor,
    EnhancedHttpClientOptions? options = null)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        return CreateTokenRecoveryClientCore(serviceProvider, clientName, executor, options);
    }

    private static IEnhancedHttpClient CreateTokenRecoveryClientCore(
    IServiceProvider serviceProvider,
    string clientName,
    TokenRecoveryExecutor executor,
    EnhancedHttpClientOptions? options)
    {
        if (serviceProvider == null)
            throw new ArgumentNullException(nameof(serviceProvider));
        if (executor == null)
            throw new ArgumentNullException(nameof(executor));

        return new TokenRecoveryEnhancedClient(
        serviceProvider.GetRequiredService<IHttpClientFactory>(),
        clientName,
        executor,
        serviceProvider.GetService<IEncryptionProvider>(),
        options);
    }

    private static TokenRecoveryExecutor CreateExecutor(IServiceProvider sp, bool disableUserTokenInference)
    {
        var optionsMonitor = sp.GetRequiredService<IOptionsMonitor<TokenRecoveryOptions>>();
        var logger = sp.GetService<ILogger<TokenRecoveryExecutor>>();
        var holder = sp.GetService<IAppContextHolder>();
        var multiTenant = sp.GetService<MudMultiTenantOptions>();

        // 禁用用户级推断 ⇒ 走"仅租户级"构造（等价于下游手工 new 并传 null 的 语义）。
        return disableUserTokenInference
        ? new TokenRecoveryExecutor(
        sp.GetRequiredService<ITokenManager>(), optionsMonitor, logger, holder, multiTenant)
        : new TokenRecoveryExecutor(
        sp.GetRequiredService<ITokenManager>(),
        sp.GetService<IUserTokenManager>(),
        sp.GetService<ICurrentUserContext>(),
        optionsMonitor,
        logger,
        sp.GetService<ITokenManagerRegistry>(),
        holder,
        multiTenant);
    }
}
