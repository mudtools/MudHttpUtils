using Microsoft.Extensions.Configuration;

namespace Mud.HttpUtils;

/// <summary>
/// 从配置读取 API Key。
/// </summary>
/// <remarks>
/// 未命名时读配置键 ApiKey，命名时读 ApiKeys 节点下的同名键。
/// 键缺失或为空串时抛 <see cref="InvalidOperationException"/>；null 与空串均视作未命名。
/// 实例无状态、线程安全。
/// </remarks>
/// <example>
/// <code>
/// // appsettings.json: { "ApiKey": "key-0", "ApiKeys": { "ServiceA": "key-a" } }
/// var defaultKey = await provider.GetApiKeyAsync();
/// var serviceAKey = await provider.GetApiKeyAsync("ServiceA");
/// </code>
/// </example>
public class DefaultApiKeyProvider : IApiKeyProvider
{
    /// <summary>配置实例，用于读取 API Key。</summary>
    private readonly IConfiguration _configuration;

    /// <summary>
    /// 初始化提供者。
    /// </summary>
    /// <param name="configuration">配置实例。</param>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> 为 null。</exception>
    public DefaultApiKeyProvider(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    /// <summary>
    /// 异步获取 API Key。
    /// </summary>
    /// <param name="keyName">API Key 名称；null 或空串表示默认键 ApiKey。</param>
    /// <param name="cancellationToken">取消令牌（当前实现同步完成，不会触发取消）。</param>
    /// <returns>配置中的 API Key。</returns>
    /// <exception cref="InvalidOperationException">对应配置键缺失或为空串。</exception>
    public Task<string> GetApiKeyAsync(string? keyName = null, CancellationToken cancellationToken = default)
    {
        var configKey = string.IsNullOrEmpty(keyName) ? "ApiKey" : $"ApiKeys:{keyName}";
        var apiKey = _configuration[configKey];

        if (string.IsNullOrEmpty(apiKey))
            throw new InvalidOperationException($"未找到 API Key 配置: {configKey}");

        // apiKey 的非空性已由上方 IsNullOrEmpty 守卫收敛。
        return Task.FromResult(apiKey!);
    }
}
