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
/// 构建字段映射表并提供默认实现。
/// </summary>
/// <typeparam name="T">目标载荷类型。</typeparam>
/// <remarks>
/// 链式 <see cref="Map"/> 仅在构建期使用，构建完成后实例只读，可作为静态单例被多线程共享。
/// 手写链与生成器产出的映射表在运行时同构，可按类渐进切换。
/// new 约束服务于 <see cref="IPayloadContractAccessor.CreateInstance"/>，运行期不做防御性检查。
/// </remarks>
public sealed class PayloadFieldMap<T> : IPayloadFieldMap<T>, IPayloadContractAccessor
    where T : class, new()
{
    private readonly List<KeyValuePair<string, PayloadFieldBinder<T>>> _bindings =
        new List<KeyValuePair<string, PayloadFieldBinder<T>>>();

    private string[]? _elements;

    private PayloadFieldMap(string contractId, string? scopeFallback)
    {
        ContractId = contractId;
        ScopeFallback = scopeFallback;
    }

    /// <summary>
    /// 创建一个空映射表（<c>contractId</c> 为契约标识，用于诊断与日志）。
    /// </summary>
    /// <param name="contractId">契约标识（不得为空）。</param>
    /// <param name="scopeFallback">作用域回退节点名（报文布局差异，如 <c>BatchJob</c>）；无则 <see langword="null"/>。</param>
    /// <returns>可继续链式 <see cref="Map"/> 的映射表。</returns>
    /// <exception cref="ArgumentException"><paramref name="contractId"/> 为空。</exception>
    public static PayloadFieldMap<T> Create(string contractId, string? scopeFallback = null)
    {
        if (string.IsNullOrEmpty(contractId))
            throw new ArgumentException("契约标识不得为空。", nameof(contractId));

        return new PayloadFieldMap<T>(contractId, scopeFallback);
    }

    /// <summary>
    /// 追加一条字段映射。
    /// </summary>
    /// <param name="element">源端元素名（XML 元素名 / JSON 键）。</param>
    /// <param name="binder">字段绑定委托（缺失元素时收到 <see langword="null"/>）。</param>
    /// <returns>自身，供链式调用。</returns>
    /// <exception cref="ArgumentException"><paramref name="element"/> 为空，或在同一映射表内重复。</exception>
    /// <exception cref="ArgumentNullException"><paramref name="binder"/> 为 <see langword="null"/>。</exception>
    /// <remarks>元素名的非空性与唯一性在构建期即失败，不在绑定期暴露。</remarks>
    public PayloadFieldMap<T> Map(string element, PayloadFieldBinder<T> binder)
    {
        if (string.IsNullOrEmpty(element))
            throw new ArgumentException("元素名不得为空。", nameof(element));
        if (binder == null)
            throw new ArgumentNullException(nameof(binder));

        for (var i = 0; i < _bindings.Count; i++)
        {
            if (string.Equals(_bindings[i].Key, element, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "同一映射表内的元素名必须唯一，" + element + " 已被映射。", nameof(element));
            }
        }

        _bindings.Add(new KeyValuePair<string, PayloadFieldBinder<T>>(element, binder));
        return this;
    }

    /// <inheritdoc/>
    public string ContractId { get; }

    /// <inheritdoc/>
    public string? ScopeFallback { get; }

    /// <inheritdoc/>
    /// <remarks>首次访问时构建并缓存；并发下最坏重复构建一次，属良性竞态。</remarks>
    public IReadOnlyList<string> Elements
    {
        get
        {
            var cached = _elements;
            if (cached != null)
                return cached;

            var built = new string[_bindings.Count];
            for (var i = 0; i < built.Length; i++)
                built[i] = _bindings[i].Key;

            _elements = built;
            return built;
        }
    }

    /// <inheritdoc/>
    public PayloadNode? ResolveScope(PayloadNode root)
    {
        if (root == null)
            return null;

        // ① 根节点命中任一映射元素 ⇒ 作用域为根（报文未包裹）
        for (var i = 0; i < _bindings.Count; i++)
        {
            if (root.Has(_bindings[i].Key))
                return root;
        }

        // ② 否则回退到包装容器（如 BatchJob）
        if (ScopeFallback != null)
        {
            var container = root.Child(ScopeFallback);
            if (container != null)
                return container;
        }

        // ③ 皆无 ⇒ 根：所有字段的 Child 查找均落空，得到「全空载荷」而非异常。
        //    返回非 null（而非 null）有两个作用：其一，消费方拿到的「作用域节点」仍可用于
        //    Values 全量袋等后续处理；其二，ResolveScope 对非 null 输入恒不返回 null，
        //    使调用方无需区分「作用域缺失」与「报文为空」两种情形。
        return root;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> 为 <see langword="null"/>。</exception>
    public void Bind(PayloadNode root, T target)
    {
        if (target == null)
            throw new ArgumentNullException(nameof(target));

        var scope = ResolveScope(root);
        for (var i = 0; i < _bindings.Count; i++)
        {
            _bindings[i].Value(target, scope?.Child(_bindings[i].Key));
        }
    }

    /// <inheritdoc/>
    Type IPayloadContractAccessor.PayloadType => typeof(T);

    /// <inheritdoc/>
    object IPayloadContractAccessor.CreateInstance() => new T();

    /// <inheritdoc/>
    object IPayloadContractAccessor.Bind(PayloadNode root, object target)
    {
        if (target == null)
            throw new ArgumentNullException(nameof(target));
        if (target is not T typed)
            throw new ArgumentException("目标实例类型与契约载荷类型不一致：" + typeof(T).FullName + "。", nameof(target));

        Bind(root, typed);
        return target;
    }
}
