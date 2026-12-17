namespace Mud.HttpUtils.Resilience;

/// <summary>
/// 弹性策略相关常量定义。
/// </summary>
public static class ResilienceConstants
{
    /// <summary>
    /// 用于标记请求已由方法级弹性策略包装，装饰器应跳过全局弹性策略的属性键。
    /// </summary>
    /// <remarks>
    /// 当生成的代码使用方法级弹性特性（[Retry]、[CircuitBreaker]、[Timeout]）时，
    /// 会在 HttpRequestMessage.Properties 中设置此键，以避免与 ResilientHttpClient 装饰器的全局弹性策略产生双重包装。
    /// 此常量引用 <see cref="HttpExecutionConstants.SkipResiliencePropertyKey"/> 以保持单一真相源。
    /// </remarks>
    public const string SkipResiliencePropertyKey = HttpExecutionConstants.SkipResiliencePropertyKey;

    /// <summary>
    /// 应用维度属性键：随请求传递当前应用上下文的 AppKey。
    /// </summary>
    /// <remarks>
    /// 执行器在调用弹性包装前写入；策略作用域解析器读取后把 AppKey 追加进作用域键，
    /// 使多应用共用同名客户端与同一 host 时熔断与超时计数不跨应用共享。无应用上下文时不写入该键。
    /// </remarks>
    public const string AppKeyPropertyKey = HttpExecutionConstants.AppKeyPropertyKey;
}
