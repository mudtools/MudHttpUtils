// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Mud.HttpUtils.Observability;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Mud.HttpUtils;

/// <summary>
/// Mud.HttpUtils HTTP 客户端的指标源。
/// </summary>
/// <remarks>
/// 提供 Prometheus 兼容的 Meter，包含请求计数、耗时直方图、缓存命中、令牌刷新、重试、熔断器状态等指标。
/// 当无 MeterListener 订阅时，Counter/Histogram 的 Add/Record 调用本身已是零开销（.NET Runtime 内联短路）。
/// 此静态源放在 Abstractions 项目中，以便 TokenManagerBase / EnhancedHttpClient / PollyResiliencePolicyProvider 共用。
/// </remarks>
public static class MudHttpMeter
{
    /// <summary>
    /// Meter 名称，遵循 OTel 命名约定。
    /// </summary>
    public const string MeterName = "Mud.HttpUtils.HttpClient";

    /// <summary>
    /// Meter 版本，与包版本保持一致。
    /// </summary>
    public const string Version = "2.0.0";

    /// <summary>
    /// 静态 Meter 实例。在整个进程生命周期内共享。
    /// </summary>
    public static readonly Meter Instance = new(MeterName, Version);

    /// <summary>
    /// 是否存在 Meter 监听器（任一内建 instrument 处于 Enabled 状态）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// Counter/Histogram 的 Add/Record 在无监听器时本身已是空操作，真正的开销在于
    /// 调用点构造的 tag 数组。调用方据此在构造 tags 之前短路，实现零监听场景零分配。
    /// </para>
    /// <para>
    /// <see cref="System.Diagnostics.Metrics.Meter"/> 未提供 HasListeners，故以各内建 instrument 的
    /// <c>Enabled</c> 属性聚合判定：任一 instrument 被监听器启用即视为存在消费者。
    /// 各 TFM（含 netstandard2.0 经 System.Diagnostics.DiagnosticSource 8.0.1）语义一致。
    /// </para>
    /// </remarks>
    public static bool HasListeners =>
        RequestCounter.Enabled
        || RequestDuration.Enabled
        || CacheCounter.Enabled
        || TokenRefreshCounter.Enabled
        || TokenRefreshDuration.Enabled
        || RetryCounter.Enabled
        || CircuitBreakerState.Enabled
        || TokenRecoveryCounter.Enabled
        || TokenRefreshSuppressedCounter.Enabled
        || DownloadBytesCounter.Enabled
        || DownloadDuration.Enabled;

    /// <summary>
    /// HTTP 请求计数（维度：client_name, method, host, status_code, outcome）。
    /// </summary>
    public static readonly Counter<long> RequestCounter =
        Instance.CreateCounter<long>(
            "mud.http.requests",
            unit: "{request}",
            description: "HTTP 请求总数");

    /// <summary>
    /// HTTP 请求耗时直方图（毫秒）。
    /// </summary>
    public static readonly Histogram<double> RequestDuration =
        Instance.CreateHistogram<double>(
            "mud.http.request.duration",
            unit: "ms",
            description: "HTTP 请求耗时分布");

    /// <summary>
    /// HTTP 响应缓存命中/未命中计数（维度：client_name, outcome）。
    /// </summary>
    public static readonly Counter<long> CacheCounter =
        Instance.CreateCounter<long>(
            "mud.http.cache",
            unit: "{operation}",
            description: "HTTP 响应缓存命中/未命中计数");

    /// <summary>
    /// 令牌刷新计数（维度：token_manager_key, outcome）。
    /// </summary>
    public static readonly Counter<long> TokenRefreshCounter =
        Instance.CreateCounter<long>(
            "mud.token.refresh",
            unit: "{operation}",
            description: "令牌刷新次数与结果");

    /// <summary>
    /// 令牌刷新耗时直方图（毫秒）。
    /// </summary>
    public static readonly Histogram<double> TokenRefreshDuration =
        Instance.CreateHistogram<double>(
            "mud.token.refresh.duration",
            unit: "ms",
            description: "令牌刷新耗时分布");

    /// <summary>
    /// HTTP 请求重试次数（维度：policy_key, outcome, retry_count）。
    /// </summary>
    public static readonly Counter<long> RetryCounter =
        Instance.CreateCounter<long>(
            "mud.http.retry",
            unit: "{retry}",
            description: "HTTP 请求重试次数");

    /// <summary>
    /// 熔断器状态 ObservableGauge（0=Closed, 1=HalfOpen, 2=Open），维度：policy_key。
    /// </summary>
    public static readonly ObservableGauge<int> CircuitBreakerState =
        Instance.CreateObservableGauge<int>(
            "mud.http.circuit_breaker.state",
            observeValues: () => CircuitBreakerStateObserver.CurrentStates,
            unit: "{state}",
            description: "熔断器当前状态（0=Closed, 1=HalfOpen, 2=Open）");

    /// <summary>
    /// 令牌恢复计数（维度：token_manager_key, outcome）。
    /// 在 TokenRecoveryDelegatingHandler 收到 401 后触发令牌刷新并重试时记录。
    /// </summary>
    public static readonly Counter<long> TokenRecoveryCounter =
        Instance.CreateCounter<long>(
            "mud.token.recovery",
            unit: "{operation}",
            description: "令牌恢复（401 重试）次数与结果");

    /// <summary>
    /// 令牌刷新因负缓存窗口被抑制的次数（维度：token_manager_key）。
    /// 刷新失败后的窗口期内，后续调用直接重抛上次异常并计一次。
    /// </summary>
    public static readonly Counter<long> TokenRefreshSuppressedCounter =
        Instance.CreateCounter<long>("mud.token.refresh.suppressed", unit: "{operation}",
            description: "因刷新失败负缓存窗口而跳过的刷新次数");

    /// <summary>
    /// 文件下载字节数计数（维度：client_name, outcome）。
    /// 仅统计响应体下载阶段（不含等待响应头时间）。
    /// </summary>
    public static readonly Counter<long> DownloadBytesCounter =
        Instance.CreateCounter<long>(
            "mud.http.download.bytes",
            unit: "{byte}",
            description: "文件下载字节数");

    /// <summary>
    /// 文件下载耗时直方图（毫秒，维度：client_name, outcome）。
    /// 仅测量响应体下载阶段耗时（不含等待响应头时间）。
    /// </summary>
    public static readonly Histogram<double> DownloadDuration =
        Instance.CreateHistogram<double>(
            "mud.http.download.duration",
            unit: "ms",
            description: "文件下载耗时分布（仅响应体下载阶段）");

    private static readonly IReadOnlyCollection<string> s_defaultAllowlist = MudHttpObservabilityOptions.MetricTagAllowlist;
    private static IReadOnlyCollection<string>? s_lookupSource;
    private static volatile HashSet<string>? s_lookup;

    /// <summary>
    /// policy_key 维度键的字面量定义，供 Gauges、Activity 事件与弹性提供器共用。
    /// public 以便 Resilience 项目直接引用（无 InternalsVisibleTo）。
    /// </summary>
    public const string PolicyKeyTag = "policy_key";

    /// <summary>
    /// 按 <see cref="MudHttpObservabilityOptions.MetricTagAllowlist"/> 过滤指标维度，白名单之外的 tag 被丢弃，用于约束标签基数。所有指标写入点统一调用本方法。
    /// </summary>
    /// <remarks>
    /// 白名单引用未变更时直接返回原数组（零分配）；替换后按引用变更重建查找集。
    /// </remarks>
    public static KeyValuePair<string, object?>[] FilterTags(KeyValuePair<string, object?>[] tags)
    {
        var allowlist = MudHttpObservabilityOptions.MetricTagAllowlist;

        // 默认白名单 = 当前全部内建维度：跳过过滤（零分配快路径）
        if (ReferenceEquals(allowlist, s_defaultAllowlist))
            return tags;

        var lookup = EnsureLookup(allowlist);

        var filtered = new List<KeyValuePair<string, object?>>(tags.Length);
        foreach (var tag in tags)
        {
            if (lookup.Contains(tag.Key))
                filtered.Add(tag);
        }

        return filtered.ToArray();
    }

    /// <summary>
    /// 判断指定 tag 键是否在当前 <see cref="MudHttpObservabilityOptions.MetricTagAllowlist"/> 内。
    /// 供 ObservableGauge 等逐值写入点在回调内做一次性键判定（避免逐 Measurement 的数组分配）。
    /// </summary>
    /// <remarks>
    /// 与 <see cref="FilterTags"/> 共享 <see cref="EnsureLookup"/> 的查找集与引用变更检测逻辑（单一事实源）。
    /// </remarks>
    internal static bool IsTagAllowed(string key)
    {
        var allowlist = MudHttpObservabilityOptions.MetricTagAllowlist;

        // 默认白名单 = 当前全部内建维度：快路径
        if (ReferenceEquals(allowlist, s_defaultAllowlist))
            return true;

        return EnsureLookup(allowlist).Contains(key);
    }

    /// <summary>
    /// 获取（或按引用变更重建）当前白名单对应的 Ordinal 查找集。FilterTags 与 IsTagAllowed 共用。
    /// </summary>
    private static HashSet<string> EnsureLookup(IReadOnlyCollection<string> allowlist)
    {
        var lookup = s_lookup;
        if (lookup is null || !ReferenceEquals(s_lookupSource, allowlist))
        {
            lookup = new HashSet<string>(
                allowlist ?? Array.Empty<string>(),
                StringComparer.Ordinal);
            s_lookupSource = allowlist;
            s_lookup = lookup;
        }

        return lookup;
    }
}

/// <summary>
/// 熔断器状态枚举。
/// </summary>
public enum CircuitBreakerState
{
    /// <summary>关闭（正常放行请求）</summary>
    Closed = 0,

    /// <summary>半开（允许试探请求）</summary>
    HalfOpen = 1,

    /// <summary>开启（快速拒绝请求）</summary>
    Open = 2
}

/// <summary>
/// 熔断器状态观察器，维护所有 policyKey 的当前状态，供 <see cref="MudHttpMeter.CircuitBreakerState"/> ObservableGauge 读取。
/// </summary>
/// <remarks>
/// 使用 <see cref="ConcurrentDictionary{TKey, TValue}"/> 实现无锁读写。Polly v7 经典 API 无原生状态变更事件，需在 onBreak/onReset/onHalfOpen 回调中调用 <see cref="SetState"/>。
/// <para>不变量：policy key 必须有界（静态常量或方法级派生键，基数以接口方法数为上界），禁止按请求派生，否则字典无界增长。</para>
/// </remarks>
public static class CircuitBreakerStateObserver
{
    private static readonly ConcurrentDictionary<string, CircuitBreakerState> s_states = new();

    /// <summary>
    /// 应用作用域分隔符：per-app 提供器写入的状态键为应用键加分隔符加策略键，
    /// 全局单例提供器的状态键不含分隔符。
    /// </summary>
    internal const char AppScopeSeparator = '\u001F';

    /// <summary>
    /// 设置指定 policyKey 的熔断器状态。
    /// </summary>
    /// <param name="policyKey">策略键（由调用方派生，例如 "circuitBreaker" 或 "method:CB=..."）。</param>
    /// <param name="state">新的熔断器状态。</param>
    public static void SetState(string policyKey, CircuitBreakerState state)
    {
        if (string.IsNullOrEmpty(policyKey))
            return;

        s_states[policyKey] = state;

        var stateString = state.ToString();

        // 将熔断器状态写入当前 Activity tag（仅 Mud Activity）
        var activity = Activity.Current;
        if (activity != null && MudHttpActivitySource.IsMudActivity(activity))
            activity.SetTag(MudHttpActivitySource.Tags.MudCircuitBreakerState, stateString);

        // 写入 DiagnosticSource 事件 + Activity Event（G28：门控前移 + 惰性 tags 工厂，消除 tags 先构造）
        if (MudHttpActivitySource.EventsEnabled)
        {
            MudHttpActivitySource.AddActivityEvent(
                MudHttpDiagnosticNames.CircuitBreakerStateChanged,
                () => new CircuitBreakerDiagnosticPayload(policyKey, stateString),
                MudHttpDiagnosticNames.CircuitBreakerStateChanged,
                () => new[]
                {
                    new KeyValuePair<string, object?>(MudHttpMeter.PolicyKeyTag, policyKey),
                    new KeyValuePair<string, object?>("state", stateString),
                });
        }
    }

    /// <summary>
    /// 移除指定 policyKey 的状态记录。
    /// </summary>
    /// <param name="policyKey">策略键。</param>
    public static bool RemoveState(string policyKey)
    {
        if (string.IsNullOrEmpty(policyKey))
            return false;

        return s_states.TryRemove(policyKey, out _);
    }

    /// <summary>
    /// 移除具有指定前缀的全部状态记录，供 per-app 解析器在应用失效或销毁时清理。
    /// </summary>
    /// <param name="prefix">状态键前缀。</param>
    /// <returns>实际移除的条目数。</returns>
    internal static int RemoveByPrefix(string prefix)
    {
        if (string.IsNullOrEmpty(prefix))
            return 0;

        var removed = 0;
        foreach (var key in s_states.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal) && s_states.TryRemove(key, out _))
                removed++;
        }

        return removed;
    }

    /// <summary>
    /// 移除全部带应用作用域前缀的状态记录，不影响全局单例提供器的条目。
    /// </summary>
    /// <returns>实际移除的条目数。</returns>
    internal static int ClearAppScoped()
    {
        var removed = 0;
        foreach (var key in s_states.Keys)
        {
            if (key.IndexOf(AppScopeSeparator) >= 0 && s_states.TryRemove(key, out _))
                removed++;
        }

        return removed;
    }

    /// <summary>
    /// 获取所有 policyKey 的当前状态，作为 ObservableGauge 的观测值集合。
    /// </summary>
    /// <returns>观测值集合。</returns>
    /// <remarks>
    /// 回调内仅做一次性 <c>policy_key</c> 白名单键判定（<see cref="MudHttpMeter.IsTagAllowed"/>），
    /// 不做逐 Measurement 的 <see cref="MudHttpMeter.FilterTags"/>（数组分配）；
    /// 白名单收缩移除 <c>policy_key</c> 时，Measurement 不携带任何 tags。
    /// </remarks>
    public static IEnumerable<Measurement<int>> CurrentStates
    {
        get
        {
            var includeKey = MudHttpMeter.IsTagAllowed(MudHttpMeter.PolicyKeyTag);
            foreach (var kvp in s_states)
            {
                // CR-02：存储键可能带"{appKey}\u001F"前缀（跨应用隔离），对外 tag 仍暴露可读的 policyKey。
                var displayKey = StripAppScope(kvp.Key);
                yield return includeKey
                    ? new Measurement<int>((int)kvp.Value,
                        new KeyValuePair<string, object?>(MudHttpMeter.PolicyKeyTag, displayKey))
                    : new Measurement<int>((int)kvp.Value);
            }
        }
    }

    private static string StripAppScope(string key)
    {
        var idx = key.IndexOf(AppScopeSeparator);
        return idx >= 0 ? key.Substring(idx + 1) : key;
    }

    /// <summary>
    /// 清空所有状态记录（仅供测试使用）。
    /// </summary>
    public static void Clear() => s_states.Clear();
}
