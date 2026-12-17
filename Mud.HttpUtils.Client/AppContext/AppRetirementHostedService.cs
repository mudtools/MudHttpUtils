// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mud.HttpUtils;

/// <summary>
/// 应用上下文延迟退役的容器托管调度器（CR-04）。
/// </summary>
/// <remarks>
/// <para>
/// 以单后台消费循环按到期时间释放旧上下文；<see cref="StopAsync"/> 时立即 flush 全部待释放项并释放剩余上下文，
/// 避免 fire-and-forget 在容器停机时失控（提前释放或泄漏）。
/// </para>
/// <para>
/// 若容器未托管 Host（纯 <see cref="IServiceProvider"/>，HostedService 从未 <see cref="StartAsync"/>），
/// <see cref="Schedule"/> 回退 <see cref="TaskDelayRetirementScheduler"/>，保证上下文<b>必然</b>被释放。
/// </para>
/// <para>
/// 不使用 <c>System.Threading.Channels</c>（netstandard2.0 无该包），改以 <see cref="ConcurrentQueue{T}"/> +
/// <see cref="SemaphoreSlim"/> 实现，零额外依赖。
/// </para>
/// </remarks>
internal sealed class AppRetirementHostedService : IHostedService, IAppRetirementScheduler, IDisposable
{
    private readonly struct Retirement
    {
        public Retirement(string appKey, IDisposable context, long dueTimestamp)
        {
            AppKey = appKey;
            Context = context;
            DueTimestamp = dueTimestamp;
        }

        public string AppKey { get; }
        public IDisposable Context { get; }
        public long DueTimestamp { get; }
    }

    private readonly ILogger<AppRetirementHostedService>? _logger;
    private readonly TaskDelayRetirementScheduler _fallback = new();
    private readonly ConcurrentQueue<Retirement> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private Task? _pump;
    private int _started;
    private int _disposed;

    public AppRetirementHostedService(ILogger<AppRetirementHostedService>? logger = null) => _logger = logger;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _started, 1) == 1)
            return Task.CompletedTask;

        _pump = Task.Run(PumpAsync);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Schedule(string appKey, IDisposable context, TimeSpan delay)
    {
        if (context is null)
            return;

        // 立即释放，或 HostedService 未启动（无 Host）⇒ 回退默认调度，保证必然释放。
        if (delay <= TimeSpan.Zero || Volatile.Read(ref _started) == 0)
        {
            _fallback.Schedule(appKey, context, delay <= TimeSpan.Zero ? TimeSpan.Zero : delay);
            return;
        }

        var due = Stopwatch.GetTimestamp() + (long)(delay.TotalSeconds * Stopwatch.Frequency);
        _queue.Enqueue(new Retirement(appKey, context, due));
        try
        {
            _signal.Release();
        }
        catch (ObjectDisposedException)
        {
            // 停机竞态：信号量已释放 ⇒ 兜底同步释放。
            DisposeSafely(appKey, context);
        }
    }

    private async Task PumpAsync()
    {
        try
        {
            while (true)
            {
                await _signal.WaitAsync(_cts.Token).ConfigureAwait(false);
                while (_queue.TryDequeue(out var item))
                {
                    try
                    {
                        var remaining = GetRemaining(item.DueTimestamp);
                        if (remaining > TimeSpan.Zero)
                            await Task.Delay(remaining, _cts.Token).ConfigureAwait(false);

                        DisposeSafely(item.AppKey, item.Context);
                    }
                    catch (OperationCanceledException)
                    {
                        // 停机：当前项也需释放，随后退出循环。
                        DisposeSafely(item.AppKey, item.Context);
                        throw;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停机路径。
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // flush：立即释放尚在队列中的上下文（正在 delay 的当前项由 PumpAsync 的取消分支释放）。
        while (_queue.TryDequeue(out var item))
            DisposeSafely(item.AppKey, item.Context);

        _cts.Cancel();
        if (_pump is not null)
        {
            try
            {
                await _pump.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 忽略停机取消。
            }
        }
    }

    private static TimeSpan GetRemaining(long dueTimestamp)
    {
        var remainingTicks = dueTimestamp - Stopwatch.GetTimestamp();
        if (remainingTicks <= 0)
            return TimeSpan.Zero;

        return TimeSpan.FromSeconds((double)remainingTicks / Stopwatch.Frequency);
    }

    private void DisposeSafely(string appKey, IDisposable context)
    {
        try
        {
            context.Dispose();
        }
        catch (Exception ex)
        {
            // 释放是尽力而为：失败只诊断，不上抛。
            _logger?.LogWarning(
                ex,
                "AppRetirementHostedService 释放旧应用上下文失败（已忽略）：AppKey={AppKey}",
                AppKeyValidator.ToSafeText(appKey));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        try
        {
            StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch
        {
            // Dispose 不抛出。
        }

        _signal.Dispose();
        _cts.Dispose();
    }
}