// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using Mud.HttpUtils.HttpInvoke.Context;

namespace Mud.HttpUtils.HttpInvoke.Implementation;

/// <summary>
/// 契约占位实现的共用支持：诊断报告、用户手写实现的探测、unsafe 上下文判定。
/// </summary>
/// <remarks>
/// <para>
/// 占位成员在运行期调用会抛 <see cref="System.NotSupportedException"/>。
/// 因此「发射占位实现」必须有编译期诊断陪跑，否则会把原本的编译期错误
/// （CS0535）降级为运行期故障 —— 这是本缺陷修复过程中刻意避免的安全退化。
/// </para>
/// <para>
/// 调用约定：每次真正发射占位实现时都必须调用 <see cref="ReportUnsupportedMember"/>，
/// 即使该成员上已有更具体的诊断（MUD001/MUD002/HTTPCLIENT004/005/008/009/017）。
/// 两害相权取其轻：多报一条同源诊断，优于占位实现完全静默 ——
/// 因为更具体的诊断可能是分析器诊断，而实测「生成器报出 Error + NotConfigurable 诊断时，
/// 本次编译的分析器诊断整体不再呈现」，届时占位实现将没有任何提示。
/// </para>
/// </remarks>
internal static class ContractPlaceholder
{
    /// <summary>
    /// 报告「接口成员未生成实现，已发射占位实现」诊断（HTTPCLIENT024，Error）。
    /// </summary>
    /// <param name="context">生成上下文。</param>
    /// <param name="member">未被实现的接口成员。</param>
    /// <param name="reason">原因描述（用于拼接诊断消息）。</param>
    public static void ReportUnsupportedMember(GeneratorContext context, ISymbol member, string reason)
    {
        var location = member.Locations.FirstOrDefault() ?? context.InterfaceDeclaration.GetLocation();

        context.ProductionContext.ReportDiagnostic(Diagnostic.Create(
            Diagnostics.HttpClientMemberNotGeneratedPlaceholder,
            location,
            context.InterfaceSymbol.Name,
            member.Name,
            reason));
    }

    /// <summary>
    /// 解析占位成员的失败原因。
    /// </summary>
    /// <param name="context">生成上下文。</param>
    /// <param name="member">未被实现的接口成员。</param>
    /// <param name="defaultReason">通用原因（非切换契约场景原样返回）。</param>
    /// <returns>用于 HTTPCLIENT024 消息的原因文本。</returns>
    /// <remarks>
    /// <para>
    /// 仅当成员确实声明自切换契约接口时才给出切换相关指引，否则接口自身声明的其它成员会被误导为该契约问题。
    /// 复用 HTTPCLIENT024 而不新增诊断 ID，避免同一处出现双 Error。
    /// </para>
    /// </remarks>
    public static string ResolveReason(GeneratorContext context, ISymbol member, string defaultReason)
    {
        var declaringName = member.ContainingType
            ?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        var fromSwitchContract = declaringName is GlobalLegacyAppContextSwitcher
            or GlobalAppScopeSwitcher
            or GlobalAppContextHolder;

        if (!fromSwitchContract)
            return defaultReason;

        if (context.HasHttpClient)
        {
            return "接口继承了应用切换契约，但 HttpClient 模式不生成任何应用切换成员。" +
                   "请移除 HttpClient 模式参数（改用 Default 模式并继承 IAppScopeSwitcher），" +
                   "或改继承 IAppContextHolder 仅承载上下文持有能力";
        }

        if (!context.HasTokenManager)
        {
            return "接口继承了 IAppContextSwitcher，但 Default 模式不生成 GetTokenAsync。" +
                   "请改继承 IAppScopeSwitcher（Default 模式可用），或声明 TokenManage 切换到 TokenManager 模式；" +
                   "如仅需上下文持有能力，可改用 IAppContextHolder";
        }

        return defaultReason;
    }

    /// <summary><c>global::Mud.HttpUtils.IAppContextSwitcher</c> 的完全限定显示名。</summary>
    private const string GlobalLegacyAppContextSwitcher = "global::Mud.HttpUtils.IAppContextSwitcher";

    /// <summary><c>global::Mud.HttpUtils.IAppScopeSwitcher</c> 的完全限定显示名。</summary>
    private const string GlobalAppScopeSwitcher = "global::Mud.HttpUtils.IAppScopeSwitcher";

    /// <summary><c>global::Mud.HttpUtils.IAppContextHolder</c> 的完全限定显示名。</summary>
    private const string GlobalAppContextHolder = "global::Mud.HttpUtils.IAppContextHolder";

    /// <summary>
    /// 判断接口成员是否已由使用方手写实现。
    /// </summary>
    /// <param name="context">生成上下文。</param>
    /// <param name="member">待发射占位的接口成员。</param>
    /// <returns>已由使用方实现则返回 true，调用方应跳过占位成员。</returns>
    /// <remarks>
    /// <para>
    /// 为 true 时不得再发射占位，否则与使用方手写成员构成重复定义。探测范围仅限实现类自身，
    /// 基类实现的场景由调用方按继承配置先行排除。
    /// </para>
    /// </remarks>
    public static bool IsImplementedByUser(GeneratorContext context, ISymbol member)
    {
        var implementationType = GetImplementationType(context);
        if (implementationType == null)
            return false;

        foreach (var candidate in implementationType.GetMembers(member.Name))
        {
            // 静态与非静态成员分属不同契约面（接口静态抽象成员由实现类的静态成员满足）。
            if (candidate.IsStatic != member.IsStatic)
                continue;

            switch (candidate, member)
            {
                case (IMethodSymbol candidateMethod, IMethodSymbol interfaceMethod):
                    if (candidateMethod.MethodKind != MethodKind.Ordinary)
                        continue;
                    if (candidateMethod.TypeParameters.Length != interfaceMethod.TypeParameters.Length)
                        continue;
                    if (HasSameParameterTypes(candidateMethod.Parameters, interfaceMethod.Parameters))
                        return true;
                    break;

                case (IPropertySymbol candidateProperty, IPropertySymbol interfaceProperty):
                    if (candidateProperty.IsIndexer != interfaceProperty.IsIndexer)
                        continue;
                    if (HasSameParameterTypes(candidateProperty.Parameters, interfaceProperty.Parameters))
                        return true;
                    break;

                case (IEventSymbol, IEventSymbol):
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断类型是否含指针/函数指针，因而发射成员时需要 <c>unsafe</c> 修饰符。
    /// </summary>
    /// <param name="type">成员签名中的类型（返回类型或参数类型）。</param>
    /// <returns>需要 unsafe 上下文则返回 <c>true</c>。</returns>
    public static bool RequiresUnsafeContext(ITypeSymbol? type) => type switch
    {
        null => false,
        { TypeKind: TypeKind.Pointer or TypeKind.FunctionPointer } => true,
        // 指针数组（如 int*[]）同样需要 unsafe 上下文。
        IArrayTypeSymbol array => RequiresUnsafeContext(array.ElementType),
        _ => false,
    };

    /// <summary>
    /// 解析实现类符号（供探测使用方手写成员）。
    /// </summary>
    private static INamedTypeSymbol? GetImplementationType(GeneratorContext context)
    {
        var arity = context.InterfaceSymbol.TypeParameters.Length;
        var metadataName = arity == 0 ? context.ClassName : $"{context.ClassName}`{arity}";
        var fullName = string.IsNullOrEmpty(context.NamespaceName)
            ? metadataName
            : $"{context.NamespaceName}.{metadataName}";

        return context.Compilation.GetTypeByMetadataName(fullName);
    }

    /// <summary>
    /// 比较两组参数的类型是否逐一相同（含 ref 类别）。
    /// </summary>
    private static bool HasSameParameterTypes(
        ImmutableArray<IParameterSymbol> left,
        ImmutableArray<IParameterSymbol> right)
    {
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (left[i].RefKind != right[i].RefKind)
                return false;

            if (!SymbolEqualityComparer.Default.Equals(left[i].Type, right[i].Type))
                return false;
        }

        return true;
    }
}
