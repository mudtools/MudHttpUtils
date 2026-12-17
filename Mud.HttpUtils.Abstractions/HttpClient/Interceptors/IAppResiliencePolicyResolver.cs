// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 按应用键解析弹性策略解析器的工厂。
/// </summary>
/// <remarks>
/// 用于隔离各应用的重试、超时与熔断策略；实现需线程安全，未配置专属策略的应用返回 null，此时调用方回退到全局解析器。
/// </remarks>
/// <example>
/// <code>
/// var resolver = appPolicyResolver.ResolveResolver(appKey);
/// var wrapper = resolver?.ResolvePolicyWrapper&lt;string&gt;(options, requestTemplate);
/// if (wrapper != null)
/// {
///     result = await wrapper(coreExecute, cancellationToken);
/// }
/// </code>
/// </example>
public interface IAppResiliencePolicyResolver
{
    /// <summary>
    /// 根据应用键解析对应的弹性策略解析器。
    /// </summary>
    /// <param name="appKey">应用的唯一标识符。</param>
    /// <returns>该应用专属的 <see cref="IResiliencePolicyResolver"/> 实例；如果应用未配置专属策略则返回 null。</returns>
    IResiliencePolicyResolver? ResolveResolver(string appKey);
}
