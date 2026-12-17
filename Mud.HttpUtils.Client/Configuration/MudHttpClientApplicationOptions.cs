// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 配置命名 HttpClient 的全局选项。
/// </summary>
/// <remarks>
/// 从配置节 MudHttpClients 绑定；<see cref="Clients"/> 的键须与注册时的客户端名称完全一致。
/// </remarks>
/// <example>
/// <code>
/// {
/// "MudHttpClients": {
/// "DefaultClientName": "Default",
/// "AllowedDomains": [ "api.example.com" ],
/// "Clients": { "Default": { "BaseAddress": "https://api.example.com", "TimeoutSeconds": 30 } }
/// }
/// }
/// </code>
/// </example>
public class MudHttpClientApplicationOptions
{
    /// <summary>
    /// 配置节名称
    /// </summary>
    public const string SectionName = "MudHttpClients";

    /// <summary>
    /// 命名的 HttpClient 配置集合
    /// </summary>
    /// <remarks>
    /// 键为客户端名称，值为该客户端的配置选项；名称按 <see cref="StringComparer.Ordinal"/> 区分大小写，
    /// 须与注册名完全一致。
    /// </remarks>
    public Dictionary<string, MudHttpClientOptions> Clients { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// 默认客户端名称
    /// </summary>
    /// <remarks>
    /// 当未指定特定客户端时使用的默认客户端名称。
    /// 如果未设置，将使用第一个配置的客户端。
    /// </remarks>
    public string? DefaultClientName { get; set; }

    /// <summary>
    /// 全局允许的域名白名单
    /// </summary>
    /// <remarks>
    /// <para>配置后会在应用启动时自动调用 <see cref="UrlValidator.ConfigureAllowedDomains"/> 设置白名单。</para>
    /// <para>所有 HttpClient 实例共享此白名单。白名单内的域名无需 <see cref="MudHttpClientOptions.AllowCustomBaseUrls"/> 即可直接访问。</para>
    /// <para>如需在运行时动态修改白名单，可使用 <see cref="UrlValidator.AddAllowedDomain"/> 和 <see cref="UrlValidator.RemoveAllowedDomain"/>。</para>
    /// </remarks>
    public List<string> AllowedDomains { get; set; } = [];

    /// <summary>
    /// 是否允许白名单域名使用非 HTTPS 协议。默认 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// 默认白名单域名仍强制 HTTPS（回环地址豁免，保留本地开发）；确需在完全受信内网使用 HTTP 时
    /// 显式开启本开关。
    /// </remarks>
    public bool AllowInsecureWhitelistedDomains { get; set; }

    /// <summary>
    /// HTTP 响应缓存配置。
    /// </summary>
    /// <remarks>
    /// 仅在未手动注册 <see cref="IHttpResponseCache"/> 实现时生效（先注册者胜）。
    /// </remarks>
    /// <example>
    /// <code>
    /// {
    /// "MudHttpClients": {
    /// "ResponseCache": { "MaxCacheSize": 5000, "CleanupIntervalSeconds": 30 }
    /// }
    /// }
    /// </code>
    /// </example>
    public ResponseCacheOptions ResponseCache { get; set; } = new();
}

/// <summary>
/// HTTP 响应缓存配置选项
/// </summary>
public class ResponseCacheOptions
{
    /// <summary>
    /// 默认最大缓存条目数。
    /// </summary>
    public const int DefaultMaxCacheSize = 1000;

    /// <summary>
    /// 默认清理间隔（秒）。
    /// </summary>
    public const int DefaultCleanupIntervalSeconds = 60;

    private int _maxCacheSize = DefaultMaxCacheSize;
    private int _cleanupIntervalSeconds = DefaultCleanupIntervalSeconds;

    /// <summary>
    /// 最大缓存条目数，默认 <see cref="DefaultMaxCacheSize"/>（1000）。必须大于 0。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于等于 0 的值时抛出。</exception>
    public int MaxCacheSize
    {
        get => _maxCacheSize;
        set => _maxCacheSize = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxCacheSize), "最大缓存条目数必须大于 0。");
    }

    /// <summary>
    /// 清理间隔（秒），默认 <see cref="DefaultCleanupIntervalSeconds"/>（60 秒）。必须大于 0。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设置小于等于 0 的值时抛出。</exception>
    public int CleanupIntervalSeconds
    {
        get => _cleanupIntervalSeconds;
        set => _cleanupIntervalSeconds = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(CleanupIntervalSeconds), "清理间隔必须大于 0 秒。");
    }
}
