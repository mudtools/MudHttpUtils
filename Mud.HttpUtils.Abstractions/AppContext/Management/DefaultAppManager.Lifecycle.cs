// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

public partial class DefaultAppManager<TAppContext>
    where TAppContext : IMudAppContext
{
    /// <summary>
    /// 被替换或移除的旧上下文延迟释放窗口，<c>TimeSpan.Zero</c> 或负值表示立即释放。
    /// </summary>
    /// <remarks>
    /// 延迟覆盖典型请求时长，避免在途请求因上下文提前释放而失败。
    /// 派生类可覆盖本值调整窗口。
    /// </remarks>
    protected virtual TimeSpan RetireDelay => TimeSpan.FromSeconds(60);

    /// <summary>
    /// 延迟释放不再被注册表持有的上下文，尽力而为，失败只上报。
    /// </summary>
    /// <param name="context">旧上下文；<c>null</c> 或未实现 <see cref="IDisposable"/> 时为空操作。</param>
    private void Retire(TAppContext? context)
    {
        if (context is not IDisposable disposable)
            return;

        var delay = RetireDelay;
        if (delay <= TimeSpan.Zero)
        {
            DisposeRetired(context.AppKey, disposable);
            return;
        }

        _ = Task.Delay(delay).ContinueWith(
            static (_, state) =>
            {
                var (appKey, target) = ((string, IDisposable))state!;
                DisposeRetired(appKey, target);
            },
            (context.AppKey, disposable),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>
    /// 释放并上报失败，不上抛。
    /// </summary>
    /// <remarks>释放失败不得把已提交的配置变更表现为失败，异常经诊断委托上报。</remarks>
    private static void DisposeRetired(string? appKey, IDisposable disposable)
    {
        try
        {
            disposable.Dispose();
        }
        catch (Exception ex)
        {
            // Abstractions 层无日志依赖，经可注入委托输出诊断（由 Client 层接线到 ILogger）。
            AppManagerDiagnostics.ContextDisposeFailed?.Invoke(ex, appKey ?? string.Empty);
        }
    }
}
