// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// <see cref="TokenRecoveryOptions"/> 的纯 DTO 投影——只含可被配置绑定源生成器
/// （<c>EnableConfigurationBindingGenerator=true</c>）完整支持的成员（基元 / 字符串 / 枚举）。
/// </summary>
/// <remarks>
/// 与 <see cref="TokenRecoveryOptions"/> 的同名成员默认值一致，经 <see cref="TokenRecoveryOptionsExtensions.Apply"/> 赋值并沿用其校验。委托与判定器成员不在本类型内，属编程式注入面。
/// </remarks>
public sealed class TokenRecoveryConfiguration
{
    /// <summary>是否启用令牌恢复机制，默认 <c>true</c>。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>最大重试次数，默认 1。必须 ≥ 0。</summary>
    public int RecoveryMaxRetries { get; set; } = 1;

    /// <summary>认证方案（如 "Bearer"），默认 "Bearer"。不得为 null/空。</summary>
    public string TokenScheme { get; set; } = "Bearer";

    /// <summary>刷新超时兜底（秒），默认 30。必须 &gt; 0。</summary>
    public double RefreshTimeoutSeconds { get; set; } = 30;

    /// <summary>等待刷新的硬墙钟（秒），默认 0 = 自动（<see cref="RefreshTimeoutSeconds"/> + 5）。必须 ≥ 0。</summary>
    public double RefreshWaitHardTimeoutSeconds { get; set; }

    /// <summary>请求体缓冲上限（字节），默认 1MB。0 = 流式优先模式。必须 ≥ 0。</summary>
    public long MaxCachedRequestBodyBytes { get; set; } = 1 * 1024 * 1024;

    /// <summary>请求体缓冲策略，默认 <see cref="RequestBodyBufferingMode.Auto"/>。</summary>
    public RequestBodyBufferingMode BufferingMode { get; set; } = RequestBodyBufferingMode.Auto;

    /// <summary>是否允许对非幂等方法执行 401 重放，默认 <c>false</c>。</summary>
    public bool AllowNonIdempotentRecovery { get; set; }

    /// <summary>刷新去重窗口（秒），默认 2。必须 ≥ 0。</summary>
    public double RefreshDedupWindowSeconds { get; set; } = 2;

    /// <summary>去重表条目上限，默认 1024。必须 &gt; 0。</summary>
    public int MaxDedupEntries { get; set; } = 1024;

    /// <summary>判定器响应体捕获上限（字节），默认 4096。必须 ≥ 0。</summary>
    public int MaxCapturedResponseBodyBytes { get; set; } = 4096;
}
