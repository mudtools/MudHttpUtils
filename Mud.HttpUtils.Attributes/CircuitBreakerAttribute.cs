namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注方法启用熔断保护。
/// </summary>
/// <remarks>
/// 达到失败阈值后熔断 <see cref="BreakDurationSeconds"/> 秒，期间请求被直接拒绝。
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class CircuitBreakerAttribute : Attribute
{
    /// <summary>
    /// 初始化熔断参数。
    /// </summary>
    /// <param name="failureThreshold">失败阈值。</param>
    public CircuitBreakerAttribute(int failureThreshold = 5)
    {
        FailureThreshold = failureThreshold;
    }

    /// <summary>
    /// 获取或设置失败阈值：连续失败次数，或采样窗口内的失败率百分比。
    /// </summary>
    public int FailureThreshold { get; set; }

    /// <summary>
    /// 获取或设置熔断持续时间（秒）。
    /// </summary>
    public int BreakDurationSeconds { get; set; } = 30;

    /// <summary>
    /// 获取或设置采样窗口长度（秒）。
    /// </summary>
    /// <remarks>
    /// 为 0 时按连续失败次数熔断；大于 0 时按窗口内失败率熔断，<see cref="FailureThreshold"/> 表示百分比（1-100）。
    /// </remarks>
    public int SamplingDurationSeconds { get; set; } = 0;

    /// <summary>
    /// 获取或设置采样窗口内的最小请求数，仅在 <see cref="SamplingDurationSeconds"/> 大于 0 时生效。
    /// </summary>
    public int MinimumThroughput { get; set; } = 10;
}
