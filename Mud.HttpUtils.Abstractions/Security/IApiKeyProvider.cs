// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 定义异步获取 API 密钥的方式。
/// </summary>
/// <remarks>
/// 实现可从配置、环境变量或密钥管理服务读取，须线程安全。密钥不得硬编码，应经 HTTPS 传输并定期轮换；缺失密钥时抛异常而非返回空值。
/// </remarks>
/// <example>
/// <code>
/// var apiKey = await apiKeyProvider.GetApiKeyAsync("PaymentService");
/// httpClient.DefaultRequestHeaders.Add("X-API-Key", apiKey);
/// </code>
/// </example>
/// <seealso cref="ISecretProvider"/>
/// <seealso cref="IHmacSignatureProvider"/>
public interface IApiKeyProvider
{
    /// <summary>
    /// 异步获取 API 密钥。
    /// </summary>
    /// <param name="keyName">可选的密钥名称，用于区分不同的 API 密钥。如果为 <c>null</c>，则返回默认密钥。</param>
    /// <param name="cancellationToken">用于取消操作的取消令牌。</param>
    /// <returns>API 密钥字符串。</returns>
    /// <exception cref="System.InvalidOperationException">当找不到指定的 API 密钥时抛出。</exception>
    /// <exception cref="System.OperationCanceledException">当操作被取消时抛出。</exception>
    /// <remarks>
    /// keyName 为 null 或空时返回默认密钥；实现可缓存密钥以减少对密钥存储的访问。密钥如何注入请求由调用方决定。
    /// </remarks>
    /// <example>
    /// <code>
    /// var defaultKey = await apiKeyProvider.GetApiKeyAsync();
    /// var paymentKey = await apiKeyProvider.GetApiKeyAsync("PaymentService");
    /// </code>
    /// </example>
    Task<string> GetApiKeyAsync(string? keyName = null, CancellationToken cancellationToken = default);
}
