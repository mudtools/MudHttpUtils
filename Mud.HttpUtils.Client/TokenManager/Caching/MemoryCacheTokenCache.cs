// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;

namespace Mud.HttpUtils;

/// <summary>
/// 基于 <see cref="IMemoryCache"/> 的令牌缓存。
/// </summary>
/// <typeparam name="T">缓存值类型。</typeparam>
/// <remarks>
/// 以 <see cref="IMemoryCache"/> 为唯一数据源，键影子索引只支撑 <see cref="Count"/> 与 <see cref="Keys"/>：写入时登记、驱逐回调时移除。
/// 写、清空与压缩在锁内串行，读路径无锁且容忍弱一致；Dispose 后读写按未命中/无操作处理。
/// 实例线程安全。
/// </remarks>
public class MemoryCacheTokenCache<T> : ITokenCache<T> where T : class
{
    private readonly IMemoryCache _cache;
    private readonly MemoryCacheOptions _memoryCacheOptions;
    private readonly ConcurrentDictionary<string, byte> _keys = new();
    // 「影子索引 + IMemoryCache」双真源操作的原子性屏障。
    private readonly object _sync = new();
    private volatile bool _disposed;

    /// <summary>
    /// 使用默认配置初始化缓存。
    /// </summary>
    public MemoryCacheTokenCache()
    {
        _memoryCacheOptions = new MemoryCacheOptions();
        _cache = new MemoryCache(_memoryCacheOptions);
    }

    /// <summary>
    /// 使用指定的缓存配置选项初始化缓存。
    /// </summary>
    /// <param name="sizeLimit">缓存容量限制。</param>
    /// <param name="cleanupIntervalSeconds">过期扫描间隔（秒）。</param>
    /// <param name="compactionPercentage">压缩百分比。</param>
    public MemoryCacheTokenCache(int? sizeLimit, int cleanupIntervalSeconds = 300, double compactionPercentage = 0.2)
    {
        _memoryCacheOptions = new MemoryCacheOptions
        {
            SizeLimit = sizeLimit,
            ExpirationScanFrequency = TimeSpan.FromSeconds(cleanupIntervalSeconds),
            CompactionPercentage = compactionPercentage
        };
        _cache = new MemoryCache(_memoryCacheOptions);
    }

    /// <inheritdoc />
    public int Count => _keys.Count;

    /// <inheritdoc />
    public IEnumerable<string> Keys => _keys.Keys;

    /// <inheritdoc />
    public bool TryGet(string key, out T? value)
    {
        // 读路径去锁——IMemoryCache 自身线程安全，影子索引容忍弱一致。
        // 写/清/压缩路径保留 Gate；Dispose 后 IMemoryCache.TryGetValue 返回 false（不抛）。
        if (_disposed)
        {
            value = default;
            return false;
        }
        try
        {
            if (_cache.TryGetValue(key, out var obj) && obj is T typed)
            {
                value = typed;
                // _keys.TryAdd 移出读路径——键已在 Set 时登记，
                // 读路径无需重复 TryAdd（影子索引容忍弱一致，Compact 按实际缓存条目为准）
                return true;
            }
        }
        catch
        {
            // ObjectDisposedException 兜底：Dispose 与 TryGet 并发交错时 BCL 可能抛异常
            value = default;
            return false;
        }

        value = null;
        return false;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 委托给五参重载，使所有写入路径共享同一驱逐回调与 Size 语义，影子索引与缓存条目保持同源。
    /// </remarks>
    public void Set(string key, T? value)
    => Set(key, value, absoluteExpirationRelativeToNow: null, slidingExpiration: null, postEvictionCallback: null);

    /// <inheritdoc />
    public void Set(string key, T? value, TimeSpan? absoluteExpirationRelativeToNow, TimeSpan? slidingExpiration, Action<string>? postEvictionCallback = null)
    {
        // Dispose 后不再写入
        if (_disposed)
            return;
        if (value == null)
        {
            RemoveKeyInternal(key);
            postEvictionCallback?.Invoke(key);
            return;
        }

        var options = new MemoryCacheEntryOptions { Priority = CacheItemPriority.Normal };

        // 仅在配置了 SizeLimit 时设置 Size：SizeLimit 为 null 时设置 Size 会使 Set 抛 InvalidOperationException。
        if (_memoryCacheOptions.SizeLimit.HasValue)
        {
            options.Size = 1;
        }

        if (slidingExpiration.HasValue)
        {
            options.SlidingExpiration = slidingExpiration.Value;
        }

        if (absoluteExpirationRelativeToNow.HasValue)
        {
            options.AbsoluteExpirationRelativeToNow = absoluteExpirationRelativeToNow.Value;
        }

        options.RegisterPostEvictionCallback((evictedKey, _, _, _) =>
        {
            if (evictedKey is string keyStr)
            {
                // 驱逐回调在后台线程触发——这里仅清理影子索引，不发外部回调以避免在锁外触发逃逸语义。
                _keys.TryRemove(keyStr, out _);
                postEvictionCallback?.Invoke(keyStr);
            }
        });

        lock (_sync)
        {
            if (_disposed) return;
            _cache.Set(key, value, options);
            _keys.TryAdd(key, 0);
        }
    }

    /// <inheritdoc />
    public bool TryRemove(string key, out T? removed)
    {
        // Dispose 后直接返回 false
        if (_disposed)
        {
            removed = default;
            return false;
        }
        lock (_sync)
        {
            if (_disposed)
            {
                removed = default;
                return false;
            }
            if (_cache.TryGetValue(key, out var obj) && obj is T typed)
            {
                _cache.Remove(key);
                _keys.TryRemove(key, out _);
                removed = typed;
                return true;
            }

            removed = null;
            return false;
        }
    }

    /// <inheritdoc />
    public void Compact(double percentage)
    {
        // Dispose 后不再操作
        if (_disposed)
            return;
        lock (_sync)
        {
            if (_disposed) return;
            if (_cache is MemoryCache mc)
            {
                mc.Compact(percentage);
            }
            // BCL Compact 的驱逐回调异步触发，Compact 返回时条目可能尚未回调。
            // 立即对账影子索引，保证返回后 Count/Keys 即时准确（上层 LRU 硬上限分支依赖该计数）；
            // 稍后的回调再 TryRemove 已移除的键，无副作用。
            foreach (var key in _keys.Keys)
            {
                if (!_cache.TryGetValue(key, out _))
                {
                    _keys.TryRemove(key, out _);
                }
            }
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        // Dispose 后不再操作
        if (_disposed)
            return;
        // 在单一临界区内同时清影子索引与 IMemoryCache，外部不会观察到两者不一致的中间态。
        lock (_sync)
        {
            if (_disposed) return;
            _keys.Clear();
            if (_cache is MemoryCache mc)
            {
                mc.Compact(1.0);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        lock (_sync)
        {
            _keys.Clear();
            _cache?.Dispose();
        }
    }

    private void RemoveKeyInternal(string key)
    {
        lock (_sync)
        {
            if (_disposed) return;
            _cache.Remove(key);
            _keys.TryRemove(key, out _);
        }
    }
}
