// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 按键维护互斥信号量的锁表。
/// </summary>
/// <remarks>
/// 条目仅在无等待者时移除；SemaphoreSlim 不随表释放，以保证 Dispose 后在途 Releaser 的 Release 安全。取到已退休条目时必须放弃并重取。
/// </remarks>
internal sealed class KeyedLockTable : IDisposable
{
    /// <summary>退休分支异步退避基数（毫秒）。</summary>
    private const int RetryBackoffMilliseconds = 1;

    /// <summary>
    /// 退休分支退避上限（毫秒）。
    /// </summary>
    /// <remarks>
    /// 退休条目仍被持有时，等待者按指数退避重试，单次等待以本值为上界，避免长刷新期间紧循环空转。
    /// </remarks>
    private const int MaxRetryBackoffMilliseconds = 50;

    internal sealed class Entry
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);
        public int Waiters;
        public volatile bool Retired;
    }

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 当前锁条目的数量（近似值）。internal 暴露给测试读取，避免测试依赖反射访问内部字典。
    /// </summary>
    internal int Count => _entries.Count;

    /// <summary>当前所有锁键的集合（近似值）。</summary>
    internal IEnumerable<string> Keys => _entries.Keys;

    /// <summary>
    /// 退休分支进入异步退避的累计次数（Interlocked 计数）。
    /// </summary>
    internal long SpinRetries;

    /// <summary>
    /// 以键获取或创建一个信号量锁，并在获取到锁后返回 <see cref="Releaser"/>。
    /// 若条目已被退休，则递减计数后重试获取新条目。
    /// </summary>
    /// <param name="key">锁键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async ValueTask<Releaser> AcquireAsync(string key, CancellationToken cancellationToken)
    {
        while (true)
        {
            var entry = _entries.GetOrAdd(key, _ => new Entry());
            Interlocked.Increment(ref entry.Waiters);
            // Retired 声明为 volatile，直接读取即具备 volatile 语义。
            // 此处刻意不写 Volatile.Read(ref entry.Retired)：对 volatile 字段取 ref 会触发 CS0420
            // （”对 volatile 字段的引用不被视为 volatile”），而语义与直接读取完全等价。
            if (!entry.Retired)
            {
                try
                {
                    await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                    return new Releaser(this, key, entry);
                }
                catch
                {
                    Interlocked.Decrement(ref entry.Waiters);
                    throw;
                }
            }
            Interlocked.Decrement(ref entry.Waiters);   // 已 retire，重试
            // 尽力移除：若该退休条目已无任何等待者（含在途持有者），
            // 由本调用方帮助物理移除，避免"自旋者 + 最后持有者已释放"导致退休条目永久滞留、
            // 后续 GetOrAdd 反复返回同一退休条目而无法复用（消除 Waiters 泄漏死锁）。
            if (Volatile.Read(ref entry.Waiters) == 0)
            {
                TryRemoveEntry(key, entry);
                continue;   // 本方已帮助移除，下一轮必得新条目，立即重试
            }

            // 退休条目仍被持有/等待时，异步退避后重试；取消经 cancellationToken 自然传播。
            var retryIndex = Interlocked.Increment(ref SpinRetries);
            await Task.Delay(BackoffFor(retryIndex), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 计算退休分支第 <paramref name="retryIndex"/> 次重试的退避毫秒数，指数增长并以 <see cref="MaxRetryBackoffMilliseconds"/> 封顶。
    /// </summary>
    /// <param name="retryIndex">累计重试序号，恒 ≥ 1。</param>
    /// <returns>本次退避毫秒数，上界为 <see cref="MaxRetryBackoffMilliseconds"/>。</returns>
    /// <remarks>
    /// 移位量封顶 6，保证上界正确且不依赖移位溢出语义。
    /// </remarks>
    internal static int BackoffFor(long retryIndex)
    {
        var shift = (int)Math.Min(retryIndex - 1, 6);
        if (shift < 0)
            shift = 0;
        return Math.Min(RetryBackoffMilliseconds << shift, MaxRetryBackoffMilliseconds);
    }

    /// <summary>
    /// 当前配置下的最大单次退避毫秒数。
    /// </summary>
    internal static int MaxBackoffMillisecondsForTest => MaxRetryBackoffMilliseconds;

    /// <summary>
    /// 仅在无等待者时退休并移除；否则标记 Retired，交由最后一个 <see cref="Releaser"/> 完成移除。
    /// </summary>
    /// <param name="key">锁键。</param>
    public void TryRetire(string key)
    {
        if (!_entries.TryGetValue(key, out var entry))
            return;
        entry.Retired = true;                             // 关键：先标记，后尝试移除
        if (Volatile.Read(ref entry.Waiters) == 0)
            TryRemoveEntry(key, entry);
    }

    // TFM 适配：ConcurrentDictionary.TryRemove(KeyValuePair) 条件移除重载仅 net5+ 可用
    // （与 MemoryTokenStore.cs:64-68 的处理方式保持一致）
    private void TryRemoveEntry(string key, Entry entry)
    {
#if NET5_0_OR_GREATER
        _entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
#else
        // netstandard2.0：无按引用条件移除，退化为普通移除；
        // 因已先置 Retired=true，被误删的条目不会被后续 AcquireAsync 采纳，弱一致安全。
        ((ICollection<KeyValuePair<string, Entry>>)_entries).Remove(
            new KeyValuePair<string, Entry>(key, entry));
#endif
    }

    /// <summary>
    /// 释放器：释放信号量，并在无人等待且已退休时完成条目移除。
    /// </summary>
    public readonly struct Releaser : IDisposable
    {
        private readonly KeyedLockTable _table;
        private readonly string _key;
        private readonly Entry _entry;

        internal Releaser(KeyedLockTable table, string key, Entry entry)
        {
            _table = table;
            _key = key;
            _entry = entry;
        }

        public void Dispose()
        {
            _entry.Semaphore.Release();
            if (Interlocked.Decrement(ref _entry.Waiters) == 0 && _entry.Retired)
                _table.TryRemoveEntry(_key, _entry);
        }
    }

    /// <summary>
    /// 释放资源：将所有条目标记为已退休并清空字典。不释放 SignalSlim，以保证在途 Releaser 的 Release 安全。
    /// </summary>
    public void Dispose()
    {
        foreach (var e in _entries.Values)
            e.Retired = true;
        _entries.Clear();
    }
}