// -----------------------------------------------------------------------
// 作者：Mud Studio  版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

// 仅 net6+：被检测的能力（连接期 SSRF 校验）与检测逻辑均只存在于 net6+ 分支。
#if NET6_0_OR_GREATER

namespace Mud.HttpUtils;

/// <summary>启动期提示严格模式下的空白名单。</summary>
/// <remarks>
/// 严格模式（<see cref="MudHttpClientOptions.AllowCustomBaseUrls"/> 为 <c>false</c>，默认）下客户端在建连前 fail-closed；
/// 未登记任何白名单域名时全部请求会被拦下，本类在首个客户端创建时记录提示。
/// 按容器单例注册，每个宿主只提示一次；仅 net6+ 存在。
/// </remarks>
internal sealed class SsrfStrictModeAllowlistStartupCheck
{
    /// <summary>构造时执行组合检测（单例语义 ⇒ 每宿主一次）。</summary>
    /// <param name="serviceProvider">服务提供程序。</param>
    public SsrfStrictModeAllowlistStartupCheck(IServiceProvider serviceProvider)
    {
        HttpClientServiceCollectionExtensions.WarnIfStrictModeWithoutAllowlist(serviceProvider);
    }
}

#endif
