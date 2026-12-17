// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 以进程内字典存放令牌的存储。
/// </summary>
/// <remarks>
/// 进程内存存储，重启即丢失，适用于单实例或开发测试；令牌类型比较不区分大小写，读取时校验过期并移除过期条目。
/// 设置访问令牌会保留已有刷新令牌；实例线程安全。
/// netstandard2.0 下过期移除无按引用条件重载，可能与并发写入竞争而暂时缺失条目（不会返回错误令牌）。
/// </remarks>
/// <example>
/// <code>
/// services.AddSingleton&lt;ITokenStore, MemoryTokenStore&gt;();
/// var store = serviceProvider.GetRequiredService&lt;ITokenStore&gt;();
/// await store.SetAccessTokenAsync("TenantAccessToken", "access_token_value", 3600);
/// var token = await store.GetAccessTokenAsync("TenantAccessToken");
/// </code>
/// </example>
public class MemoryTokenStore : ITokenStore
{
    private readonly ConcurrentDictionary<string, TokenEntry> _store = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 异步获取指定令牌类型的访问令牌。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>访问令牌字符串，如果不存在或已过期则返回 null。</returns>
    /// <remarks>
    /// 过期令牌按不存在处理，读取时移除。
    /// netstandard2.0 无按引用条件移除重载，过期移除退化为按 key 移除：并发写入的新条目可能被误删，
    /// 读方看到暂时缺失而非错误令牌，由下次写入自然恢复；net5.0 及以上无此窗口。
    /// </remarks>
    public virtual Task<string?> GetAccessTokenAsync(string tokenType, CancellationToken cancellationToken = default)
    {
        if (_store.TryGetValue(tokenType, out var entry))
        {
            if (entry.ExpiresAt > DateTimeOffset.UtcNow)
            {
                return Task.FromResult<string?>(entry.AccessToken);
            }
            // 过期则移除
#if NET5_0_OR_GREATER
            // 条件移除：按引用比对，仅当条目仍是我们读到的那个实例时才移除
            _store.TryRemove(new KeyValuePair<string, TokenEntry>(tokenType, entry));
#else
// ns2.0 无 TryRemove(KeyValuePair) 重载 → 无条件移除（弱一致，见方法 remarks）
 _store.TryRemove(tokenType, out _);
#endif
        }

        return Task.FromResult<string?>(null);
    }

    /// <summary>
    /// 异步保存指定令牌类型的访问令牌。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="accessToken">访问令牌。</param>
    /// <param name="expiresInSeconds">令牌有效时长（秒）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <remarks>
    /// 保存访问令牌时会自动保留该令牌类型已有的刷新令牌（如果存在）。
    /// </remarks>
    public virtual Task SetAccessTokenAsync(string tokenType, string accessToken, long expiresInSeconds, CancellationToken cancellationToken = default)
    {
        // NEW-/ M2-#15：AddOrUpdate 原子操作 + 不可变条目 —— update 工厂返回新实例
        // （原地 mutate 在 AddOrUpdate 下不保证原子性，并发 Set/Set 交错会丢失更新）
        _store.AddOrUpdate(tokenType,
        _ => new TokenEntry(accessToken, null, DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds)),
        (_, existing) => existing.WithAccessToken(accessToken, DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds)));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 异步获取指定令牌类型的刷新令牌。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>刷新令牌字符串，如果不存在则返回 null。</returns>
    /// <remarks>
    /// 刷新令牌没有过期时间检查，只要存在就会返回。
    /// </remarks>
    public virtual Task<string?> GetRefreshTokenAsync(string tokenType, CancellationToken cancellationToken = default)
    {
        if (_store.TryGetValue(tokenType, out var entry))
        {
            return Task.FromResult(entry.RefreshToken);
        }

        return Task.FromResult<string?>(null);
    }

    /// <summary>
    /// 异步保存指定令牌类型的刷新令牌。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="refreshToken">刷新令牌。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <remarks>
    /// 如果该令牌类型已存在记录，则会更新其刷新令牌字段，保留其他字段不变。
    /// </remarks>
    public virtual Task SetRefreshTokenAsync(string tokenType, string refreshToken, CancellationToken cancellationToken = default)
    {
        // M2-#15：不可变条目 + With 派生新实例，保留 AccessToken/ExpiresAt 不变
        _store.AddOrUpdate(tokenType,
        _ => new TokenEntry(null, refreshToken, DateTimeOffset.MaxValue),
        (_, existing) => existing.WithRefreshToken(refreshToken));

        return Task.CompletedTask;
    }

    /// <summary>
    /// 异步移除指定令牌类型的所有令牌数据。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <remarks>
    /// 移除操作会删除该令牌类型的访问令牌、刷新令牌及过期时间信息。
    /// </remarks>
    public virtual Task RemoveAsync(string tokenType, CancellationToken cancellationToken = default)
    {
        _store.TryRemove(tokenType, out _);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public virtual Task<IEnumerable<string>> GetTokenTypesAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IEnumerable<string>>(_store.Keys.ToList());
    }

    /// <inheritdoc />
    public virtual Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _store.Clear();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 令牌条目内部类，用于存储单个令牌类型的完整信息。
    /// </summary>
    /// <remarks>
    /// M2-#15：不可变条目 —— 任何字段更新都经 <c>With*</c> 方法派生新实例，
    /// 由 <c>ConcurrentDictionary.AddOrUpdate</c> 原子替换，
    /// 并发 Set/Set 交错不会丢失更新，读方不会读到半更新状态。
    /// </remarks>
    internal sealed class TokenEntry
    {
        /// <summary>访问令牌。</summary>
        public string? AccessToken { get; }

        /// <summary>刷新令牌。</summary>
        public string? RefreshToken { get; }

        /// <summary>访问令牌的过期时间。</summary>
        public DateTimeOffset ExpiresAt { get; }

        public TokenEntry(string? accessToken, string? refreshToken, DateTimeOffset expiresAt)
        {
            AccessToken = accessToken;
            RefreshToken = refreshToken;
            ExpiresAt = expiresAt;
        }

        /// <summary>派生新条目：更新访问令牌与过期时间，保留刷新令牌。</summary>
        public TokenEntry WithAccessToken(string accessToken, DateTimeOffset expiresAt) =>
        new TokenEntry(accessToken, RefreshToken, expiresAt);

        /// <summary>派生新条目：更新刷新令牌，保留访问令牌与过期时间。</summary>
        public TokenEntry WithRefreshToken(string refreshToken) =>
        new TokenEntry(AccessToken, refreshToken, ExpiresAt);

        /// <summary>派生新条目：清空访问令牌（CAS 的 compare-and-delete 用），保留刷新令牌与过期时间。</summary>
        public TokenEntry WithoutAccessToken() =>
        new TokenEntry(null, RefreshToken, ExpiresAt);

        /// <summary>派生新条目：清空刷新令牌（CAS 的 compare-and-delete 用），保留访问令牌与过期时间。</summary>
        public TokenEntry WithoutRefreshToken() =>
        new TokenEntry(AccessToken, null, ExpiresAt);
    }
}
