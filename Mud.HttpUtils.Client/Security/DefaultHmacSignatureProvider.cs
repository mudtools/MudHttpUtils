// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Globalization;
using System.Security.Cryptography;

namespace Mud.HttpUtils;

/// <summary>
/// 提供 HMAC-SHA256 请求签名生成与验证。
/// </summary>
/// <remarks>
/// 签名串为「方法、路径、字典序查询串、Base64 请求体」按换行拼接，启用 <see cref="RequireAntiReplay"/> 时首两行为时间戳与随机数。
/// 验证使用常量时间比较；nonce 去重与时间窗校验由服务端负责，本类不保存状态。
/// 实例无状态、线程安全。
/// </remarks>
/// <example>
/// <code>
/// var provider = new DefaultHmacSignatureProvider();
/// var signature = await provider.GenerateSignatureAsync(request, secretKey);
/// var isValid = await provider.VerifySignatureAsync(request, signature, secretKey);
/// </code>
/// </example>
public class DefaultHmacSignatureProvider : IHmacSignatureProvider
{
    /// <summary>防重放时间戳头名。</summary>
    internal const string TimestampHeaderName = "X-Timestamp";

    /// <summary>防重放随机数头名。</summary>
    internal const string NonceHeaderName = "X-Nonce";

    /// <summary>
    /// 初始化签名提供者，默认关闭防重放签名。
    /// </summary>
    public DefaultHmacSignatureProvider()
    : this(requireAntiReplay: false)
    {
    }

    /// <summary>
    /// 初始化签名提供者，并指定是否启用防重放签名。
    /// </summary>
    /// <param name="requireAntiReplay">
    /// <c>true</c> 时把 <c>X-Timestamp</c>（Unix 秒）与 <c>X-Nonce</c>（8 字节随机十六进制）
    /// 置于签名串首两行并写入请求头；<c>false</c>（默认）时签名确定。
    /// </param>
    /// <remarks>
    /// 开启后同一请求重复生成会得到不同签名，服务端须实现 nonce 去重与时间窗校验。
    /// </remarks>
    public DefaultHmacSignatureProvider(bool requireAntiReplay)
    {
        RequireAntiReplay = requireAntiReplay;
    }

    /// <summary>
    /// 是否启用防重放签名（时间戳与随机数入签）。默认 <c>false</c>。
    /// </summary>
    public bool RequireAntiReplay { get; }

    /// <summary>
    /// 异步生成请求的 HMAC 签名。
    /// </summary>
    /// <param name="request">要签名的 HTTP 请求消息。</param>
    /// <param name="secretKey">签名密钥。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>Base64 编码的 HMAC-SHA256 签名。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> 为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="secretKey"/> 为空。</exception>
    public async Task<string> GenerateSignatureAsync(
    HttpRequestMessage request,
    string secretKey,
    CancellationToken cancellationToken = default)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(secretKey))
            throw new ArgumentException("密钥不能为空", nameof(secretKey));

        var signatureString = await BuildSignatureStringAsync(request, cancellationToken).ConfigureAwait(false);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        var signatureBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(signatureString));

        return Convert.ToBase64String(signatureBytes);
    }

    /// <summary>
    /// 异步验证请求签名的有效性。
    /// </summary>
    /// <param name="request">要验证的 HTTP 请求消息。</param>
    /// <param name="signature">待验证的 Base64 签名。</param>
    /// <param name="secretKey">签名密钥。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>签名有效返回 true。</returns>
    /// <remarks>
    /// 常量时间比较，避免按匹配程度泄露时序信息；非法 Base64 返回 false 而不抛异常。
    /// </remarks>
    public async Task<bool> VerifySignatureAsync(
    HttpRequestMessage request,
    string signature,
    string secretKey,
    CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(signature))
            return false;

        var expectedSignature = await GenerateSignatureAsync(request, secretKey, cancellationToken).ConfigureAwait(false);

        byte[] signatureBytes;
        byte[] expectedBytes;

        try
        {
            signatureBytes = Convert.FromBase64String(signature);
            expectedBytes = Convert.FromBase64String(expectedSignature);
        }
        catch (FormatException)
        {
            return false;
        }

        // 常量时间比较的唯一实现位于 SecurityHelper（与本类共用）
        return SecurityHelper.FixedTimeEquals(signatureBytes, expectedBytes);
    }

    /// <summary>
    /// 构建用于 HMAC 计算的签名字符串。
    /// </summary>
    /// <param name="request">HTTP 请求消息。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>各字段以换行分隔的签名字符串。</returns>
    private async Task<string> BuildSignatureStringAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();

        // 防重放要素固定置于签名串首两行（服务端重建签名串时按同一顺序解析）。
        if (RequireAntiReplay)
        {
            sb.Append(TimestampHeaderName);
            sb.Append(": ");
            sb.Append(GetOrAddHeaderValue(request, TimestampHeaderName, CreateTimestamp));
            sb.Append('\n');
            sb.Append(NonceHeaderName);
            sb.Append(": ");
            sb.Append(GetOrAddHeaderValue(request, NonceHeaderName, CreateNonce));
            sb.Append('\n');
        }

        sb.Append(request.Method.Method.ToUpperInvariant());
        sb.Append('\n');

        // 相对 URI 上取 AbsolutePath/Query 会抛异常，故手动拆分路径与查询串（服务端重建须同口径）。
        var uri = request.RequestUri;
        string path;
        string query;
        if (uri is null)
        {
            path = "/";
            query = string.Empty;
        }
        else if (uri.IsAbsoluteUri)
        {
            path = uri.AbsolutePath;
            query = uri.Query;
        }
        else
        {
            var raw = uri.ToString();
            var queryIndex = raw.IndexOf('?');
            // netstandard2.0 不支持 range/index 运算符（CS0518）。
            // 使用 Substring 替代，零 polyfill 依赖，行为等价。
            path = queryIndex >= 0 ? raw.Substring(0, queryIndex) : raw;
            query = queryIndex >= 0 ? raw.Substring(queryIndex) : string.Empty;
        }

        sb.Append(path);
        sb.Append('\n');

        if (query is { Length: > 1 })
        {
            var queryString = query.StartsWith("?") ? query.Substring(1) : query;
            var sortedParams = queryString
            .Split('&')
            .Where(p => !string.IsNullOrEmpty(p))
            .OrderBy(p => p, StringComparer.Ordinal);
            sb.Append(string.Join("&", sortedParams));
        }
        sb.Append('\n');

        if (request.Content != null)
        {
            var contentBytes = await request.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (contentBytes.Length > 0)
            {
                sb.Append(Convert.ToBase64String(contentBytes));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 读取请求上已有的防重放头值；缺失时按 <paramref name="factory"/> 生成并写回请求头。
    /// </summary>
    /// <remarks>
    /// 复用已有值是验证路径成立的前提：<see cref="VerifySignatureAsync"/> 在同一请求对象上复算签名，
    /// 服务端则读取入站请求已携带的头值。若每次都生成新值，签名将永远无法自校验通过。
    /// </remarks>
    private static string GetOrAddHeaderValue(HttpRequestMessage request, string headerName, Func<string> factory)
    {
        if (request.Headers.TryGetValues(headerName, out var values))
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrEmpty(value))
                    return value;
            }
        }

        var created = factory();
        request.Headers.Remove(headerName);
        request.Headers.Add(headerName, created);
        return created;
    }

    /// <summary>当前 Unix 时间戳（秒，InvariantCulture，跨区域一致）。</summary>
    private static string CreateTimestamp()
    => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>8 字节加密安全随机数的十六进制小写表示（16 个字符）。</summary>
    private static string CreateNonce()
    {
        var bytes = new byte[8];
#if NET6_0_OR_GREATER
        RandomNumberGenerator.Fill(bytes);
#else
// netstandard2.0 / net6 以下：无静态 Fill，改用实例 API。
 using (var rng = RandomNumberGenerator.Create())
 {
 rng.GetBytes(bytes);
 }
#endif

        var chars = new char[bytes.Length * 2];
        const string hex = "0123456789abcdef";
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[i * 2] = hex[bytes[i] >> 4];
            chars[i * 2 + 1] = hex[bytes[i] & 0x0F];
        }

        return new string(chars);
    }
}
