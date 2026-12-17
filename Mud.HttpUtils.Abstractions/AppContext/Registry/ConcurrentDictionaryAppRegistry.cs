// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 基于并发字典的默认应用上下文注册表。
/// </summary>
/// <remarks>
/// 未注入自定义注册表时由 <see cref="DefaultAppManager{TAppContext}"/> 使用；键按序数比较，线程安全。
/// </remarks>
/// <typeparam name="TAppContext">应用上下文类型。</typeparam>
public sealed class ConcurrentDictionaryAppRegistry<TAppContext> : IAppRegistry<TAppContext>
    where TAppContext : IMudAppContext
{
    private readonly ConcurrentDictionary<string, TAppContext> _apps = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool TryGet(string appKey, out TAppContext? appContext)
        => _apps.TryGetValue(appKey, out appContext);

    /// <inheritdoc />
    public bool Add(string appKey, TAppContext appContext)
        => _apps.TryAdd(appKey, appContext);

    /// <inheritdoc />
    public bool TryUpdate(string appKey, TAppContext appContext, TAppContext comparisonValue)
        => _apps.TryUpdate(appKey, appContext, comparisonValue);

    /// <inheritdoc />
    public bool TryRemove(string appKey, out TAppContext? removed)
        => _apps.TryRemove(appKey, out removed);

    /// <inheritdoc />
    public IEnumerable<string> EnumerateKeys()
        => _apps.Keys.ToArray();   // 快照语义：枚举期间视图稳定
}
