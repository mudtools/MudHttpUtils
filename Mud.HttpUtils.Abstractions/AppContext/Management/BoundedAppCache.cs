// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

namespace Mud.HttpUtils;

/// <summary>
/// 带容量上限与最旧淘汰的进程内缓存。
/// </summary>
/// <remarks>
/// 线程安全。容量达上限时按最近访问时间淘汰约 25%（至少 1 个）；工厂返回 <c>null</c> 同样被缓存。
/// 容量语义与取舍见 ADR-004。
/// </remarks>
internal sealed class BoundedAppCache<TValue>
    where TValue : class
{
    /// <summary>
    /// 缓存条目：值惰性创建，并记录最近访问时间用于淘汰。
    /// </summary>
    private sealed class Entry(Lazy<TValue?> value)
    {
        // ExecutionAndPublication：并发首访同一键时工厂只执行一次，避免多余实例被立即丢弃。
        public Lazy<TValue?> LazyValue { get; } = value;

        // 不用 Environment.TickCount64：netstandard2.0 无此 API。
        public long LastAccessTicks = Stopwatch.GetTimestamp();
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Func<string, TValue?> _factory;
    private readonly int _capacity;

    // 计数不变量：新增成功 +1、移除成功 -1、清空置 0。并发窗口允许 ±N 漂移，仅用于容量判断。
    private int _count;

    /// <summary>淘汰回调（CR-14）：条目被容量淘汰时调用，供上层清理与该条目关联的外部状态（如熔断状态）。</summary>
    private readonly Action<string, TValue?>? _onEvicted;

    /// <summary>创建缓存。</summary>
    /// <param name="capacity">容量上限（&gt; 0）。</param>
    /// <param name="factory">未命中时的取值委托；构造期缓存一次，热路径零闭包分配。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> 不大于 0。</exception>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> 为 <c>null</c>。</exception>
    public BoundedAppCache(int capacity, Func<string, TValue?> factory, Action<string, TValue?>? onEvicted = null)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "缓存容量必须大于 0。");

        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _capacity = capacity;
        _onEvicted = onEvicted;
    }

    /// <summary>当前条目数（近似值：并发窗口内允许 ±N 漂移）。</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>容量上限。</summary>
    public int Capacity => _capacity;

    /// <summary>
    /// 取缓存值；未命中时调用工厂并写入缓存（必要时先淘汰最旧项）。
    /// </summary>
    /// <param name="key">缓存键。</param>
    /// <returns>缓存值；工厂返回 <c>null</c> 时同样缓存该结论。</returns>
    public TValue? GetOrCreate(string key)
    {
        if (_entries.TryGetValue(key, out var hit))
        {
            Volatile.Write(ref hit.LastAccessTicks, Stopwatch.GetTimestamp());
            return hit.LazyValue.Value;
        }

        if (Volatile.Read(ref _count) >= _capacity)
            EvictOldest();

        var entry = new Entry(new Lazy<TValue?>(() => _factory(key), LazyThreadSafetyMode.ExecutionAndPublication));

        if (_entries.TryAdd(key, entry))
        {
            Interlocked.Increment(ref _count);
            return entry.LazyValue.Value;
        }

        // 良性竞态（并发首访同一键）：先到者胜，后到者复用先到者的 Lazy（工厂仍只执行一次）。
        return _entries.TryGetValue(key, out var raced) ? raced.LazyValue.Value : entry.LazyValue.Value;
    }

    /// <summary>尝试只读命中（不触发工厂）。</summary>
    /// <param name="key">键。</param>
    /// <param name="value">命中时包含值。</param>
    /// <returns>命中返回 <c>true</c>。</returns>
    public bool TryGet(string key, out TValue? value)
    {
        if (_entries.TryGetValue(key, out var hit))
        {
            Volatile.Write(ref hit.LastAccessTicks, Stopwatch.GetTimestamp());
            value = hit.LazyValue.Value;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>移除单个键并回减计数。</summary>
    /// <param name="key">键。</param>
    /// <returns>确实移除返回 <c>true</c>。</returns>
    public bool Invalidate(string key)
    {
        if (!_entries.TryRemove(key, out _))
            return false;

        Interlocked.Decrement(ref _count);
        return true;
    }

    /// <summary>清空并复位计数。</summary>
    public void InvalidateAll()
    {
        _entries.Clear();
        Interlocked.Exchange(ref _count, 0);
    }

    /// <summary>按最近访问时间淘汰最旧的约 25%（至少 1 个）。</summary>
    private void EvictOldest()
    {
        var evictCount = Math.Max(1, _capacity / 4);

        // 快照后排序：ConcurrentDictionary 的枚举本身不加锁，但排序需要稳定视图。
        var victims = _entries
            .OrderBy(static kvp => Volatile.Read(ref kvp.Value.LastAccessTicks))
            .Take(evictCount)
            .Select(static kvp => kvp.Key)
            .ToArray();

        foreach (var key in victims)
        {
            if (_entries.TryRemove(key, out var entry))
            {
                Interlocked.Decrement(ref _count);
                if (_onEvicted is not null)
                {
                    try
                    {
                        _onEvicted(key, entry.LazyValue.IsValueCreated ? entry.LazyValue.Value : null);
                    }
                    catch
                    {
                        // 淘汰回调失败不得影响缓存可用性。
                    }
                }
            }
        }
    }
}
