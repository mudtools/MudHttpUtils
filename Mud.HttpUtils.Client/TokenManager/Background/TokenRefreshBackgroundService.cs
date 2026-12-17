// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 用 Timer 定时刷新令牌（netstandard2.0 可用）。
/// </summary>
/// <remarks>
/// 配置在构造期快照，运行期修改不生效；Timer 触发时经重入闸保证同一时刻只有一个刷新编排运行。
/// <see cref="Dispose"/> 会取消在途刷新的 HTTP 调用；<see cref="IsStopped"/> 为 true 时可用 <see cref="RestartAsync"/> 恢复调度。
/// 实例线程安全。
/// </remarks>
public sealed class TokenRefreshBackgroundService : ITokenRefreshBackgroundService, IDisposable
{
    private readonly ConcurrentDictionary<string, ITokenManager> _tokenManagers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _logger;
    private readonly TokenRefreshBackgroundOptions _options;
    private readonly TimeSpan _refreshInterval;
    private readonly TimeSpan _retryDelay;
    private readonly TokenRefreshLoopState _loopState = new();
    // 释放取消通道 —— Dispose 时取消在途刷新的 HTTP 调用（优雅关闭拖尾）。
    // Token 于构造期一次性捕获：回调读取已捕获的 CancellationToken 值，
    // 即使 CTS 已 Dispose 也不会因访问 .Token 抛 ObjectDisposedException。
    private readonly CancellationTokenSource _disposeCts = new();
    private readonly CancellationToken _disposeToken;
    // Timer 交换加锁；_timer 读取处用 Volatile.Read。
    private readonly object _timerLock = new();
    private Timer? _timer;
    private int _running; // 重入闸：同一时刻只允许一个刷新编排在运行
    private bool _disposed;

    // 主动停止（StopOnError / MaxConsecutiveFailures）后的可观测与恢复通道。
    private readonly SemaphoreSlim _restartGate = new(1, 1);
    private volatile bool _stopped;

    /// <inheritdoc />
    /// <remarks>仅反映「因刷新失败而主动停止调度」，<see cref="StopAsync"/> 不会使其为 true。</remarks>
    public bool IsStopped => _stopped;

    /// <summary>
    /// 初始化 TokenRefreshBackgroundService 实例。
    /// </summary>
    /// <remarks>
    /// internal：容器要求唯一公共构造，多个公共构造会使 DI 解析抛「构造不明确」异常。
    /// 外部直接 <c>new</c> 请使用 IOptions 重载。
    /// </remarks>
    /// <param name="options">后台刷新配置选项。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    internal TokenRefreshBackgroundService(
    TokenRefreshBackgroundOptions? options = null,
    ILogger<TokenRefreshBackgroundService>? logger = null)
    {
        _options = options ?? new TokenRefreshBackgroundOptions();
        _refreshInterval = TimeSpan.FromSeconds(_options.RefreshIntervalSeconds);
        _retryDelay = TimeSpan.FromSeconds(_options.RetryDelaySeconds);
        _logger = logger ?? NullLogger<TokenRefreshBackgroundService>.Instance;
        _disposeToken = _disposeCts.Token;
    }

    /// <summary>
    /// 初始化 TokenRefreshBackgroundService 实例，使用 IOptions 配置。
    /// DI 激活唯一构造入口（Timer 版不支持热更新，仍为快照）。
    /// </summary>
    /// <param name="options">后台刷新配置选项（IOptions 模式）。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    [ActivatorUtilitiesConstructor]
    public TokenRefreshBackgroundService(
    IOptions<TokenRefreshBackgroundOptions> options,
    ILogger<TokenRefreshBackgroundService>? logger = null)
    : this(options?.Value, logger)
    {
    }

    /// <summary>
    /// 初始化实例，绑定单个令牌管理器。
    /// </summary>
    /// <remarks>internal，理由见唯一公共构造的说明。</remarks>
    /// <param name="tokenManager">令牌管理器。</param>
    /// <param name="options">后台刷新配置选项。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    internal TokenRefreshBackgroundService(
    ITokenManager tokenManager,
    TokenRefreshBackgroundOptions? options = null,
    ILogger<TokenRefreshBackgroundService>? logger = null)
    : this(options, logger)
    {
        if (tokenManager != null)
            RegisterTokenManager(tokenManager);
    }

    /// <summary>
    /// 初始化实例，绑定单个令牌管理器并使用 IOptions 配置。
    /// </summary>
    /// <remarks>internal，理由见唯一公共构造的说明。</remarks>
    /// <param name="tokenManager">令牌管理器。</param>
    /// <param name="options">后台刷新配置选项（IOptions 模式）。</param>
    /// <param name="logger">日志记录器（可选）。</param>
    internal TokenRefreshBackgroundService(
    ITokenManager tokenManager,
    IOptions<TokenRefreshBackgroundOptions> options,
    ILogger<TokenRefreshBackgroundService>? logger = null)
    : this(tokenManager, options?.Value, logger)
    {
    }

    /// <inheritdoc />
    public void RegisterTokenManager(ITokenManager tokenManager, string? name = null)
    {
        if (tokenManager == null)
            throw new ArgumentNullException(nameof(tokenManager));

        // 注册守卫统一走 TokenRefreshHelper，保证两个目标框架的后台服务行为一致。
        TokenRefreshHelper.TryRegisterTokenManager(_tokenManagers, tokenManager, name, _logger);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TokenRefreshBackgroundService));
        }

        if (!_options.Enabled)
        {
            MudHttpClientLog.TokenRefreshServiceDisabled(_logger);
            return Task.CompletedTask;
        }

        if (_tokenManagers.IsEmpty)
        {
            MudHttpClientLog.TokenRefreshNoManagersRegistered(_logger);
        }

        // StartAsync 幂等：先停止旧 Timer 再创建新 Timer，避免多 Timer 并发刷新。
        // Timer 交换在锁内完成，避免并发 StartAsync 读到旧引用或泄漏 Timer。
        lock (_timerLock)
        {
            var oldTimer = _timer;
            _timer = null;
            oldTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            oldTimer?.Dispose();

            _timer = new Timer(
            RefreshTokenCallback,
            null,
            _refreshInterval,
            _refreshInterval);
        }

        MudHttpClientLog.TokenRefreshServiceStarted(_logger, _refreshInterval.TotalSeconds, _tokenManagers.Count);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_timerLock)
        {
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        }
        MudHttpClientLog.TokenRefreshServiceStopped(_logger);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 复位连续失败计数后重建 Timer 恢复调度；服务仍在运行或已释放时分别无操作 / 抛
    /// <see cref="ObjectDisposedException"/>（与 <see cref="StartAsync"/> 一致）。
    /// </remarks>
    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TokenRefreshBackgroundService));

        await _restartGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_stopped)
                return; // 幂等：仍在运行

            _loopState.Reset();
            _stopped = false;


            // 可直接复用，无需重复 Timer 交换逻辑。
            await StartAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _restartGate.Release();
        }
    }

    private async void RefreshTokenCallback(object? state)
    {
        // 重入闸：Timer 可能在上一轮刷新尚未结束时再次触发，
        // 用 Interlocked.CompareExchange 保证同一时刻只有一个刷新编排在运行。
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            return;

        try
        {
            if (_disposed)
                return;

            var shouldContinue = await TokenRefreshHelper.RefreshAllTokenManagersAsync(
            _tokenManagers, _logger, _options, _disposeToken, _loopState).ConfigureAwait(false);
            if (!shouldContinue)
            {
                // 置位 IsStopped，使运维侧可探测"已停止调度"并可通过 RestartAsync 恢复。
                _stopped = true;
                // 锁外读 Timer 引用须经 Volatile.Read
                Volatile.Read(ref _timer)?.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }
        catch (OperationCanceledException)
        {
            // Dispose 取消的在途刷新属优雅关闭，Info 级记录，
            // 不落 Critical 的 TokenRefreshUnhandledException。
            MudHttpClientLog.TokenRefreshServiceStopping(_logger);
        }
        catch (Exception ex)
        {
            MudHttpClientLog.TokenRefreshUnhandledException(_logger, ex);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    /// <summary>
    /// 释放资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        // 顺序为 置位 → Cancel（取消在途刷新的 HTTP 调用）→ 停表 → Dispose CTS。
        // Cancel 先于 CTS.Dispose：在途回调持有的 _disposeToken 在 CTS 释放后读取仍安全。
        _disposeCts.Cancel();
        lock (_timerLock)
        {
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
            _timer?.Dispose();
        }
        _disposeCts.Dispose();
    }
}
