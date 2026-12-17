// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;

namespace Mud.HttpUtils;

internal sealed class EnhancedHttpClientFactory : IEnhancedHttpClientFactory
{
    private readonly IServiceProvider _serviceProvider;
    private const int DefaultClientCacheCapacity = 1024;
    private readonly BoundedAppCache<IEnhancedHttpClient> _clientCache;
    private readonly IOptions<EnhancedHttpClientFactoryOptions> _options;

    /// <inheritdoc/>
    public EnhancedHttpClientFactory(IServiceProvider serviceProvider, IOptions<EnhancedHttpClientFactoryOptions> options)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        // 所有 TFM 统一持有工厂委托表 —— 本缓存成为命名客户端的**唯一**缓存，
        // 从而 Invalidate/InvalidateAll（配置热更新）对 keyed 解析路径同样生效。
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clientCache = new BoundedAppCache<IEnhancedHttpClient>(DefaultClientCacheCapacity, CreateClientCore);
    }

    /// <summary>
    /// 手工构造重载（无预注册工厂表）：仅走 keyed 回退路径，供单测与宿主自建 keyed 注册的场景使用。
    /// </summary>
    public EnhancedHttpClientFactory(IServiceProvider serviceProvider)
    : this(serviceProvider, Options.Create(new EnhancedHttpClientFactoryOptions()))
    {
    }

    /// <inheritdoc/>
    public IEnhancedHttpClient CreateClient(string clientName)
    {
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentNullException(nameof(clientName));

        // CR-14：BoundedAppCache 内部以 Lazy 保证并发首访只创建一次，并施加容量上限 + 淘汰。
        return _clientCache.GetOrCreate(clientName)!;
    }

    public bool Invalidate(string clientName)
    {
        if (string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentNullException(nameof(clientName));

        return _clientCache.Invalidate(clientName);
    }

    public void InvalidateAll()
    {
        _clientCache.InvalidateAll();
    }

    /// <summary>经工厂委托表创建并缓存客户端实例。</summary>
    /// <remarks>命名客户端的进程内单例语义由本缓存承担，<see cref="InvalidateAll"/> 后下次解析重新读取配置。</remarks>
    private IEnhancedHttpClient CreateClientCore(string clientName)
    {
        if (_options.Value.ClientFactories.TryGetValue(clientName, out var factory))
            return factory(_serviceProvider);

#if NET6_0_OR_GREATER
        // 回退：宿主可能自行做了 keyed 注册而未经过 AddMudHttpClient/RegisterNamedClient。
        // 保留该兜底以免破坏此类用法（抛出容器标准异常）。
        return _serviceProvider.GetRequiredKeyedService<IEnhancedHttpClient>(clientName);
#else
 throw new InvalidOperationException($"未注册名为 '{clientName}' 的 HttpClient。请先调用 AddMudHttpClient 注册。");
#endif
    }
}
