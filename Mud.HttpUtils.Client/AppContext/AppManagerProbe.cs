// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 统一判定应用管理器的可用性。
/// </summary>
/// <remarks>
/// 启动校验与健康检查共用本判定：默认键非空时按声明与已物化项认同，否则只认已物化应用（fail-closed）。
/// 懒加载项须同时设为默认应用才计为可用；无副作用且线程安全。
/// </remarks>
internal static class AppManagerProbe
{
    /// <summary>
    /// 判断管理器是否存在至少一个"可用"应用。
    /// </summary>
    /// <param name="manager">应用管理器；为 <c>null</c> 时返回 <c>false</c>。</param>
    /// <returns>默认键可解析（含懒加载声明）或有任一已物化应用时返回 <c>true</c>。</returns>
    internal static bool HasAnyUsableApp(IAppManager<IMudAppContext>? manager)
    {
        if (manager is null)
            return false;

        var defaultKey = manager.DefaultAppKey;
        if (!string.IsNullOrEmpty(defaultKey))
        {
            // HasApp 认"物化 ∪ 声明"，且不触发物化 —— 正是启动期/健康检查需要的无副作用判定。
            return manager.HasApp(defaultKey!);
        }

        // 无默认键：只认已物化项（GetAllApps 不物化，与 Lazy 文档语义一致）。
        return manager.GetAllApps().Any();
    }
}
