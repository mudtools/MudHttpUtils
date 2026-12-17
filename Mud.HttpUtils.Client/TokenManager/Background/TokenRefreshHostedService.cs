// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

#if NET6_0_OR_GREATER
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 定时刷新已注册管理器的托管服务。
/// </summary>
/// <remarks>
/// 每轮循环读取一次 <see cref="IOptionsMonitor{T}"/> 当前值，运行期修改的间隔与失败策略在下一轮生效。
/// 刷新失败时按 <see cref="TokenRefreshBackgroundOptions.StopOnError"/> 与
/// <see cref="TokenRefreshBackgroundOptions.MaxConsecutiveFailures"/> 决定继续重试或记录 Critical 后停止本服务（宿主继续运行）。
/// 停止后 <see cref="IsStopped"/> 为 true，可经 <see cref="RestartAsync"/> 恢复。
/// </remarks>
/// <example>
/// <code>
/// builder.Services.AddTokenRefreshBackgroundService(options =>
/// {
/// options.Enabled = true;
/// options.RefreshIntervalSeconds = 300;
/// options.RetryDelaySeconds = 30;
/// options.StopOnError = false;
/// });
/// </code>
/// </example>
/// <seealso cref="BackgroundService"/>
/// <seealso cref="ITokenManager"/>
/// <seealso cref="TokenRefreshBackgroundOptions"/>
public sealed class TokenRefreshHostedService : BackgroundService, ITokenRefreshBackgroundService
{
 private readonly ConcurrentDictionary<string, ITokenManager> _tokenManagers = new(StringComparer.OrdinalIgnoreCase);
 private readonly IOptionsMonitor<TokenRefreshBackgroundOptions> _optionsMonitor;
 private readonly ILogger<TokenRefreshHostedService> _logger;
 private readonly TokenRefreshLoopState _loopState = new(); // 跨周期保留连续失败计数

// 主动停止（StopOnError / MaxConsecutiveFailures）后的可观测与恢复通道。
 private readonly SemaphoreSlim _restartGate = new(1, 1);
 private volatile bool _stopped;

// 宿主停止令牌。BackgroundService.StoppingToken 在 net6.0 不可用（本项目依赖的
// Microsoft.Extensions.Hosting.Abstractions 版本亦未在 net8/net10 提供该属性），
// 故统一捕获 ExecuteAsync 收到的令牌：单次写入、只读消费，竞态良性。
// 该字段仅在循环已运行（_stopped 可能为 true）后才被 RestartAsync 读取，届时必然已赋值。
 private CancellationToken _hostStoppingToken;

/// <inheritdoc />
/// <remarks>仅反映「因刷新失败而主动停止调度」，宿主正常停止不会使其为 true。</remarks>
 public bool IsStopped => _stopped;

/// <summary>
/// 当前生效的配置（每次循环读取 CurrentValue，支持运行期热更新）。
/// </summary>
 private TokenRefreshBackgroundOptions Options => _optionsMonitor.CurrentValue;

/// <summary>
/// 初始化 <see cref="TokenRefreshHostedService"/> 类的新实例。
/// DI 激活唯一构造入口——<c>ActivatorUtilitiesConstructorAttribute</c> 标注确保
/// <c>ActivatorUtilities</c> 确定性地选择此 ctor，支持配置热更新。
/// </summary>
/// <param name="optionsMonitor">令牌刷新后台服务配置选项监视器，支持热更新。</param>
/// <param name="logger">日志记录器。</param>
/// <exception cref="ArgumentNullException"><paramref name="optionsMonitor"/> 或 <paramref name="logger"/> 为 null。</exception>
 [ActivatorUtilitiesConstructor]
 public TokenRefreshHostedService(
 IOptionsMonitor<TokenRefreshBackgroundOptions> optionsMonitor,
 ILogger<TokenRefreshHostedService> logger)
 {
 _optionsMonitor = optionsMonitor ?? throw new ArgumentNullException(nameof(optionsMonitor));
 _logger = logger ?? throw new ArgumentNullException(nameof(logger));
 }

/// <summary>
/// 初始化 <see cref="TokenRefreshHostedService"/> 实例（IOptions 快照重载，不支持热更新）。
/// </summary>
/// <remarks>
/// internal：容器要求唯一公共构造，多个公共构造会使注册解析抛「构造不明确」异常
/// （<c>ActivatorUtilitiesConstructorAttribute</c> 只对 <c>ActivatorUtilities</c> 生效）。
/// 外部直接 <c>new</c> 请使用 IOptionsMonitor 重载。
/// </remarks>
/// <param name="options">令牌刷新后台服务配置选项（快照）。</param>
/// <param name="logger">日志记录器。</param>
 internal TokenRefreshHostedService(
 IOptions<TokenRefreshBackgroundOptions> options,
 ILogger<TokenRefreshHostedService> logger)
 : this(options != null
 ? new OptionsWrapperMonitor<TokenRefreshBackgroundOptions>(options.Value)
 : throw new ArgumentNullException(nameof(options)),
 logger)
 {
 }

/// <summary>
/// 初始化 <see cref="TokenRefreshHostedService"/> 类的新实例，绑定单个令牌管理器（向后兼容）。
/// </summary>
/// <remarks>internal，理由见 IOptionsMonitor 重载的说明。</remarks>
/// <param name="tokenManager">令牌管理器实例。</param>
/// <param name="options">令牌刷新后台服务配置选项。</param>
/// <param name="logger">日志记录器。</param>
/// <exception cref="ArgumentNullException"><paramref name="tokenManager"/>、<paramref name="options"/> 或 <paramref name="logger"/> 为 null。</exception>
 internal TokenRefreshHostedService(
 ITokenManager tokenManager,
 IOptions<TokenRefreshBackgroundOptions> options,
 ILogger<TokenRefreshHostedService> logger)
 : this(options, logger)
 {
 if (tokenManager != null)
 RegisterTokenManager(tokenManager);
 }

/// <summary>
/// 初始化并绑定单个令牌管理器（IOptionsMonitor 重载，支持热更新）。
/// </summary>
/// <remarks>internal，理由见唯一公共构造的说明。</remarks>
 internal TokenRefreshHostedService(
 ITokenManager tokenManager,
 IOptionsMonitor<TokenRefreshBackgroundOptions> optionsMonitor,
 ILogger<TokenRefreshHostedService> logger)
 : this(optionsMonitor, logger)
 {
 if (tokenManager != null)
 RegisterTokenManager(tokenManager);
 }

/// <inheritdoc />
 public void RegisterTokenManager(ITokenManager tokenManager, string? name = null)
 {
 if (tokenManager == null)
 throw new ArgumentNullException(nameof(tokenManager));

// 注册守卫统一走 TokenRefreshHelper，保证两个目标框架的后台服务行为一致。
 TokenRefreshHelper.TryRegisterTokenManager(_tokenManagers, tokenManager, name, _logger);
 }

/// <summary>
/// 执行后台服务的主要逻辑,定时刷新令牌。
/// </summary>
/// <param name="stoppingToken">用于监控是否请求停止服务的取消令牌。</param>
/// <returns>表示后台服务执行操作的任务。</returns>
/// <remarks>
/// 按配置的间隔循环刷新全部已注册管理器；取消请求时捕获 <see cref="OperationCanceledException"/> 优雅退出。
/// 刷新失败按 <see cref="TokenRefreshBackgroundOptions.StopOnError"/> 与
/// <see cref="TokenRefreshBackgroundOptions.MaxConsecutiveFailures"/> 决定：记录 Critical 后停止本服务（不抛异常、不连带停止宿主），
/// 或记录错误并按重试延迟进入下一轮。
/// </remarks>
 protected override async Task ExecuteAsync(CancellationToken stoppingToken)
 {
 var current = Options; // 每轮循环读取 CurrentValue，支持热更新
 if (!current.Enabled)
 {
 MudHttpClientLog.TokenRefreshServiceDisabled(_logger);
 return;
 }

 if (_tokenManagers.IsEmpty)
 {
 MudHttpClientLog.TokenRefreshNoManagersRegistered(_logger);
 }

 _hostStoppingToken = stoppingToken;
 await RunLoopAsync(stoppingToken).ConfigureAwait(false);
 }

/// <summary>
/// 刷新调度循环主体。抽出为独立方法，使 <see cref="RestartAsync"/> 能在主动停止后重新进入循环。
/// </summary>
/// <param name="stoppingToken">宿主停止令牌。</param>
 private async Task RunLoopAsync(CancellationToken stoppingToken)
 {
 MudHttpClientLog.TokenRefreshServiceStarted(_logger, Options.RefreshIntervalSeconds, _tokenManagers.Count);

 while (!stoppingToken.IsCancellationRequested)
 {
 var current = Options; // 每轮拾取最新配置
 try
 {
 await Task.Delay(TimeSpan.FromSeconds(current.RefreshIntervalSeconds), stoppingToken);

 var shouldContinue = await TokenRefreshHelper.RefreshAllTokenManagersAsync(
 _tokenManagers, _logger, current, stoppingToken, _loopState);
 if (!shouldContinue)
 {
 // StopOnError / MaxConsecutiveFailures 触发停止：记录 Critical 后优雅 break。
// 刻意不抛异常——.NET 6+ BackgroundServiceExceptionBehavior 默认 StopHost 会将宿主一并停止。
// 本服务停止后宿主继续运行，其余托管服务不受影响。
// 置位 IsStopped，使运维侧能区分「服务在跑但没活干」与「已停止调度」，
// 并可通过 RestartAsync 复位恢复（无需重启进程）。
 _stopped = true;
 MudHttpClientLog.TokenRefreshFailedAndStopped(_logger, string.Join(",", _tokenManagers.Keys));
 break;
 }
 }
 catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
 {
 MudHttpClientLog.TokenRefreshServiceStopping(_logger);
 break;
 }
// StopOnError 为 true 时上面的 when 过滤器不成立，异常会逃出 ExecuteAsync 并由宿主按默认策略 StopHost，
// 故此处必须显式捕获：记 Critical 后优雅 break，只停本服务。
 catch (Exception ex) when (Options.StopOnError)
 {
 _stopped = true;
 MudHttpClientLog.TokenRefreshFailedAndStopped(_logger, string.Join(",", _tokenManagers.Keys));
 System.Diagnostics.Debug.WriteLine(
 $"[Mud.HttpUtils] TokenRefreshHostedService: StopOnError=true，刷新异常后停止调度。{ex}");
 break;
 }
 catch (Exception ex) when (!_tokenManagers.IsEmpty)
 {
 MudHttpClientLog.TokenRefreshFailedWithRetry(_logger, current.RetryDelaySeconds, ex);

 try
 {
 await Task.Delay(TimeSpan.FromSeconds(current.RetryDelaySeconds), stoppingToken);
 }
 catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
 {
 break;
 }
 }
 catch (Exception ex) // 任何未归类异常都不得逃出 ExecuteAsync
 {
 MudHttpClientLog.TokenRefreshUnhandledException(_logger, ex);
 MudHttpClientLog.TokenRefreshFailedAndStopped(_logger, string.Join(",", _tokenManagers.Keys));
 break; // 仅停本服务，宿主继续
 }
 }

 MudHttpClientLog.TokenRefreshServiceStopped(_logger);
 }

/// <inheritdoc />
/// <remarks>
/// 复位连续失败计数后重新进入调度循环；服务仍在运行或宿主正在停止时为无操作（幂等）。
/// 新循环以 fire-and-forget 方式运行（内部已 try/catch，异常不会逃逸）。
/// </remarks>
 public async Task RestartAsync(CancellationToken cancellationToken = default)
 {
 if (!Options.Enabled)
 {
 MudHttpClientLog.TokenRefreshServiceDisabled(_logger);
 return;
 }

 await _restartGate.WaitAsync(cancellationToken).ConfigureAwait(false);
 try
 {
 if (!_stopped)
 return; // 幂等：仍在运行

 var hostToken = _hostStoppingToken;
 if (hostToken.IsCancellationRequested)
 return; // 宿主正在停止，重启无意义

 _loopState.Reset();
 _stopped = false;

// 不 await：RestartAsync 需立即返回，循环在后台继续运行（与 BackgroundService 的启动语义一致）。
 _ = Task.Run(() => RunLoopAsync(hostToken), CancellationToken.None);
 }
 finally
 {
 _restartGate.Release();
 }
 }

/// <inheritdoc />
 public new Task StartAsync(CancellationToken cancellationToken = default)
 {
 return base.StartAsync(cancellationToken);
 }

/// <inheritdoc />
 public new Task StopAsync(CancellationToken cancellationToken = default)
 {
 return base.StopAsync(cancellationToken);
 }
}
#endif
