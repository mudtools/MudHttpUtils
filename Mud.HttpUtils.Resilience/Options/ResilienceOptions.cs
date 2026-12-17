// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Polly.Timeout;

namespace Mud.HttpUtils.Resilience;

/// <summary>
/// Mud.HttpUtils.Resilience 弹性策略配置选项。
/// </summary>
public class ResilienceOptions
{
    /// <summary>
    /// 配置节的名称。
    /// </summary>
    public const string SectionName = "MudHttpResilience";

    /// <summary>
    /// 重试策略配置。
    /// </summary>
    public RetryOptions Retry { get; set; } = new();

    /// <summary>
    /// 超时策略配置。
    /// </summary>
    public TimeoutOptions Timeout { get; set; } = new();

    /// <summary>
    /// Polly 超时策略实现方式，默认 <see cref="TimeoutStrategy.Optimistic"/>。
    /// </summary>
    /// <remarks>
    /// Optimistic 经 linked token 把取消下发给内层，避免重试与在途请求重叠，前提是执行路径全程观察
    /// <see cref="System.Threading.CancellationToken"/>；Pessimistic 到点即抛，不等待内层确认取消。
    /// 两种策略超时均抛 <see cref="TimeoutRejectedException"/>。
    /// </remarks>
    public TimeoutStrategy TimeoutStrategy { get; set; } = TimeoutStrategy.Optimistic;

    /// <summary>
    /// 熔断策略配置。
    /// </summary>
    public CircuitBreakerOptions CircuitBreaker { get; set; } = new();

    /// <summary>
    /// 获取或设置请求克隆的最大内容大小（字节），默认 10MB。
    /// </summary>
    /// <remarks>
    /// 超过此大小的请求将跳过重试策略，避免克隆开销。
    /// 设置为 -1 表示不限制大小（不推荐）。
    /// </remarks>
    public long MaxCloneContentSize { get; set; } = HttpRequestMessageCloner.DefaultMaxContentSize;

    /// <summary>
    /// 弹性策略的作用域，默认 <see cref="ResiliencePolicyScope.PerHost"/>。
    /// </summary>
    /// <remarks>
    /// <see cref="ResiliencePolicyScope.PerHost"/>：不同 host 与命名客户端各自独立熔断，避免跨服务故障放大；
    /// <see cref="ResiliencePolicyScope.Global"/>：全进程共享。
    /// </remarks>
    public ResiliencePolicyScope PolicyScope { get; set; } = ResiliencePolicyScope.PerHost;

    /// <summary>
    /// 策略缓存容量上限，默认 512。
    /// </summary>
    /// <remarks>
    /// 超限时按插入序淘汰最旧条目（每轮约 1/8，至少 1 条）并记 Warning，容量为软上限。
    /// </remarks>
    public int MaxPolicyCacheSize { get; set; } = 512;
}
