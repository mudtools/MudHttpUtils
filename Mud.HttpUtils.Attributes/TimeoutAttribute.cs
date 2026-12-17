namespace Mud.HttpUtils.Attributes;

/// <summary>
/// 标注方法级的请求超时时间（毫秒）。
/// </summary>
/// <remarks>
/// 与方法级重试一致，标注本特性的方法只应用本方法的超时，全局超时配置对其不生效。
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class TimeoutAttribute : Attribute
{
    /// <summary>
    /// 初始化 <see cref="TimeoutAttribute"/>，指定该方法的超时时间。
    /// </summary>
    /// <param name="timeoutMilliseconds">超时时间（毫秒），必须为正数。</param>
    public TimeoutAttribute(int timeoutMilliseconds)
    {
        TimeoutMilliseconds = timeoutMilliseconds;
    }

    /// <summary>
    /// 获取或设置超时时间（毫秒）。
    /// </summary>
    public int TimeoutMilliseconds { get; set; }
}
