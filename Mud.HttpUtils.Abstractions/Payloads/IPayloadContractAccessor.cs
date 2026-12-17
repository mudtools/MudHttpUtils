// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;

namespace Mud.HttpUtils.Payloads;

/// <summary>
/// 载荷字段映射的类型擦除视图。
/// </summary>
/// <remarks>
/// 供注册表按 <see cref="PayloadType"/> 分派并以单例持有多个不同载荷类型的映射表。
/// 泛型上下文无法访问类型参数的静态成员，故经本接口暴露；消费方应在具体类型上访问静态映射，不要用反射取静态成员。
/// </remarks>
public interface IPayloadContractAccessor
{
    /// <summary>目标载荷类型，用于类型一致性校验。</summary>
    Type PayloadType { get; }

    /// <inheritdoc cref="IPayloadFieldMap{T}.ContractId"/>
    string ContractId { get; }

    /// <inheritdoc cref="IPayloadFieldMap{T}.ScopeFallback"/>
    string? ScopeFallback { get; }

    /// <inheritdoc cref="IPayloadFieldMap{T}.Elements"/>
    IReadOnlyList<string> Elements { get; }

    /// <inheritdoc cref="IPayloadFieldMap{T}.ResolveScope(PayloadNode)"/>
    PayloadNode? ResolveScope(PayloadNode root);

    /// <summary>创建空载荷实例。</summary>
    /// <returns>新建的目标实例。</returns>
    object CreateInstance();

    /// <summary>绑定并返回同一实例（便于链式调用）。</summary>
    /// <param name="root">报文根节点。</param>
    /// <param name="target">目标实例（须为 <see cref="PayloadType"/> 的实例）。</param>
    /// <returns><paramref name="target"/>（同一引用）。</returns>
    object Bind(PayloadNode root, object target);
}
