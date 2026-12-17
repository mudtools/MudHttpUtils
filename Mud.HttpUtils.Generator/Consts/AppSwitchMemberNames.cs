// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Generator.Consts;

/// <summary>
/// 应用切换成员名的单一事实源。
/// </summary>
/// <remarks>
/// <para>
/// 登记与发射共用本表：漏登记会导致契约补全重复发射，多登记会导致占位实现缺失。
/// 范围限非 HttpClient 模式下的应用上下文成员，令牌相关成员由令牌生成器单独发射，不在本表。
/// </para>
/// </remarks>
internal static class AppSwitchMemberNames
{
    /// <summary>受信实例面：当前应用上下文属性（<c>IAppContextHolder.Current</c>）。</summary>
    public const string Current = "Current";

    /// <summary>受信实例面：无作用域切换（<c>IAppContextHolder.SwitchTo</c>）。</summary>
    public const string SwitchTo = "SwitchTo";

    /// <summary>
    /// 两个重载共享的方法名：受信实例面 <c>BeginScope(IMudAppContext)</c> 与
    /// 不可信 appKey 面 <c>BeginScope(string)</c>（后者已标 <c>[Obsolete]</c>，与 <c>UseAppScope</c> 逐行等价）。
    /// </summary>
    public const string BeginScope = "BeginScope";

    /// <summary>不可信 appKey 面：无作用域切换（已标 <c>[Obsolete]</c>，见 <see cref="UseAppScope"/>）。</summary>
    public const string UseApp = "UseApp";

    /// <summary>不可信 appKey 面：作用域式切换的唯一推荐入口（<c>IAppScopeSwitcher.UseAppScope</c>）。</summary>
    public const string UseAppScope = "UseAppScope";

    /// <summary>默认应用：无作用域切换（已标 <c>[Obsolete]</c>，见 <see cref="UseDefaultAppScope"/>）。</summary>
    public const string UseDefaultApp = "UseDefaultApp";

    /// <summary>默认应用：作用域式切换的推荐入口（<c>IAppScopeSwitcher.UseDefaultAppScope</c>）。</summary>
    public const string UseDefaultAppScope = "UseDefaultAppScope";

    /// <summary>
    /// 无条件发射的成员（非 HttpClient 模式）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// Holder 面被请求执行链路依赖，作用域面是应用作用域切换契约的实现物。
    /// </para>
    /// </remarks>
    public static readonly string[] Unconditional =
    [
        Current,
        SwitchTo,
        BeginScope,
        UseAppScope,
        UseDefaultAppScope,
    ];

    /// <summary>
    /// 条件发射的成员：接口自身或基接口声明同名成员时才发射。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 无条件发射会让“接口自行声明并要求生成器实现”的合法场景落入契约补全占位，使原本可编译的代码编译失败。
    /// 门控判定见生成器上下文的声明检测逻辑。
    /// </para>
    /// </remarks>
    public static readonly string[] Conditional =
    [
        UseApp,
        UseDefaultApp,
    ];

    /// <summary>
    /// 全量清单（无条件 + 条件），顺序与 <c>RegisterInfrastructureMembers</c> 的登记顺序一致，便于人工比对。
    /// </summary>
    public static readonly string[] All =
    [
        Current,
        SwitchTo,
        BeginScope,
        UseApp,
        UseAppScope,
        UseDefaultApp,
        UseDefaultAppScope,
    ];
}
