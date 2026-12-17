// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Mud.HttpUtils.Observability;

namespace Mud.HttpUtils;

/// <summary>
/// Mud.HttpUtils 健康检查服务注册扩展方法。
/// </summary>
public static class MudHttpHealthChecksExtensions
{
    /// <summary>注册内置健康检查。</summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">可选的配置委托，同时作用于令牌刷新与熔断器健康检查。</param>
    /// <returns>服务集合，用于链式调用。</returns>
    /// <remarks>
    /// 注册令牌刷新与熔断器两个检查，均标记 mud 标签，可按标签筛选后单独暴露端点。
    /// </remarks>
    public static IServiceCollection AddMudHttpHealthChecks(
    this IServiceCollection services,
    Action<MudHttpHealthChecksOptions>? configure = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));

        var options = new MudHttpHealthChecksOptions();
        configure?.Invoke(options);

        // 注册选项到 DI
        services.Configure<TokenRefreshHealthCheckOptions>(o =>
        {
            o.WindowSeconds = options.TokenRefresh.WindowSeconds;
            o.DegradedThreshold = options.TokenRefresh.DegradedThreshold;
            o.CriticalThreshold = options.TokenRefresh.CriticalThreshold;
            o.MinSampleSize = options.TokenRefresh.MinSampleSize;
        });

        // 注册配置级校验器，使无效配置在启动时即被检测
        services.TryAddSingleton<IValidateOptions<TokenRefreshHealthCheckOptions>, TokenRefreshHealthCheckOptionsValidator>();

        var cbOptions = new MudCircuitBreakerHealthCheckOptions
        {
            MaxOpenCount = options.CircuitBreaker.MaxOpenCount,
            MaxHalfOpenCount = options.CircuitBreaker.MaxHalfOpenCount,
        };

        // 同步保留期：保留期应 >= 健康检查窗口期 + 60 秒缓冲，避免 Trim 误裁剪窗口内数据
        TokenRefreshStatsCollector.SetRetention(TimeSpan.FromSeconds(options.TokenRefresh.WindowSeconds + 60));

        // 注册健康检查
        services.AddHealthChecks()
        .AddCheck<TokenRefreshHealthCheck>(
        TokenRefreshHealthCheck.Name,
        failureStatus: options.TokenRefresh.FailureStatus,
        tags: new[] { "mud", "token" })
        .AddCheck<MudCircuitBreakerHealthCheck>(
        MudCircuitBreakerHealthCheck.Name,
        failureStatus: options.CircuitBreaker.FailureStatus,
        tags: new[] { "mud", "resilience" })
        .AddCheck<AppManagementHealthCheck>(
        AppManagementHealthCheck.Name,
        failureStatus: options.AppManagement.FailureStatus,
        tags: new[] { "mud", "app" });

        // 注册熔断器健康检查选项为单例，供 MudCircuitBreakerHealthCheck 通过 DI 注入
        services.AddSingleton(cbOptions);

        return services;
    }

    /// <summary>
    /// 从 <see cref="IConfiguration"/> 绑定健康检查选项并注册。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configuration">配置实例。</param>
    /// <param name="sectionPath">配置节点路径，默认 "MudHttpHealthChecks"。</param>
    /// <returns>服务集合（链式调用）。</returns>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Microsoft.Extensions.Configuration.ConfigurationBinder", "IL2026:RequiresUnreferencedCode",
    Justification = "配置绑定路径在 AOT 下需通过委托式重载 AddMudHttpHealthChecks(Action<MudHttpHealthChecksOptions>) 替代。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050:RequiresDynamicCode",
    Justification = "配置绑定路径在 AOT 下需通过委托式重载替代。")]
#endif
    public static IServiceCollection AddMudHttpHealthChecks(
    this IServiceCollection services,
    IConfiguration configuration,
    string sectionPath = "MudHttpHealthChecks")
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (configuration == null)
            throw new ArgumentNullException(nameof(configuration));

        var section = configuration.GetSection(sectionPath);
        var options = new MudHttpHealthChecksOptions();
        section.Bind(options);

        return services.AddMudHttpHealthChecks(o =>
        {
            o.TokenRefresh.WindowSeconds = options.TokenRefresh.WindowSeconds;
            o.TokenRefresh.DegradedThreshold = options.TokenRefresh.DegradedThreshold;
            o.TokenRefresh.CriticalThreshold = options.TokenRefresh.CriticalThreshold;
            o.TokenRefresh.MinSampleSize = options.TokenRefresh.MinSampleSize;
            o.TokenRefresh.FailureStatus = options.TokenRefresh.FailureStatus;
            o.CircuitBreaker.MaxOpenCount = options.CircuitBreaker.MaxOpenCount;
            o.CircuitBreaker.MaxHalfOpenCount = options.CircuitBreaker.MaxHalfOpenCount;
            o.CircuitBreaker.FailureStatus = options.CircuitBreaker.FailureStatus;
            o.AppManagement.FailureStatus = options.AppManagement.FailureStatus;
        });
    }
}

/// <summary>
/// Mud.HttpUtils 健康检查聚合选项。
/// </summary>
public sealed class MudHttpHealthChecksOptions
{
    /// <summary>令牌刷新健康检查选项。</summary>
    public TokenRefreshHealthCheckSettings TokenRefresh { get; set; } = new();

    /// <summary>熔断器健康检查选项。</summary>
    public CircuitBreakerHealthCheckSettings CircuitBreaker { get; set; } = new();

    /// <summary>多应用管理健康检查选项。</summary>
    public AppManagementHealthCheckSettings AppManagement { get; set; } = new();
}

/// <summary>
/// 令牌刷新健康检查配置（含失败状态）。
/// 继承自 <see cref="TokenRefreshHealthCheckOptions"/>，额外包含 <see cref="FailureStatus"/> 属性。
/// </summary>
public sealed class TokenRefreshHealthCheckSettings : TokenRefreshHealthCheckOptions
{
    /// <summary>失败时返回的健康状态，默认 null（由健康检查内部判定）。</summary>
    public HealthStatus? FailureStatus { get; set; }
}

/// <summary>
/// 熔断器健康检查配置（含失败状态）。
/// </summary>
public sealed class CircuitBreakerHealthCheckSettings
{
    /// <summary>允许的 Open 状态最大数量，默认 0。</summary>
    public int MaxOpenCount { get; set; } = 0;

    /// <summary>允许的 HalfOpen 状态最大数量，默认 0。</summary>
    public int MaxHalfOpenCount { get; set; } = 0;

    /// <summary>失败时返回的健康状态，默认 Unhealthy。</summary>
    public HealthStatus? FailureStatus { get; set; } = HealthStatus.Unhealthy;
}

/// <summary>
/// 多应用管理健康检查配置（含失败状态）。
/// </summary>
public sealed class AppManagementHealthCheckSettings
{
    /// <summary>失败时返回的健康状态，默认 Degraded。</summary>
    public HealthStatus? FailureStatus { get; set; } = HealthStatus.Degraded;
}
