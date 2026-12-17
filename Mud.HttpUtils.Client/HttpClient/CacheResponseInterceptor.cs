// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Mud.HttpUtils.Observability;
using System.Diagnostics;

namespace Mud.HttpUtils;

/// <summary>提供 HTTP 响应缓存拦截。</summary>
/// <remarks>
/// 拦截顺序 100；缓存查找键使用原始值，仅日志与诊断事件经脱敏处理。
/// 脱敏器未注入时回退 <see cref="MessageSanitizer"/> 内置词表。
/// </remarks>
/// <seealso cref="IHttpResponseInterceptor"/>
/// <seealso cref="IHttpResponseCache"/>
public class CacheResponseInterceptor(
 IHttpResponseCache cache,
 ILogger<CacheResponseInterceptor> logger,
 ISensitiveDataMasker? sensitiveDataMasker = null) : ICacheResponseInterceptor
{
    private readonly IHttpResponseCache _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    private readonly ILogger<CacheResponseInterceptor> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly ISensitiveDataMasker? _sensitiveDataMasker = sensitiveDataMasker;

    /// <summary>返回遥测输出用的脱敏缓存键。</summary>
    private string SafeKey(string key)
    => MessageSanitizer.SanitizeWith(_sensitiveDataMasker, key, 200);

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    Task IHttpResponseInterceptor.OnResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public bool TryGet<T>(string key, out T? value)
    {
        // 复用当前 Activity 引用：在同一次 TryGet 调用中 Activity.Current 不会变，
        // 一次读取即可同时用于读取 client_name 维度和写入 cache.hit tag，避免重复读取与 IsMudActivity 检查
        var currentActivity = Activity.Current;
        var isMudActivity = currentActivity != null && MudHttpActivitySource.IsMudActivity(currentActivity);

        // 从当前 Mud Activity 读取 client_name，补全 CacheCounter 的 client_name 维度
        var clientName = "(default)";
        if (isMudActivity)
        {
            if (currentActivity!.GetTagItem(MudHttpActivitySource.Tags.MudClientName) is string cn && !string.IsNullOrEmpty(cn))
                clientName = cn;
        }

        if (_cache.TryGet(key, out value))
        {
            MudHttpClientLog.CacheHit(_logger, SafeKey(key));
            // M1-#6：cache_key 含完整 URL/参数（高基数），不得作为指标 tag（会打爆时序后端）；
            // 高基数信息保留在下方 Activity 事件中；经白名单过滤
            MudHttpMeter.CacheCounter.Add(1, MudHttpMeter.FilterTags(
            new KeyValuePair<string, object?>[] { new("client_name", clientName), new("outcome", "hit") }));

            // 将缓存命中写入当前 Activity tag（仅 Mud Activity，避免污染外部 Activity）
            if (isMudActivity)
                currentActivity!.SetTag(MudHttpActivitySource.Tags.MudCacheHit, true);

            // G28/G29：门控前移 + 惰性工厂 + 遥测键脱敏
            if (MudHttpActivitySource.EventsEnabled)
            {
                MudHttpActivitySource.AddActivityEvent(
                MudHttpDiagnosticNames.CacheHit,
                () => new CacheDiagnosticPayload(SafeKey(key), hit: true),
                MudHttpDiagnosticNames.CacheHit,
                () => new[]
                {
 new KeyValuePair<string, object?>("cache_key", SafeKey(key)),
 new KeyValuePair<string, object?>("hit", true),
                });
            }
            return true;
        }

        value = default;
        // 经指标 tag 白名单过滤
        MudHttpMeter.CacheCounter.Add(1, MudHttpMeter.FilterTags(
        new KeyValuePair<string, object?>[] { new("client_name", clientName), new("outcome", "miss") }));

        // 将缓存未命中写入当前 Activity tag（仅 Mud Activity，避免污染外部 Activity）
        if (isMudActivity)
            currentActivity!.SetTag(MudHttpActivitySource.Tags.MudCacheHit, false);

        // G28/G29：门控前移 + 惰性工厂 + 遥测键脱敏
        if (MudHttpActivitySource.EventsEnabled)
        {
            MudHttpActivitySource.AddActivityEvent(
            MudHttpDiagnosticNames.CacheMiss,
            () => new CacheDiagnosticPayload(SafeKey(key), hit: false),
            MudHttpDiagnosticNames.CacheMiss,
            () => new[]
            {
 new KeyValuePair<string, object?>("cache_key", SafeKey(key)),
 new KeyValuePair<string, object?>("hit", false),
            });
        }
        return false;
    }

    /// <inheritdoc/>
    public void Set<T>(string key, T? value, TimeSpan absoluteExpirationRelativeToNow)
    {
        Set(key, value, absoluteExpirationRelativeToNow, useSlidingExpiration: false);
    }

    /// <inheritdoc/>
    public void Set<T>(string key, T? value, TimeSpan expirationRelativeToNow, bool useSlidingExpiration)
    {
        if (value == null)
            return;

        _cache.Set(key, value, expirationRelativeToNow, useSlidingExpiration);
        // G29：日志输出用脱敏键（缓存存储仍用原始 key）
        MudHttpClientLog.CacheSet(_logger, SafeKey(key), expirationRelativeToNow.TotalSeconds, useSlidingExpiration);
    }

    /// <inheritdoc/>
    public void Remove(string key)
    {
        _cache.Remove(key);
        // G29：日志输出用脱敏键（缓存移除仍用原始 key）
        MudHttpClientLog.CacheRemoved(_logger, SafeKey(key));
    }

    /// <inheritdoc/>
    public async Task<T?> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFunc, TimeSpan expiration, CancellationToken cancellationToken = default)
    => await GetOrFetchAsync(key, fetchFunc, expiration, useSlidingExpiration: false, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public async Task<T?> GetOrFetchAsync<T>(string key, Func<Task<T>> fetchFunc, TimeSpan expiration, bool useSlidingExpiration, CancellationToken cancellationToken = default)
    {
        return await _cache.GetOrFetchAsync<T>(key, fetchFunc, expiration, useSlidingExpiration, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task RemoveAsync(string key)
    {
        return _cache.RemoveAsync(key);
    }

    /// <inheritdoc/>
    public Task ClearAsync()
    {
        return _cache.ClearAsync();
    }
}
