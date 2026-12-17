// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 客户端密钥的 TTL 缓存。
/// </summary>
/// <remarks>
/// 命中且未过期直接返回，未命中或已过期进入闸门内重新解析；TTL 不大于 0 表示不缓存（每次重新解析）。
/// 工厂返回 null、空串或抛异常时不写缓存。线程安全：闸门保证同一时刻只有一次解析，读取走 Volatile。
/// </remarks>
internal sealed class ClientSecretCache : IDisposable
{
    // TTL 按需读取的委托，使 OAuth2Options.ClientSecretCacheTtlSeconds 的热更新即时生效。
    private readonly Func<TimeSpan> _ttlProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _value;
    private long _expiresAtTicks;

    /// <summary>
    /// 初始化 <see cref="ClientSecretCache"/> 实例。
    /// </summary>
    /// <param name="ttl">缓存有效期。<see cref="TimeSpan.Zero"/> 表示不缓存（每次重新解析）。</param>
    public ClientSecretCache(TimeSpan ttl)
    : this(() => ttl, SystemClock.Instance)
    {
    }

    /// <summary>
    /// 以可替换时钟初始化（确定性时间测试用）。
    /// </summary>
    /// <param name="ttlProvider">TTL 委托（支持配置热更新）。</param>
    /// <param name="clock">时钟实现；传 <see cref="SystemClock.Instance"/> 即等价默认行为。</param>
    public ClientSecretCache(Func<TimeSpan> ttlProvider, ISystemClock clock)
    {
        _ttlProvider = ttlProvider ?? throw new ArgumentNullException(nameof(ttlProvider));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>
    /// 初始化 <see cref="ClientSecretCache"/> 实例，TTL 由委托按需提供（支持配置热更新）。
    /// </summary>
    /// <param name="ttlProvider">
    /// 返回当前生效的缓存有效期；每次 <see cref="GetAsync"/> 调用都会读取一次。
    /// 返回 <see cref="TimeSpan.Zero"/> 或负值表示不缓存（每次重新解析）。
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="ttlProvider"/> 为 null。</exception>
    public ClientSecretCache(Func<TimeSpan> ttlProvider)
    : this(ttlProvider, SystemClock.Instance)
    {
    }

    /// <summary>时钟接缝（默认真实系统时钟）。</summary>
    private readonly ISystemClock _clock;

    /// <summary>
    /// 获取缓存的密钥；未命中或已过期时经 <paramref name="factory"/> 解析并写回缓存。
    /// </summary>
    /// <param name="factory">解析工厂，接收取消令牌以支持超时中断；不应抛出。</param>
    /// <param name="ct">取消令牌。</param>
    /// <returns>解析出的密钥。</returns>
    /// <remarks>
    /// TTL 不大于 0 时短路：清除已驻留的值、不读缓存、不进闸门、不写缓存；TTL 每次调用读取，配置热更新即时生效。
    /// </remarks>
    public async Task<string?> GetAsync(Func<CancellationToken, Task<string?>> factory, CancellationToken ct)
    {
        // 每次读取当前 TTL —— 配置热更新后无需重建管理器即可生效。
        var ttl = _ttlProvider();

        // TTL <= 0 即"不缓存"——不读缓存、不进闸门、不写缓存，直接短路走工厂。
        // R-P2-05（C3）：短路时同步解除<b>已驻留</b>的值 —— 否则"不缓存"只对新解析生效，
        // 旧明文仍留在字段里直到进程退出（TTL 由 >0 热更新为 0 的场景）。
        if (ttl <= TimeSpan.Zero)
        {
            Clear();
            return await factory(ct).ConfigureAwait(false);
        }

        var now = _clock.UtcNow.UtcTicks;
        var cached = Volatile.Read(ref _value);
        if (cached != null && now < Volatile.Read(ref _expiresAtTicks))
            return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // 双重检查：等待闸期间可能有其他线程已写入有效缓存
            now = _clock.UtcNow.UtcTicks;
            cached = Volatile.Read(ref _value);
            if (cached != null && now < Volatile.Read(ref _expiresAtTicks))
                return cached;

            var resolved = await factory(ct).ConfigureAwait(false);

            // 空结果不缓存（解析出空串说明密钥源异常/未就绪，不应固化）。
            if (string.IsNullOrEmpty(resolved))
            {
                // 密钥解析失败时同时清除陈旧值：client_secret 不应以明文形式驻留内存。
                Clear();
            }
            else
            {
                // 用闸内重新读取的 TTL（配置可能在等待闸期间变化），且自解析完成时起算。
                var effectiveTtl = _ttlProvider();
                if (effectiveTtl > TimeSpan.Zero)
                {
                    Volatile.Write(ref _value, resolved);
                    Volatile.Write(ref _expiresAtTicks, _clock.UtcNow.UtcTicks + effectiveTtl.Ticks);
                }
                else
                {
                    // TTL 被热更新为"不缓存"：不得把上一次的值继续留在字段里。
                    Clear();
                }
            }

            return resolved;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 清除缓存中的密钥明文（幂等、线程安全）。
    /// </summary>
    /// <remarks>
    /// 在密钥解析失败、TTL 配置为不缓存与 <see cref="Dispose"/> 时调用。
    /// 字符串不可变，本方法只能解除引用，无法擦除已分配内存。
    /// </remarks>
    public void Clear()
    {
        Volatile.Write(ref _value, null);
        Volatile.Write(ref _expiresAtTicks, 0);
    }

    /// <summary>
    /// 测试观测钩子：缓存中是否仍持有密钥明文（经 InternalsVisibleTo 使用）。
    /// </summary>
    internal bool HasCachedValueForTest => Volatile.Read(ref _value) != null;

    /// <summary>
    /// 释放缓存并清除密钥明文。
    /// </summary>
    /// <remarks>
    /// 不 Dispose 闸门：在途 <see cref="GetAsync"/> 的释放调用必须安全，不能抛 <see cref="ObjectDisposedException"/>；
    /// <see cref="SemaphoreSlim"/> 在未创建等待句柄时不持有需确定性释放的资源。
    /// </remarks>
    public void Dispose() => Clear();
}
