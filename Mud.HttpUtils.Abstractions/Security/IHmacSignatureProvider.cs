// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 定义 HTTP 请求 HMAC 签名与验签的方式。
/// </summary>
/// <remarks>
/// 用于请求防篡改与发送方身份校验。签名组成规则由实现定义，须与服务端一致；密钥须安全保管并定期轮换，验签应使用恒定时间比较。
/// </remarks>
/// <example>
/// <code>
/// var signature = await signatureProvider.GenerateSignatureAsync(request, secretKey);
/// request.Headers.Add("X-Signature", signature);
///
/// var isValid = await signatureProvider.VerifySignatureAsync(request, signature, secretKey);
/// </code>
/// </example>
/// <seealso cref="ISecretProvider"/>
/// <seealso cref="IApiKeyProvider"/>
public interface IHmacSignatureProvider
{
    /// <summary>
    /// 异步生成 HTTP 请求的 HMAC 签名。
    /// </summary>
    /// <param name="request">要签名的 HTTP 请求消息。</param>
    /// <param name="secretKey">用于生成签名的密钥。</param>
    /// <param name="cancellationToken">用于取消操作的取消令牌。</param>
    /// <returns>生成的 HMAC 签名（通常为 Base64 编码的字符串）。</returns>
    /// <exception cref="System.ArgumentNullException">当 <paramref name="request"/> 或 <paramref name="secretKey"/> 为 <c>null</c> 时抛出。</exception>
    /// <exception cref="System.InvalidOperationException">当请求格式不正确或无法生成签名时抛出。</exception>
    /// <remarks>
    /// 签名通常覆盖 HTTP 方法、请求 URI、请求体与时间戳；时间戳可用于服务端拒绝重放。算法与组成规则由实现定义。
    /// </remarks>
    /// <example>
    /// <code>
    /// var request = new HttpRequestMessage(HttpMethod.Post, "https://api.example.com/orders");
    /// request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
    /// var signature = await signatureProvider.GenerateSignatureAsync(request, secretKey);
    /// </code>
    /// </example>
    Task<string> GenerateSignatureAsync(HttpRequestMessage request, string secretKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步验证 HTTP 请求的 HMAC 签名。
    /// </summary>
    /// <param name="request">要验证的 HTTP 请求消息。</param>
    /// <param name="signature">要验证的签名值。</param>
    /// <param name="secretKey">用于验证签名的密钥。</param>
    /// <param name="cancellationToken">用于取消操作的取消令牌。</param>
    /// <returns>如果签名验证成功则为 <c>true</c>；否则为 <c>false</c>。</returns>
    /// <exception cref="System.ArgumentNullException">当 <paramref name="request"/>、<paramref name="signature"/> 或 <paramref name="secretKey"/> 为 <c>null</c> 时抛出。</exception>
    /// <remarks>
    /// 使用相同算法与密钥重算签名后比对，不匹配返回 false 而不抛异常。实现须用恒定时间比较，防止时序攻击。
    /// </remarks>
    /// <example>
    /// <code>
    /// var signature = request.Headers.GetValues("X-Signature").First();
    /// var isValid = await signatureProvider.VerifySignatureAsync(request, signature, secretKey);
    /// </code>
    /// </example>
    Task<bool> VerifySignatureAsync(HttpRequestMessage request, string signature, string secretKey, CancellationToken cancellationToken = default);
}
