// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 提供并发安全令牌刷新的管理器基类。
/// </summary>
/// <remarks>
/// 派生类须实现令牌获取逻辑，并保证 Dispose(bool) 可重入、幂等：覆写时先置释放标志，且无论如何都调用基类实现。
/// </remarks>
public abstract partial class TokenManagerBase : ITokenManager, IDisposable
{
    private readonly ITokenCache<CredentialToken> _tokenCache;
    private readonly KeyedLockTable _keyedLockTable = new();
    private readonly Timer? _cleanupTimer;
    private readonly Timer? _lockCleanupTimer;
    private readonly object _cleanupLock = new();
    private int _consecutiveFallbacks;

    // 刷新失败负缓存——窗口内同 scopeKey 的等待者直接重抛同一失败，不再发起刷新。
    // 键为 scopeKey，值为 (Exception, UntilMs)。窗口过期后条目在 CleanupExpiredTokens 中被清理。
    private readonly ConcurrentDictionary<string, FailedRefresh> _recentFailures = new(StringComparer.Ordinal);

    /// <summary>
    /// 刷新失败负缓存窗口（秒），默认 5；0 表示关闭负缓存。
    /// </summary>
    protected virtual int NegativeCacheSeconds => 5;

    /// <summary>
    /// 负缓存条目（异常 + 过期时间）。
    /// </summary>
    private readonly struct FailedRefresh
    {
        public readonly Exception Exception;
        public readonly long UntilMs;
        public FailedRefresh(Exception ex, long untilMs) { Exception = ex; UntilMs = untilMs; }
    }
    /// <summary>
    /// 指示对象是否已释放。
    /// </summary>
    protected volatile bool _disposed;

    /// <summary>
    /// 默认作用域键（<c>"default"</c>）。当调用方未指定作用域时，令牌缓存按此键归属。
    /// </summary>
    protected const string DefaultScopeKey = "default";
    private const int CleanupIntervalSeconds = 300;
    private const int LockCleanupIntervalSeconds = 600;

    /// <summary>
    /// 令牌刷新失败事件。
    /// </summary>
    public event EventHandler<TokenRefreshFailedEventArgs>? RefreshFailed;

    /// <summary>
    /// 令牌失效通知（<see cref="InvalidateTokenAsync(string[], CancellationToken)"/> 完成移除后触发）。
    /// </summary>
    public event EventHandler<TokenInvalidatedEventArgs>? TokenInvalidated;

    // F-7 级联重入抑制：级联传播（本管理器失效 → 依赖管理器失效）期间置位，
    // 依赖管理器的 InvalidateTokenAsync 不再二次传播，防互相依赖图（A↔B）无限递归。
    private static readonly AsyncLocal<bool> s_cascadeInProgress = new();

    /// <summary>
    /// 链式令牌依赖图，默认无依赖。声明本管理器的令牌由哪些令牌派生，传播方向为被依赖者失效则依赖者连带失效。
    /// </summary>
    public virtual TokenDependencyGraph DependencyGraph => TokenDependencyGraph.Empty;

    /// <summary>
    /// 指定失效是否沿 <see cref="DependencyGraph"/> 级联传播，默认关闭；未声明依赖图时开启也不产生传播。
    /// </summary>
    protected virtual bool EnableTokenDependencyCascade => false;

    /// <summary>
    /// 按令牌类型解析其管理器，用于级联传播。默认返回 null 表示不传播；宿主可按注册表覆写。
    /// </summary>
    /// <param name="tokenType">依赖图中的令牌类型。</param>
    /// <returns>对应管理器；未注册返回 null。</returns>
    protected virtual ITokenManager? ResolveTokenManagerForType(string tokenType) => null;

    /// <summary>
    /// 刷新失败后的最大重试次数，默认 0（不重试）。
    /// </summary>
    /// <remarks>
    /// 本值是是否重试的唯一判据；刷新失败事件的 ShouldRetry 标志仅用于提前取消单次重试。
    /// </remarks>
    protected virtual int MaxRefreshRetryCount => 0;

    /// <summary>
    /// 获取令牌刷新重试间隔（毫秒），默认 1000ms。
    /// </summary>
    protected virtual int RefreshRetryDelayMilliseconds => 1000;

    /// <summary>
    /// 跨进程刷新去重租约，默认 null 表示不启用。子类可覆写以接入分布式租约。
    /// 启用后同一归属键的并发刷新经租约去重：未抢到租约的实例限时轮询读取新令牌，超时后放行本机刷新，
    /// 租约持有方崩溃时不会死锁，最多重复刷新一次。
    /// </summary>
    protected virtual ITokenRefreshLease? RefreshLease => null;

    /// <summary>
    /// 刷新租约 TTL，默认 30 秒。须显著大于一次真实刷新的耗时上界，持有方崩溃时租约自然过期。
    /// </summary>
    protected virtual TimeSpan RefreshLeaseTime => TimeSpan.FromSeconds(30);

    /// <summary>
    /// 未抢到租约时的等待上界（毫秒），默认 10000；超时后放行本机刷新。
    /// </summary>
    protected virtual int RefreshLeaseWaitTimeoutMilliseconds => 10_000;

    /// <summary>
    /// 未抢到租约时的读穿透轮询间隔（毫秒），默认 250。
    /// </summary>
    protected virtual int RefreshLeasePollIntervalMilliseconds => 250;

    /// <summary>
    /// 构建刷新租约键，默认为管理器键加作用域键。
    /// </summary>
    /// <param name="scopeKey">作用域缓存键。</param>
    /// <returns>租约键。</returns>
    protected virtual string BuildRefreshLeaseKey(string scopeKey) => $"{MetricsKey}:{scopeKey}";

    /// <summary>
    /// 令牌过期提前量的默认值（秒）。<c>UserTokenCacheOptions.DefaultExpireThresholdSeconds</c> 引用此常量以保持跨层一致。
    /// </summary>
    public const int DefaultExpireThresholdSeconds = 300;

    /// <summary>
    /// 获取令牌过期提前量（秒），默认 <see cref="DefaultExpireThresholdSeconds"/>（300 秒 = 5 分钟）。
    /// 令牌在此时间内即将过期时将触发自动刷新。
    /// </summary>
    protected virtual int ExpireThresholdSeconds => DefaultExpireThresholdSeconds;

    /// <summary>
    /// 降级令牌的额外宽限（秒），默认 60。确保降级条目在缓存层判定为可用，
    /// 避免因 <c>expire - threshold == now</c> 的严格比较边界而复现刷新风暴。
    /// </summary>
    protected virtual int FallbackGraceSeconds => 60;

    /// <summary>
    /// 降级指数退避的增量上限（秒），默认 300。注意此为"退避增量"上限而非令牌总有效期上限；
    /// 实际降级令牌有效期 = <see cref="ExpireThresholdSeconds"/> + 退避增量。
    /// </summary>
    protected virtual int MaxFallbackLifetimeSeconds => 300;

    /// <summary>
    /// 指示此令牌管理器是否支持后台主动刷新。默认为 <c>true</c>。
    /// 子类可重写为 <c>false</c> 以声明不支持后台刷新（如用户令牌管理器，
    /// 其令牌通过 OAuth 授权码按需获取，不适合后台预热刷新）。
    /// 后台刷新服务应检查此属性，避免注册不支持后台刷新的令牌管理器。
    /// </summary>
    public virtual bool SupportsBackgroundRefresh => true;

    /// <summary>
    /// 作用域缓存条目软上限，默认 512。超出后由维护定时器触发 LRU 收敛，超出两倍时在锁内立即收敛。
    /// </summary>
    protected virtual int MaxScopeCacheSize => 512;

    /// <summary>
    /// LRU 收敛"脏标记" —— 由 <see cref="UpdateToken"/> 在持锁期间置位，
    /// 由维护定时器在锁外（其回调自身持 <c>_cleanupLock</c>，但不持 scope 锁）消费。
    /// </summary>
    private int _compactRequested;

    /// <summary>
    /// 获取缓存令牌的最大存活时间（秒），默认 86400 秒（24 小时）。
    /// 即使远端返回的过期时间异常大，缓存条目也不会超过此时间。
    /// </summary>
    protected virtual int MaxCacheLifetimeSeconds => 86400;

    /// <summary>
    /// 获取此管理器在指标、Activity 与健康检查中使用的键，默认取 CLR 类型名。
    /// </summary>
    /// <remarks>
    /// 同一类型存在多个逻辑实例时应覆写为稳定且不含敏感信息的键，该值会作为维度被持久化。
    /// </remarks>
    protected virtual string MetricsKey => GetType().Name;

    /// <inheritdoc />
    protected TokenManagerBase()
        : this(new ConcurrentDictionaryTokenCache<CredentialToken>())
    {
    }

    /// <summary>
    /// 使用自定义令牌缓存初始化令牌管理器。
    /// </summary>
    /// <param name="tokenCache">令牌缓存实现。</param>
    protected TokenManagerBase(ITokenCache<CredentialToken> tokenCache)
    {
        _tokenCache = tokenCache ?? throw new ArgumentNullException(nameof(tokenCache));
        // 仅当管理器声明支持租户维护时才启动两个 Timer；
        // 用户令牌管理器覆写 SupportsTenantMaintenance=false 跳过（其令牌经 IMemoryCache 自带过期）。
        if (SupportsTenantMaintenance)
        {
            _cleanupTimer = new Timer(CleanupExpiredTokens, null,
                TimeSpan.FromSeconds(CleanupIntervalSeconds),
                TimeSpan.FromSeconds(CleanupIntervalSeconds));
            _lockCleanupTimer = new Timer(CleanupUnusedLocks, null,
                TimeSpan.FromSeconds(LockCleanupIntervalSeconds),
                TimeSpan.FromSeconds(LockCleanupIntervalSeconds));
        }
    }


    /// <summary>
    /// 当前 UTC 时间，默认真实系统时钟；派生类可覆写以注入确定性时间。
    /// </summary>
    /// <remarks>
    /// 过期判定、退避与去重窗口等时间读取须经本属性，以便做确定性时间测试；需要进程级统一替换时可委托 <see cref="ISystemClock"/> 实现。
    /// </remarks>
    // 注意：此处必须直取 DateTimeOffset.UtcNow（接缝自身的默认实现），不得写成 UtcNow（会无限递归）。
    protected virtual DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
