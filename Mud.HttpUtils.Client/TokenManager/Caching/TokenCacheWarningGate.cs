// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System;
using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// 令牌明文缓存告警的容器级去重闸门。
/// </summary>
/// <remarks>
/// 每个容器一个单例，按管理器类型只告警一次，随容器生命周期消亡；因此多个容器各自都会告警，
/// 不存在进程级静态去重时"后续容器漏报"的问题。类型内无可变静态字段。
/// </remarks>
internal sealed class TokenCacheWarningGate
{
    private readonly ConcurrentDictionary<Type, byte> _emitted = new();

    /// <summary>尝试标记某管理器类型已告警：首次返回 <c>true</c>，重复返回 <c>false</c>。</summary>
    /// <param name="managerType">管理器类型。</param>
    public bool TryMark(Type managerType) => _emitted.TryAdd(managerType, 0);
}