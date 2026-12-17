// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;


/// <summary>
/// 写入带 v2 前缀信封、可表达显式已过期态的编解码器。
/// </summary>
/// <remarks>
/// 未被任何默认路径启用。写入恒带 v2 前缀，旧读取方读到会解码失败并按 miss 处理，故须先升级全部读取方再开启写入。读取对非 v2 形态委托 <see cref="DefaultTokenStoreCodec"/>。
/// </remarks>
public sealed class VersionedTokenStoreCodec : ITokenStoreCodec
{
    /// <summary>版本前缀；旧读取方遇到该前缀会解码失败并按 miss 处理。</summary>
    public const string VersionPrefix = "v2:";

    /// <summary>显式「已过期」标记（占据相对秒段）。</summary>
    public const string ExpiredMarker = "expired";

    /// <summary>
    /// 显式已过期的存储值，写入时等同删除该键。
    /// </summary>
    public const string ExpiredValue = VersionPrefix + ExpiredMarker + "|";

    /// <summary>共享默认实例（无状态、线程安全）。</summary>
    public static VersionedTokenStoreCodec Instance { get; } = new();

    /// <summary>
    /// 存储值是否为 v2 信封形态（仅前缀识别，不校验内部结构）。
    /// </summary>
    /// <param name="encoded">存储字符串。</param>
    /// <returns>以 <see cref="VersionPrefix"/> 起始时为 true。</returns>
    public static bool IsVersionedEnvelope(string? encoded)
        => encoded != null && encoded.StartsWith(VersionPrefix, StringComparison.Ordinal);

    /// <summary>
    /// 解析 v2 信封为三态结果，可观察显式已过期态（二元组解码契约无法承载第三态）。
    /// </summary>
    /// <param name="encoded">存储字符串。</param>
    /// <param name="state">解析出的语义态；解析失败时无意义。</param>
    /// <param name="token">解析出的令牌明文；已过期态恒为 <c>null</c>，解析失败时无意义。</param>
    /// <param name="expiresInSeconds">解析出的相对剩余秒数；已过期态恒为 0，解析失败时无意义。</param>
    /// <returns>v2 形态且结构合法返回 <c>true</c>；非 v2 形态 / 结构非法（无分隔符、分隔符在首位、前导段既非数值也非
    /// <see cref="ExpiredMarker"/>）返回 <c>false</c>（miss 契约，不抛异常）。</returns>
    /// <remarks>
    /// 已过期态的尾段按占位忽略（不投影为令牌）—— 该态语义即「已过期」，不携带可消费令牌。
    /// </remarks>
    public static bool TryDecodeEnvelope(string? encoded, out TokenStoreEnvelopeState state, out string? token, out long expiresInSeconds)
    {
        state = TokenStoreEnvelopeState.NoTtlInformation;
        token = null;
        expiresInSeconds = 0;

        if (!IsVersionedEnvelope(encoded))
            return false;

        var body = encoded!.Substring(VersionPrefix.Length);
        var index = body.IndexOf(DefaultTokenStoreCodec.Separator);
        if (index <= 0)
            return false;   // 无分隔符 / 分隔符在首位 ⇒ 非法结构（不抛异常）

        var head = body.Substring(0, index);
        var tail = body.Substring(index + 1);

        if (string.Equals(head, ExpiredMarker, StringComparison.Ordinal))
        {
            state = TokenStoreEnvelopeState.Expired;
            return true;
        }

        if (!long.TryParse(head, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out expiresInSeconds))
        {
            expiresInSeconds = 0;
            return false;
        }

        token = tail.Length == 0 ? null : tail;
        state = expiresInSeconds > 0
            ? TokenStoreEnvelopeState.Active
            : TokenStoreEnvelopeState.NoTtlInformation;
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 写入恒带 v2 前缀；空令牌返回 null（等同删除）。显式过期态经 <see cref="ExpiredValue"/> 表达。
    /// </remarks>
    public string? Encode(string? token, long expiresInSeconds)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        return string.Concat(
            VersionPrefix,
            expiresInSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            DefaultTokenStoreCodec.Separator.ToString(),
            token);
    }

    /// <inheritdoc />
    /// <remarks>
    /// v2 形态经 <see cref="TryDecodeEnvelope"/> 投影，显式已过期态按 miss 处理；非 v2 形态委托 <see cref="DefaultTokenStoreCodec"/> 直读。
    /// </remarks>
    public (string? Token, long ExpiresInSeconds)? Decode(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded))
            return null;

        if (IsVersionedEnvelope(encoded))
            return DecodeEnvelopeToTuple(encoded);

        return DefaultTokenStoreCodec.Instance.Decode(encoded);
    }

    /// <summary>
    /// v2 信封 → 二元组投影（显式已过期态投影为 <c>(null, 0)</c>）。
    /// 供 <see cref="DefaultTokenStoreCodec.Decode"/> 的前缀识别分支复用，避免双份解析逻辑漂移。
    /// </summary>
    /// <param name="encoded">存储字符串（<c>null</c>/非 v2 形态/结构非法均为 <c>null</c>）。</param>
    /// <returns>解析成功为（令牌, 剩余秒）；结构非法为 <c>null</c>。</returns>
    internal static (string? Token, long ExpiresInSeconds)? DecodeEnvelopeToTuple(string? encoded)
    {
        if (!TryDecodeEnvelope(encoded, out _, out var token, out var expiresInSeconds))
            return null;

        return (token, expiresInSeconds);
    }
}
