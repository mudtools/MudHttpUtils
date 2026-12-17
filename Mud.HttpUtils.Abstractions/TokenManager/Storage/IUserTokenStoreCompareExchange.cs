// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 为用户维度令牌存储提供可选的原生 CAS 能力。
/// </summary>
/// <remarks>
/// 与 <see cref="ITokenStoreCompareExchange"/> 语义一致，仅多一层用户维度。匹配相等才写入或删除，返回 false 表示键不存在或不匹配且未做写入；原子性由实现保证，退化实现应文档化。
/// </remarks>
public interface IUserTokenStoreCompareExchange
{
    /// <summary>用户维度访问令牌 CAS：比对旧访问令牌相等才写入/删除。</summary>
    /// <param name="userId">用户唯一标识符。</param>
    /// <param name="tokenType">令牌类型标识。</param>
    /// <param name="expectedToken">期望的旧令牌值（不得为空）。</param>
    /// <param name="newToken">新令牌值；null/空 = compare-and-delete。</param>
    /// <param name="expiresInSeconds">新令牌有效秒数（&gt; 0 时生效；≤ 0 = 不设 TTL，宁缺勿滥）；compare-and-delete 时忽略。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>匹配且写入/删除成功返回 <c>true</c>；键不存在或不匹配返回 <c>false</c>。</returns>
    Task<bool> CompareExchangeAccessTokenAsync(string userId, string tokenType, string expectedToken, string? newToken, long expiresInSeconds = 0, CancellationToken cancellationToken = default);

    /// <summary>用户维度刷新令牌 CAS：比对旧刷新令牌相等才写入/删除（用户令牌轮换主场景）。</summary>
    /// <param name="userId">用户唯一标识符。</param>
    /// <param name="tokenType">令牌类型标识。</param>
    /// <param name="expectedToken">期望的旧刷新令牌值（不得为空）。</param>
    /// <param name="newToken">新刷新令牌值；null/空 = compare-and-delete。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>匹配且写入/删除成功返回 <c>true</c>；键不存在或不匹配返回 <c>false</c>。</returns>
    Task<bool> CompareExchangeRefreshTokenAsync(string userId, string tokenType, string expectedToken, string? newToken, CancellationToken cancellationToken = default);
}
