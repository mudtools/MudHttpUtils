using Microsoft.Extensions.Logging;

namespace Mud.HttpUtils;

/// <summary>接收外部加密提供器的增强客户端实现。</summary>
/// <remarks>
/// 未注入 <see cref="IEncryptionProvider"/> 时，调用加密或解密方法抛 <see cref="InvalidOperationException"/>。
/// </remarks>
/// <seealso cref="EnhancedHttpClient"/>
/// <seealso cref="IEncryptionProvider"/>
internal sealed class DirectEnhancedHttpClient : EnhancedHttpClient
{
    private readonly IEncryptionProvider? _encryptionProvider;

    /// <summary>创建直接增强客户端实例。</summary>
    /// <param name="httpClient">HTTP 客户端实例。</param>
    /// <param name="options">配置选项，可选。</param>
    /// <param name="encryptionProvider">加密提供器，可选。</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> 为 null。</exception>
    public DirectEnhancedHttpClient(
    HttpClient httpClient,
    EnhancedHttpClientOptions? options = null,
    IEncryptionProvider? encryptionProvider = null)
    : base(httpClient, options)
    {
        _encryptionProvider = encryptionProvider;
    }

    /// <inheritdoc/>
    protected override IEncryptionProvider? EncryptionProvider => _encryptionProvider;
}
