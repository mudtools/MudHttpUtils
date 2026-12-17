// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷与责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 配置可观测数据的全局开关与指标维度白名单。
/// </summary>
/// <remarks>
/// 采集入口为静态方法，故以静态属性提供模块级配置；修改后立即对后续请求生效，测试翻转开关后应在 finally 中恢复默认值。
/// </remarks>
public static class MudHttpObservabilityOptions
{
    /// <summary>
    /// 设置是否对 Span tag、日志与诊断事件中的 URL 脱敏，默认开启。
    /// </summary>
    /// <remarks>
    /// 关闭后保留完整 URL，仅供已自行治理日志下游的排障场景；不影响 URL 安全校验。异常对象中的请求 URI 同样受本开关约束。
    /// </remarks>
    public static bool RedactUrlInTelemetry { get; set; } = true;

    /// <summary>
    /// 设置成功请求的 Span tag 是否记录完整 URL，默认只记录 scheme、host 与 path。
    /// </summary>
    /// <remarks>
    /// 开启后仍受 <see cref="RedactUrlInTelemetry"/> 约束；错误路径不受本开关影响。
    /// </remarks>
    public static bool RecordFullUrlOnSuccess { get; set; } = false;

    /// <summary>
    /// 设置指标标签白名单，写入点按此过滤，用于约束标签基数。
    /// </summary>
    /// <remarks>
    /// 只能收缩默认集合，无法新增内建维度之外的键；设为空集将丢弃全部维度，指标随之失去聚合能力。
    /// </remarks>
    public static IReadOnlyCollection<string> MetricTagAllowlist { get; set; } =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "client_name",
            "method",
            "host",
            "outcome",
            "status_code",
            "policy_key",
            "token_manager_key",
            "retry_count",
        };

    /// <summary>
    /// 设置是否发出诊断事件，默认开启。
    /// </summary>
    /// <remarks>
    /// 关闭后不构造 DiagnosticSource 事件与 Activity Event 的标签数组；不影响 Span 生命周期、状态标签与指标。
    /// </remarks>
    public static bool EmitDiagnosticEvents { get; set; } = true;
}
