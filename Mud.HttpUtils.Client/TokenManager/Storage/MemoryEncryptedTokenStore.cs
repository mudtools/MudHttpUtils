namespace Mud.HttpUtils;

/// <summary>
/// 以密文存放令牌的内存存储。
/// </summary>
/// <remarks>
/// 写入前加密、读取后解密，对调用方完全透明，并保留 <see cref="MemoryTokenStore"/> 的线程安全与过期检查。
/// 同一读写链路只允许一层加密：使用本类时缓存层不得再叠加 <see cref="EncryptedTokenCache{T}"/>，反之亦然。
/// </remarks>
/// <example>
/// <code>
/// services.AddSingleton&lt;IEncryptionProvider, AesEncryptionProvider&gt;();
/// services.AddSingleton&lt;IEncryptedTokenStore, MemoryEncryptedTokenStore&gt;();
/// var store = serviceProvider.GetRequiredService&lt;IEncryptedTokenStore&gt;();
/// await store.SetAccessTokenAsync("TenantAccessToken", "sensitive_token", 3600);
/// var token = await store.GetAccessTokenAsync("TenantAccessToken"); // 自动解密返回
/// </code>
/// </example>
public class MemoryEncryptedTokenStore : MemoryTokenStore, IEncryptedTokenStore
{
    private readonly IEncryptionProvider _encryptionProvider;

    /// <summary>
    /// 初始化 <see cref="MemoryEncryptedTokenStore"/> 实例。
    /// </summary>
    /// <param name="encryptionProvider">加密提供程序，用于令牌的加密和解密。</param>
    /// <exception cref="ArgumentNullException"><paramref name="encryptionProvider"/> 为 null。</exception>
    public MemoryEncryptedTokenStore(IEncryptionProvider encryptionProvider)
    {
        _encryptionProvider = encryptionProvider ?? throw new ArgumentNullException(nameof(encryptionProvider));
    }

    /// <summary>
    /// 获取一个值，指示此存储实例是否已启用加密。
    /// </summary>
    /// <value>始终返回 <c>true</c>。</value>
    public bool IsEncryptionEnabled => true;

    /// <summary>
    /// 异步获取指定令牌类型的访问令牌（自动解密）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>解密后的访问令牌字符串，如果不存在或已过期则返回 null。</returns>
    /// <remarks>
    /// 此方法先从基类获取加密后的令牌，然后使用 <see cref="IEncryptionProvider"/> 进行解密。
    /// 如果存储中不存在该令牌，则直接返回 null 而不进行解密操作。
    /// </remarks>
    public override async Task<string?> GetAccessTokenAsync(string tokenType, CancellationToken cancellationToken = default)
    {
        var encrypted = await base.GetAccessTokenAsync(tokenType, cancellationToken).ConfigureAwait(false);
        if (encrypted == null)
            return null;

        // NEW-修复：包装解密异常，使调用方可区分"令牌不存在"（返回 null）与"解密失败"（抛 InvalidOperationException）。
        // 密钥轮换、密文损坏、IV 不匹配等场景下原始 CryptographicException 直接上抛，上层难以区分故障类型。
        // 包装后触发上层走重新获取令牌路径，而非误判为系统故障。
        try
        {
            return _encryptionProvider.Decrypt(encrypted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
            $"访问令牌解密失败（tokenType: {tokenType}）。可能原因：密钥轮换、密文损坏、IV 不匹配。请触发令牌重新获取流程。", ex);
        }
    }

    /// <summary>
    /// 异步保存指定令牌类型的访问令牌（自动加密）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="accessToken">访问令牌（明文）。</param>
    /// <param name="expiresInSeconds">令牌有效时长（秒）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <remarks>
    /// 保存前会使用 <see cref="IEncryptionProvider"/> 对令牌进行加密，
    /// 然后将加密后的数据存入基类存储。
    /// </remarks>
    public override async Task SetAccessTokenAsync(string tokenType, string accessToken, long expiresInSeconds, CancellationToken cancellationToken = default)
    {
        var encrypted = _encryptionProvider.Encrypt(accessToken);
        await base.SetAccessTokenAsync(tokenType, encrypted, expiresInSeconds, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 异步获取指定令牌类型的刷新令牌（自动解密）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>解密后的刷新令牌字符串，如果不存在则返回 null。</returns>
    /// <remarks>
    /// 此方法先从基类获取加密后的刷新令牌，然后使用 <see cref="IEncryptionProvider"/> 进行解密。
    /// 刷新令牌没有过期时间检查，只要存在就会尝试解密并返回。
    /// </remarks>
    public override async Task<string?> GetRefreshTokenAsync(string tokenType, CancellationToken cancellationToken = default)
    {
        var encrypted = await base.GetRefreshTokenAsync(tokenType, cancellationToken).ConfigureAwait(false);
        if (encrypted == null)
            return null;

        // NEW-修复：与 GetAccessTokenAsync 一致，包装解密异常为 InvalidOperationException。
        try
        {
            return _encryptionProvider.Decrypt(encrypted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
            $"刷新令牌解密失败（tokenType: {tokenType}）。可能原因：密钥轮换、密文损坏、IV 不匹配。请触发令牌重新获取流程。", ex);
        }
    }

    /// <summary>
    /// 异步保存指定令牌类型的刷新令牌（自动加密）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识符。</param>
    /// <param name="refreshToken">刷新令牌（明文）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <remarks>
    /// 保存前会使用 <see cref="IEncryptionProvider"/> 对刷新令牌进行加密，
    /// 然后将加密后的数据存入基类存储。
    /// </remarks>
    public override async Task SetRefreshTokenAsync(string tokenType, string refreshToken, CancellationToken cancellationToken = default)
    {
        var encrypted = _encryptionProvider.Encrypt(refreshToken);
        await base.SetRefreshTokenAsync(tokenType, encrypted, cancellationToken).ConfigureAwait(false);
    }
}
