namespace Mud.HttpUtils;

/// <summary>
/// 令牌恢复配置选项，用于控制 401 响应时的自动令牌刷新与重试行为。
/// </summary>
public class TokenRecoveryOptions
{
    /// <summary>
    /// 配置节的名称。
    /// </summary>
    public const string SectionName = "MudHttpTokenRecovery";

    /// <summary>
    /// 获取或设置是否启用令牌恢复机制，默认 true。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 获取或设置令牌恢复的最大重试次数，默认 1。
    /// 设置为 0 可禁用恢复重试。必须大于等于 0。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于 0 的值时抛出。</exception>
    public int RecoveryMaxRetries
    {
        get => _recoveryMaxRetries;
        set => _recoveryMaxRetries = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(RecoveryMaxRetries), "最大重试次数不能为负数。");
    }
    private int _recoveryMaxRetries = 1;

    private string _tokenScheme = "Bearer";

    /// <summary>
    /// 获取或设置令牌的认证方案（如 "Bearer"、"Basic"），默认 "Bearer"。
    /// 不能为 null 或空字符串。
    /// </summary>
    /// <exception cref="ArgumentException">设置 null 或空字符串时抛出。</exception>
    public string TokenScheme
    {
        get => _tokenScheme;
        set => _tokenScheme = !string.IsNullOrEmpty(value) ? value : throw new ArgumentException("令牌认证方案不能为 null 或空字符串。", nameof(TokenScheme));
    }

    /// <summary>
    /// 令牌刷新的超时兜底（秒），默认 30。
    /// 刷新任务不受调用方取消影响，本超时防止远端挂起导致恢复流程无限期阻塞；超时抛 <see cref="TimeoutException"/> 并按刷新失败返回 401。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于等于 0 的值时抛出。</exception>
    public double RefreshTimeoutSeconds
    {
        get => _refreshTimeoutSeconds;
        set => _refreshTimeoutSeconds = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(RefreshTimeoutSeconds), "刷新超时秒数必须大于 0。");
    }
    private double _refreshTimeoutSeconds = 30;

    /// <summary>
    /// 等待令牌刷新的硬墙钟（秒）。默认 <c>0</c> 表示自动：取
    /// <see cref="RefreshTimeoutSeconds"/> + 5 秒余量（保证协作式超时先于硬墙钟生效）。
    /// <para>
    /// 语义：单个等待者对共享刷新的最长等待时间（超时抛 <see cref="TimeoutException"/>）；
    /// 同时也是共享刷新自身的取消预算 —— 防止第三方 <c>ITokenManager</c> 不响应取消时
    /// 刷新任务永久挂起。等待超时/取消后条目会出表或标记废弃，保证后续 401 可重新刷新。
    /// </para>
    /// <para>设为正数时以其为准，应大于 <see cref="RefreshTimeoutSeconds"/>。</para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于 0 的值时抛出。</exception>
    public double RefreshWaitHardTimeoutSeconds
    {
        get => _refreshWaitHardTimeoutSeconds;
        set => _refreshWaitHardTimeoutSeconds = value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(RefreshWaitHardTimeoutSeconds), "等待硬超时秒数不能为负数。");
    }
    private double _refreshWaitHardTimeoutSeconds;

    /// <summary>
    /// 401 恢复重试可缓冲的请求体最大字节数，默认 1MB（1 * 1024 * 1024）。
    /// <para>
    /// 三态体处理模型：无体按正常流程发送与恢复；可缓冲者首次发送即用缓冲回填的可重放内容、401 后用同一份字节重试；不可缓冲者原样发送，401 后返回真实响应并记录不可恢复事件。
    /// </para>
    /// <para>
    /// 设为 <c>0</c> 表示流式优先模式：不缓冲请求体、不进行 401 重试，但请求正常发送，适用于超大上传场景以降低内存峰值。
    /// </para>
    /// <para>
    /// 内存代价：并发体缓冲峰值 = 并发数 × min(体大小, limit)。默认 1MB × 100 并发 = 100MB 瞬时分配。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于 0 的值时抛出。</exception>
    public long MaxCachedRequestBodyBytes
    {
        get => _maxCachedRequestBodyBytes;
        set => _maxCachedRequestBodyBytes = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxCachedRequestBodyBytes), "请求体缓冲上限不能为负数。");
    }
    private long _maxCachedRequestBodyBytes = 1 * 1024 * 1024;

    /// <summary>
    /// 401 恢复链路的请求体缓冲策略，默认 <see cref="RequestBodyBufferingMode.Auto"/>。
    /// </summary>
    /// <remarks>
    /// <para>"不缓冲"由 <see cref="MaxCachedRequestBodyBytes"/> = 0 表达（该值下本属性无实际作用）。</para>
    /// <para>
    /// 枚举/引用类型属性不参与 <c>IConfiguration</c> 绑定的既有约定保持不变 ——
    /// 本属性通过编程式配置设置（在选项配置委托中赋值）。
    /// </para>
    /// </remarks>
    public RequestBodyBufferingMode BufferingMode { get; set; } = RequestBodyBufferingMode.Auto;

    /// <summary>
    /// 设置是否允许对非幂等方法（如 POST）执行 401 重放，默认 false。
    /// </summary>
    /// <remarks>
    /// 重放可能造成重复提交等业务副作用，仅在服务端保证 401 时请求未被处理的情况下才可开启。更精细的放行方式是按契约标记 <see cref="TokenRecoveryContext.IsRetryAllowedExplicitly"/>。
    /// </remarks>
    public bool AllowNonIdempotentRecovery { get; set; }

    /// <summary>
    /// 令牌刷新去重窗口（秒），默认 2。
    /// <para>
    /// 在去重窗口内，多个并发 401 共享同一次刷新结果，避免刷新风暴。
    /// 窗口过期后，后续 401 会触发新一轮刷新。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于 0 的值时抛出。</exception>
    public double RefreshDedupWindowSeconds
    {
        get => _refreshDedupWindowSeconds;
        set => _refreshDedupWindowSeconds = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(RefreshDedupWindowSeconds), "去重窗口秒数不能为负数。");
    }
    private double _refreshDedupWindowSeconds = 2;

    /// <summary>
    /// 刷新去重表的条目数上限，默认 1024。
    /// <para>
    /// 去重键为 <c>managerKey + US + [userId + US +] scopeKey</c>。用户级恢复时键中含 userId，
    /// 在用户基数大 + 401 风暴的场景下若无上限会构成无界内存增长。
    /// 超过上限时先清除已过期条目，仍超限则按枚举顺序淘汰多余条目（仅保证有界性，不保证精确 LRU）。
    /// </para>
    /// <para>设为较小时会以「更早失去去重保护」换取更小的内存占用；设为 1 等价于几乎不去重。</para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于等于 0 的值时抛出。</exception>
    public int MaxDedupEntries
    {
        get => _maxDedupEntries;
        set => _maxDedupEntries = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxDedupEntries), "去重表条目上限必须大于 0。");
    }
    private int _maxDedupEntries = 1024;

    /// <summary>
    /// 令牌失效判定器（可选，默认 null）。
    /// <para>
    /// 注册后，恢复执行器在「HTTP 401」之外按判定器识别以业务错误码表达令牌失效的平台响应，识别为失效即走「失效缓存令牌 → 刷新 → 重试」链路。
    /// </para>
    /// <para>
    /// 编程式注入，为 null 时仅按 HTTP 401 判定；单槽语义下多处赋值会互相覆盖，多产品线请改用 <see cref="AdditionalTokenInvalidationDetectors"/>。
    /// </para>
    /// </summary>
    public ITokenInvalidationDetector? TokenInvalidationDetector { get; set; }

    /// <summary>
    /// 追加式令牌失效判定器集合（编程式注入；与
    /// <see cref="TokenInvalidationDetector"/> 为并集语义，任一命中即判定为失效）。
    /// </summary>
    /// <remarks>
    /// 只读集合属性，多产品线各自追加时互不覆盖；求值顺序为单槽判定器优先、再按集合追加顺序，短路返回首个判定为失效者。
    /// 请在选项配置或后置配置中追加；集合为空且单槽为 null 时仅按 HTTP 401 判定失效。
    /// </remarks>
    public IList<ITokenInvalidationDetector> AdditionalTokenInvalidationDetectors { get; }
        = new List<ITokenInvalidationDetector>();

    /// <summary>
    /// 判定器检查响应时可捕获的响应体最大字节数，默认 4096（4KB）。
    /// <para>
    /// 仅当响应声明 Content-Length 且 ≤ 本上限时才会读流捕获（读毕以等价可读内容替换原内容，
    /// 调用方无感）；声明超限 / 未知长度（chunked）/ 空体一律不读流，此时判定器收到的响应体为 null，应回退到仅凭状态码判定。
    /// </para>
    /// <para>
    /// 与 <see cref="MaxCachedRequestBodyBytes"/>（请求体三态模型）正交，两者独立配置。
    /// 设为 <c>0</c> 表示禁用响应体捕获（判定器仅凭状态码工作）。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于 0 的值时抛出。</exception>
    public int MaxCapturedResponseBodyBytes
    {
        get => _maxCapturedResponseBodyBytes;
        set => _maxCapturedResponseBodyBytes = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxCapturedResponseBodyBytes), "响应体捕获上限不能为负数。");
    }
    private int _maxCapturedResponseBodyBytes = 4096;
}
