// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

// -------------------------------------------------------------------------------------------------
//  生命周期：Dispose 链（可重入 + 每步幂等）与 internal 测试观测钩子
//  TokenManagerBase partial: shares all private state with the main file.
// -------------------------------------------------------------------------------------------------
public abstract partial class TokenManagerBase
{
    /// <inheritdoc />
    // 释放顺序：停止维护定时器 → 释放锁表 → 释放缓存；各步骤自身幂等，且不以 _disposed 早退。
    // 锁表不释放信号量，以保证在途等待者的 Release 不抛 ObjectDisposedException。
    protected virtual void Dispose(bool disposing)
    {
        _disposed = true;                        // 幂等置位（volatile 写）

        if (!disposing)
            return;

        StopMaintenanceTimers();                 // 内部幂等（_timersStopped 一次性标志）
        _keyedLockTable.Dispose();               // 现有实现已幂等（全量置 Retired + Clear）
        _tokenCache.Dispose();                   // 两个缓存实现均自带 _disposed 守卫
    }

    /// <summary>
    /// 维护定时器是否仍在运行。
    /// </summary>
    internal bool TimersActive => !_timersStopped;

    /// <summary>
    /// 是否已释放，供后台刷新服务区分「已释放应反注册」与「暂不可用」。
    /// </summary>
    internal bool IsDisposed => _disposed;

    /// <summary>
    /// 作用域缓存当前条目数。
    /// </summary>
    internal int CacheCountInternal => _tokenCache.Count;

    /// <summary>
    /// 是否已置下待 LRU 收敛的标记。
    /// </summary>
    internal bool CompactRequestedForTest => Volatile.Read(ref _compactRequested) == 1;

    /// <summary>
    /// 同步执行一次维护回调，等价于定时器触发一次。
    /// </summary>
    internal void RunMaintenanceForTest() => CleanupExpiredTokens(null);

    /// <inheritdoc />
    public virtual void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
