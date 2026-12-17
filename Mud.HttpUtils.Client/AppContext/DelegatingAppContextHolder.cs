// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Mud.HttpUtils;

/// <summary>
/// 将 <see cref="IAppContextHolder"/> 调用转发给最后注册的实现。
/// </summary>
/// <remarks>
/// 目标在首次访问时解析并缓存，须为单例；无其它实现时回退为 <see cref="AsyncLocalAppContextSwitcher"/>。
/// 解析时排除自身以避免递归，<c>init</c> 不支持转发并抛 <see cref="NotSupportedException"/>。
/// </remarks>
internal sealed class DelegatingAppContextHolder : IAppContextHolder
{
    private readonly IServiceProvider _serviceProvider;
    private readonly object _gate = new();
    private IAppContextHolder? _target;

    /// <summary>
    /// 初始化委托式持有器。
    /// </summary>
    /// <param name="serviceProvider">用于惰性解析容器内其它 <see cref="IAppContextHolder"/> 实现的服务提供程序。</param>
    /// <exception cref="ArgumentNullException"><paramref name="serviceProvider"/> 为 null。</exception>
    public DelegatingAppContextHolder(IServiceProvider serviceProvider)
    => _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    /// <summary>转发目标（首次访问时解析并缓存；无其它实现时回退为内部 AsyncLocal 持有器）。</summary>
    private IAppContextHolder Target
    {
        get
        {
            var target = _target;
            if (target is not null)
                return target;

            lock (_gate)
            {
                _target ??= _serviceProvider.GetServices<IAppContextHolder>()
                .LastOrDefault(holder => !ReferenceEquals(holder, this))
                ?? new AsyncLocalAppContextSwitcher();
                return _target;
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>get 转发到目标；<c>init</c> 显式不支持（见类型备注）。</remarks>
    public IMudAppContext? Current
    {
        get => Target.Current;
        init => throw new NotSupportedException(
        "委托式 IAppContextHolder 不支持 init 写入（无法转发给目标实例）。运行时切换请使用 SwitchTo / BeginScope，或生成代码的 UseAppScope。");
    }

    /// <inheritdoc />
    public void SwitchTo(IMudAppContext? context) => Target.SwitchTo(context);

    /// <inheritdoc />
    public IDisposable BeginScope(IMudAppContext context)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        return Target.BeginScope(context);
    }
}
