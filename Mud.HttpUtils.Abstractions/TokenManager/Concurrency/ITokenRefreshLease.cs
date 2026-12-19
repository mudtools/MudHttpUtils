// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 跨进程令牌刷新去重租约契约 —— 多实例部署下，同一归属键的并发刷新经分布式租约去重，避免各实例各自发起真实刷新。
/// </summary>
/// <remarks>
/// 定义在抽象层（由 <see cref="TokenManagerBase"/> 消费），不得感知具体存储实现；下游自建去重器可经本契约薄包装接入。
/// 租约键须在刷新归属维度唯一，租约必须带 TTL（持有方崩溃时自动过期，不产生永久死锁），释放须校验所有权以免迟到释放误删新持有方。
/// 存储不可用时获取应返回 <c>null</c>（fail-open），不得抛异常阻断令牌获取主路径。
/// </remarks>
public interface ITokenRefreshLease
{
    /// <summary>尝试获取刷新租约。</summary>
    /// <param name="leaseKey">租约键（刷新归属维度唯一）。</param>
    /// <param name="leaseTime">租约 TTL（必须 &gt; <see cref="TimeSpan.Zero"/>；实现方据此设置自动过期）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>
    /// 获取成功返回租约句柄（调用方刷新完成后必须 <see cref="ITokenRefreshLeaseHandle.ReleaseAsync"/>）；
    /// 已被其他实例持有或存储不可用时返回 <c>null</c>（fail-open，不抛异常）。
    /// </returns>
    Task<ITokenRefreshLeaseHandle?> TryAcquireAsync(string leaseKey, TimeSpan leaseTime, CancellationToken cancellationToken = default);
}
