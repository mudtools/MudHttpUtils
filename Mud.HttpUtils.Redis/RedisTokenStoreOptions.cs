// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Redis;

/// <summary>
/// 官方分布式令牌存储（<see cref="RedisTokenStore"/>）的配置。
/// </summary>
/// <remarks>
/// 键布局由 <see cref="RedisTokenStoreKeyBuilder"/> 定义；<see cref="AppKey"/> 为空时落到共享命名空间段。
/// </remarks>
public sealed class RedisTokenStoreOptions
{
    /// <summary>配置节名（宿主 JSON 绑定用）。</summary>
    public const string SectionName = "MudHttpRedisTokenStore";

    /// <summary>
    /// <see cref="AppKey"/> 为空时的占位段（共享命名空间，单应用场景）。
    /// 告警：真实应用的 appKey 不应取值 <c>"shared"</c>，否则与共享命名空间碰撞。
    /// </summary>
    public const string SharedAppKeySegment = "shared";

    /// <summary>
    /// 键前缀，默认 <c>mud:httputils</c>。
    /// </summary>
    public string KeyPrefix { get; set; } = "mud:httputils";

    /// <summary>
    /// 应用维度段（多应用隔离）。为空时取 <see cref="SharedAppKeySegment"/>。
    /// </summary>
    public string? AppKey { get; set; }

    /// <summary>
    /// 兜底 TTL：写入侧无过期信息时使用。
    /// </summary>
    /// <remarks>
    /// 为 <c>null</c> 时对应键不设 TTL（永久保留，直至被移除或覆盖）；建议生产环境显式配置。
    /// </remarks>
    public TimeSpan? DefaultTtl { get; set; }

    /// <summary>
    /// Redis 数据库编号；<c>-1</c> 表示连接默认库（<see cref="StackExchange.Redis.IDatabase"/> 的约定值）。
    /// </summary>
    public int Database { get; set; } = -1;

    /// <summary>
    /// 写入侧是否启用版本化信封。默认 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// 启用后写入带 v2 前缀与显式过期态的信封；须先升级全部读取实例再开启，
    /// 并同时置 <see cref="AcknowledgeVersionedEnvelopeReadersUpgraded"/>，否则构造存储时抛异常。
    /// </remarks>
    public bool UseVersionedEnvelope { get; set; }

    /// <summary>
    /// 确认全部读取实例已升级到可解码版本化信封的版本。
    /// </summary>
    /// <remarks>
    /// 启用 <see cref="UseVersionedEnvelope"/> 而本项为 <c>false</c> 时，注册与构造均抛
    /// <see cref="System.InvalidOperationException"/>，防止写入方先升级造成旧读取实例持续 miss。
    /// </remarks>
    public bool AcknowledgeVersionedEnvelopeReadersUpgraded { get; set; }
}
