namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注方法声明方法级重试策略。
/// </summary>
/// <remarks>
/// 默认仅幂等方法（GET/HEAD/OPTIONS/PUT/DELETE/TRACE）重试，POST/PATCH 等静默跳过，需显式开启 <see cref="AllowNonIdempotent"/>。
/// 本特性只覆盖重试次数、延迟与指数退避三项，其余取自全局重试配置。
/// 标注后全局重试策略对该方法不生效。
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RetryAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="RetryAttribute"/>，指定最大重试次数。
    /// </summary>
    /// <param name="maxRetries">最大重试次数（不含首次调用）。</param>
    public RetryAttribute(int maxRetries = 3)
    {
        MaxRetries = maxRetries;
    }

    /// <summary>
    /// 初始化 <see cref="RetryAttribute"/>，同时指定最大重试次数与重试延迟。
    /// </summary>
    /// <param name="maxRetries">最大重试次数。</param>
    /// <param name="delayMilliseconds">重试延迟（毫秒）。</param>
    public RetryAttribute(int maxRetries, int delayMilliseconds)
    {
        MaxRetries = maxRetries;
        DelayMilliseconds = delayMilliseconds;
    }

    /// <summary>最大重试次数。</summary>
    public int MaxRetries { get; set; }

    /// <summary>重试延迟（毫秒）。</summary>
    public int DelayMilliseconds { get; set; } = 1000;

    /// <summary>是否使用指数退避策略。</summary>
    public bool UseExponentialBackoff { get; set; } = true;

    /// <summary>
    /// 是否允许对非幂等 HTTP 方法（POST/PATCH 等）重试。默认 false。
    /// </summary>
    /// <remarks>
    /// 为 true 时生成的请求带重试放行标记，重试决策层据此放行。
    /// 仅对确认服务端幂等（如带幂等键）的接口开启。
    /// </remarks>
    public bool AllowNonIdempotent { get; set; }
}
