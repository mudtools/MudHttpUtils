// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 应用上下文切换器契约，提供上下文持有与令牌获取。
/// </summary>
/// <remarks>
/// 运行时实现需要 <see cref="IAppManager{TAppContext}"/> 与 <see cref="ITokenProvider"/>，通常由源码生成器生成。
/// 按 appKey 切换请使用 <see cref="IAppScopeSwitcher"/>：守卫相同，且释放作用域时自动归还上下文。
/// 仅 TokenManager 模式可完整实现本接口；默认模式下继承本接口将由契约补全报 HTTPCLIENT024。
/// </remarks>
public interface IAppContextSwitcher : IAppContextHolder
{
    /// <summary>
    /// 获取当前应用的访问令牌。
    /// </summary>
    /// <returns>令牌任务。</returns>
    /// <remarks>已标记过时，请改用 <see cref="ITokenProvider"/> 获取令牌；仅在 TokenManager 模式下可用。</remarks>
    [Obsolete("BC-28：已弃用（3.x 保留告警，计划 4.0 移除）。请改用 ITokenProvider.GetTokenAsync(...) 直接获取令牌：IAppContextSwitcher.GetTokenAsync 仅转发当前应用的令牌提供器，且仅在 TokenManager 模式下可用。")]
    Task<string> GetTokenAsync();
}
