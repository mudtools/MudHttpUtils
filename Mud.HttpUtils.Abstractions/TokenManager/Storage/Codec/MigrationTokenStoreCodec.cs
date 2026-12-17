// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;


/// <summary>
/// 兼容读取绝对毫秒戳旧格式的迁移期编解码器。
/// </summary>
/// <remarks>
/// 仅 <see cref="Decode"/> 做双读：前导数值达到阈值按绝对毫秒戳换算剩余秒，否则按相对秒直读，无法判别时委托 <see cref="ILegacyFormatProbe"/>，仍失败则返回 null。写入与 <see cref="DefaultTokenStoreCodec"/> 一致。
/// </remarks>
public sealed class MigrationTokenStoreCodec : ITokenStoreCodec
{
    /// <summary>
    /// 旧绝对毫秒戳的判别阈值默认值：大于等于该值判为旧格式，否则判为相对秒。
    /// </summary>
    public const long DefaultLegacyAbsoluteMillisecondsThreshold = 100_000_000_000L;

    /// <summary>共享默认实例（无状态、线程安全；内建判别 + 默认阈值）。</summary>
    public static MigrationTokenStoreCodec Instance { get; } = new();

    private readonly ITokenStoreCodec _newFormatCodec;
    private readonly long _threshold;
    private readonly ILegacyFormatProbe? _legacyProbe;
    private readonly Func<DateTimeOffset>? _utcNowProvider;

    /// <summary>
    /// 创建迁移期双读编解码器。
    /// </summary>
    /// <param name="legacyAbsoluteMillisecondsThreshold">
    /// 旧格式判别阈值；为 <c>null</c> 时取 <see cref="DefaultLegacyAbsoluteMillisecondsThreshold"/>（10^10）。
    /// </param>
    /// <param name="legacyProbe">旧格式探针钩子；为 <c>null</c> 时不启用钩子兜底。</param>
    /// <param name="newFormatCodec">
    /// 新格式编解码器（<see cref="Encode"/> 全权委托、<see cref="Decode"/> 直读分支复用）；
    /// 为 <c>null</c> 时取 <see cref="DefaultTokenStoreCodec.Instance"/>。
    /// </param>
    /// <param name="utcNowProvider">
    /// UTC 时钟注入（旧格式投影 <c>expiresAtMs - now</c> 用）；为 <c>null</c> 时取
    /// <see cref="DateTimeOffset.UtcNow"/>。测试 / 确定性解码场景可注入固定时钟。
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">阈值为非正数。</exception>
    public MigrationTokenStoreCodec(
        long? legacyAbsoluteMillisecondsThreshold = null,
        ILegacyFormatProbe? legacyProbe = null,
        ITokenStoreCodec? newFormatCodec = null,
        Func<DateTimeOffset>? utcNowProvider = null)
    {
        if (legacyAbsoluteMillisecondsThreshold.HasValue && legacyAbsoluteMillisecondsThreshold.Value <= 0)
            throw new ArgumentOutOfRangeException(nameof(legacyAbsoluteMillisecondsThreshold));

        _threshold = legacyAbsoluteMillisecondsThreshold ?? DefaultLegacyAbsoluteMillisecondsThreshold;
        _legacyProbe = legacyProbe;
        _newFormatCodec = newFormatCodec ?? DefaultTokenStoreCodec.Instance;
        _utcNowProvider = utcNowProvider;
    }

    /// <inheritdoc />
    /// <remarks>与 <see cref="DefaultTokenStoreCodec"/> 逐字节一致（单写相对秒）。</remarks>
    public string? Encode(string? token, long expiresInSeconds)
    {
        return _newFormatCodec.Encode(token, expiresInSeconds);
    }

    /// <inheritdoc />
    /// <remarks>
    /// 双读判别规则见类型 remarks；非法格式返回 <c>null</c>（miss，不抛异常）。
    /// v2 信封前缀形态不参与旧格式量级判别（自描述值不可能来自「旧绝对毫秒戳」旧形态），
    /// 直接由新格式 codec 解析，杜绝量级启发式误伤。
    /// </remarks>
    public (string? Token, long ExpiresInSeconds)? Decode(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded))
            return null;

        if (VersionedTokenStoreCodec.IsVersionedEnvelope(encoded))
            return _newFormatCodec.Decode(encoded);

        var decoded = _newFormatCodec.Decode(encoded);
        if (decoded.HasValue)
        {
            var (token, value) = decoded.Value;
            if (value >= _threshold)
            {
                // 旧绝对毫秒戳：按 expiresAtMs - now 投影剩余秒（floor 取整，过期旧值投影为负）。
                var nowMs = (_utcNowProvider?.Invoke() ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();
                var diff = value - nowMs;
                var remaining = diff / 1000;
                if (diff % 1000 != 0 && diff < 0)
                    remaining--;   // C# 整除向零取整，负余数需再退一步才是 floor
                return (token, remaining);
            }

            // 相对秒直读（含 0 / 负数 = 无 TTL 信息的既有语义）。
            return (token, value);
        }

        // 内建判别失败 → 钩子兜底；无钩子或钩子也失败 → miss。
        if (_legacyProbe != null && _legacyProbe.TryDecodeLegacy(encoded, out var probeToken, out var probeSeconds))
            return (probeToken, probeSeconds);

        return null;
    }
}
