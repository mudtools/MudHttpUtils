// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Mud.HttpUtils;

/// <summary>
/// 应用上下文延迟退役调度器（CR-04）。
/// 将"延迟释放旧上下文"的调度职责从 <see cref="DefaultAppManager{TAppContext}"/> 剥离，
/// 使容器托管路径（HostedService）可统一 flush / 取消，避免 fire-and-forget 在停机时失控。
/// </summary>
internal interface IAppRetirementScheduler
{
    /// <summary>
    /// 在 <paramref name="delay"/> 之后释放 <paramref name="context"/>。
    /// <paramref name="delay"/> ≤ <see cref="TimeSpan.Zero"/> 时立即同步释放（逃生闸门语义保持不变）。
    /// </summary>
    /// <param name="appKey">所属应用标识（仅用于诊断）。</param>
    /// <param name="context">待释放的旧上下文。</param>
    /// <param name="delay">延迟窗口。</param>
    void Schedule(string appKey, IDisposable context, TimeSpan delay);
}

/// <summary>
/// 默认退役调度器：保留既有 <c>Task.Delay(...).ContinueWith(...)</c> 行为。
/// 作为无 DI 构造路径与"容器未托管 HostedService"时的兼容回退。
/// </summary>
internal sealed class TaskDelayRetirementScheduler : IAppRetirementScheduler
{
    // CR-04/CR-05：无可变状态，直接 new 使用（避免静态单例字段触发架构护栏"静态可变字段"门禁）。

    /// <inheritdoc />
    public void Schedule(string appKey, IDisposable context, TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            DisposeSafely(appKey, context);
            return;
        }

        _ = Task.Delay(delay).ContinueWith(
            static (_, state) =>
            {
                var (key, target) = ((string, IDisposable))state!;
                DisposeSafely(key, target);
            },
            (appKey, context),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void DisposeSafely(string appKey, IDisposable context)
    {
        try
        {
            context.Dispose();
        }
        catch (Exception ex)
        {
            // 释放失败被吞是有意为之（不能把已提交的配置变更表现为失败），但必须可观测。
            AppManagerDiagnostics.ContextDisposeFailed?.Invoke(ex, appKey ?? string.Empty);
        }
    }
}