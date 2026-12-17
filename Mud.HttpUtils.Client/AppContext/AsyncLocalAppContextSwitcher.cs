// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;


/// <inheritdoc/>
/// <remarks>
/// 以 <see cref="AsyncLocal{T}"/> 持有不可变作用域栈，<see cref="Current"/> 沿链回退到最近的未释放节点；
/// 释放只标记自身节点、不写入值，故乱序释放与跨执行上下文释放都回到正确祖先，不污染无关异步流。
/// </remarks>
public class AsyncLocalAppContextSwitcher : IAppContextHolder
{
    /// <summary>作用域栈节点（不可变链；<see cref="Disposed"/> 是唯一的可变位）。</summary>
    private sealed class ScopeNode(IMudAppContext context, ScopeNode? parent)
    {
        public IMudAppContext Context { get; } = context;

        public ScopeNode? Parent { get; } = parent;

        /// <summary>是否已释放。由创建它的作用域写入，读取端沿链跳过。</summary>
        public bool Disposed;
    }

    private readonly AsyncLocal<ScopeNode?> _stack = new();

    /// <inheritdoc/>
    /// <remarks>
    /// 沿链返回最近的未释放节点；<c>init</c> 整体替换栈顶（等价于从根开始），
    /// 与 <see cref="SwitchTo"/> 的无作用域切换语义一致。
    /// </remarks>
    public IMudAppContext? Current
    {
        get
        {
            var node = _stack.Value;
            while (node is not null && node.Disposed)
                node = node.Parent;

            return node?.Context;
        }
        init => _stack.Value = value is null ? null : new ScopeNode(value, null);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 无作用域切换：栈顶被替换为孤立节点，已建立的 <see cref="BeginScope"/> 作用域释放时不会把值写回；
    /// 需要自动归还时改用 <c>UseAppScope</c>。
    /// </remarks>
    public void SwitchTo(IMudAppContext? context)
        => _stack.Value = context is null ? null : new ScopeNode(context, null);

    /// <inheritdoc/>
    public IDisposable BeginScope(IMudAppContext context)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        var node = new ScopeNode(context, _stack.Value);
        _stack.Value = node;

        return new AppContextScope(node);
    }

    /// <summary>作用域句柄：释放时只把自己的节点置为已释放（幂等）。</summary>
    private sealed class AppContextScope(ScopeNode node) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            // 仅标记本节点：不读取、也不写入任何 Current。
            // ⇒ 乱序释放时外层节点仍能沿链回到正确祖先；跨 EC 释放也不会污染他人上下文。
            node.Disposed = true;
        }
    }
}
