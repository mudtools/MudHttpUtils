// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 凭证令牌类，用于存储从认证服务器获取的令牌信息。
/// </summary>
public class CredentialToken
{
    /// <summary>
    /// 获取或设置消息描述。
    /// </summary>
    public string? Msg { get; set; }

    /// <summary>
    /// 获取或设置响应状态码。
    /// </summary>
    public int Code { get; set; }

    /// <summary>
    /// 获取或设置令牌的过期时间（Unix 时间戳，毫秒）。
    /// </summary>
    public
#if NET7_0_OR_GREATER
    required
#endif
    long Expire
    { get; set; }

    /// <summary>
    /// 获取或设置访问令牌。
    /// </summary>
    public
#if NET7_0_OR_GREATER
    required
#endif
    string? AccessToken
    { get; set; }

    /// <summary>
    /// 获取或设置令牌的签发时间（Unix 时间戳，毫秒）。
    /// </summary>
    /// <remarks>
    /// 用于 TTL 感知阈值：短 TTL 令牌的有效阈值被钳位为一半 TTL，避免刚签发即被判为需刷新。
    /// </remarks>
    public long IssuedAt { get; set; }

    /// <summary>
    /// 获取或设置刷新令牌，用于获取新的访问令牌。
    /// </summary>
    public string? RefreshToken { get; set; }

    /// <summary>
    /// 获取或设置刷新令牌的过期时间（Unix 时间戳，毫秒）。
    /// </summary>
    public long RefreshTokenExpire { get; set; }

    /// <summary>
    /// 获取或设置令牌的作用域。
    /// </summary>
    public string? Scope { get; set; }

    /// <summary>
    /// 写时复制 —— 派生一个"访问令牌字段被失效"的新实例，
    /// 保留 <see cref="RefreshToken"/> / <see cref="RefreshTokenExpire"/> / <see cref="Scope"/>。
    /// </summary>
    /// <remarks>
    /// 不修改当前实例，供令牌失效路径在保持刷新令牌的前提下清空访问令牌，避免并发读到空刷新令牌。
    /// </remarks>
    /// <returns>访问令牌被清空的新实例（不修改 <c>this</c>）。</returns>
    internal CredentialToken WithAccessTokenInvalidated() => new()
    {
        Msg = Msg,
        Code = Code,
        AccessToken = null,
        Expire = 0,
        IssuedAt = 0,
        RefreshToken = RefreshToken,
        RefreshTokenExpire = RefreshTokenExpire,
        Scope = Scope,
    };

    /// <summary>
    /// 写时复制 —— 派生一个"刷新令牌字段被失效"的新实例，
    /// 保留 <see cref="AccessToken"/> / <see cref="Expire"/> / <see cref="IssuedAt"/> / <see cref="Scope"/>。
    /// </summary>
    /// <remarks>与 <see cref="WithAccessTokenInvalidated"/> 构成对称的字段级失效对，两者互不代偿。</remarks>
    /// <returns>刷新令牌被清空的新实例（不修改 <c>this</c>）。</returns>
    internal CredentialToken WithRefreshTokenInvalidated() => new()
    {
        Msg = Msg,
        Code = Code,
        AccessToken = AccessToken,
        Expire = Expire,
        IssuedAt = IssuedAt,
        RefreshToken = null,
        RefreshTokenExpire = 0,
        Scope = Scope,
    };

    /// <summary>
    /// 返回脱敏后的调试字符串，仅展示令牌前缀与长度。
    /// </summary>
    public override string ToString()
        => $"CredentialToken{{ Scope={(string.IsNullOrEmpty(Scope) ? "(null)" : Scope)}, " +
           $"AccessToken={Redact(AccessToken)}, RefreshToken={Redact(RefreshToken)}, " +
           $"Expire={Expire}, IssuedAt={IssuedAt}, RefreshTokenExpire={RefreshTokenExpire} }}";

    /// <summary>
    /// 对令牌值脱敏：保留前 6 个字符 + "…" + 长度；空值显示 "&lt;null&gt;"。
    /// </summary>
    internal static string Redact(string? value)
    {
        if (value is null || value.Length == 0)
            return "<null>";
        var prefix = value.Length > 6 ? value.Substring(0, 6) : value;
        return prefix + "***(" + value.Length + ")";
    }
}
