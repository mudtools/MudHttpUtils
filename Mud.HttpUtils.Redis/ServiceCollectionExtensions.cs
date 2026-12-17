// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Mud.HttpUtils.Redis;

/// <summary>
/// <see cref="RedisTokenStore"/> 的 DI 注册帮助器。
/// </summary>
/// <remarks>
/// 注册后由框架自动桥接进令牌管理器管线，无需手动包装；注册为 TryAdd 语义，自行注册的实现优先。
/// </remarks>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 注册 Redis 令牌存储，连接复用器由调用方提供。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="connection">Redis 连接复用器（如单例 <c>ConnectionMultiplexer</c>）。</param>
    /// <param name="configureOptions">配置委托；为 <c>null</c> 时取默认。</param>
    /// <returns>服务集合（可链式）。</returns>
    /// <remarks>
    /// 幂等（TryAdd）：重复调用不覆盖已注册的 <see cref="ITokenStore"/> 与选项；
    /// store 由容器管理且桥接器不释放它。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 或 <paramref name="connection"/> 为 null。</exception>
    /// <exception cref="InvalidOperationException">启用版本化信封但未确认读取方升级。</exception>
    public static IServiceCollection AddMudHttpRedisTokenStore(
        this IServiceCollection services,
        IConnectionMultiplexer connection,
        Action<RedisTokenStoreOptions>? configureOptions = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (connection == null)
            throw new ArgumentNullException(nameof(connection));

        var options = CreateOptions(configureOptions);

        services.TryAddSingleton(connection);
        services.TryAddSingleton(options);
        services.TryAddSingleton<ITokenStore>(sp =>
            new RedisTokenStore(connection, sp.GetService<RedisTokenStoreOptions>()));

        return services;
    }

    /// <summary>
    /// 注册 Redis 令牌存储，连接按连接字符串创建并托管为单例。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="connectionString">Redis 连接字符串。</param>
    /// <param name="configureOptions">配置委托；为 <c>null</c> 时取默认。</param>
    /// <returns>服务集合（可链式）。</returns>
    /// <remarks>
    /// 连接复用器由本方法创建并托管，宿主无需管理其生命周期；需要精细控制连接时改用接收连接复用器的重载。
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> 或 <paramref name="connectionString"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> 为空白。</exception>
    public static IServiceCollection AddMudHttpRedisTokenStore(
        this IServiceCollection services,
        string connectionString,
        Action<RedisTokenStoreOptions>? configureOptions = null)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (connectionString == null)
            throw new ArgumentNullException(nameof(connectionString));
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("连接字符串不得为空白。", nameof(connectionString));

        var options = CreateOptions(configureOptions);

        services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(connectionString));
        services.TryAddSingleton(options);
        services.TryAddSingleton<ITokenStore>(sp =>
            new RedisTokenStore(
                sp.GetRequiredService<IConnectionMultiplexer>(),
                sp.GetService<RedisTokenStoreOptions>()));

        return services;
    }

    private static RedisTokenStoreOptions CreateOptions(Action<RedisTokenStoreOptions>? configureOptions)
    {
        var options = new RedisTokenStoreOptions();
        configureOptions?.Invoke(options);

        // 注册期 fail-fast —— 开启 v2 写入开关却未确认「全部读取实例已升级」属静默误配置，
        // 不等 store 首次解析（或写入）才暴露。
        RedisTokenStoreOptionsValidation.EnsureVersionedEnvelopeConfirmed(options);

        return options;
    }
}
