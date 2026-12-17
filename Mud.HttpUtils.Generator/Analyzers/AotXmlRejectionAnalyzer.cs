// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任。
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Mud.HttpUtils.Analyzers;

/// <summary>
/// 报告 AOT 上下文中使用 XML 序列化的接口方法。
/// </summary>
/// <remarks>
/// <para>
/// 诊断 AOT007 把 Native AOT 下 XmlSerializer 的运行时崩溃前移为编译期诊断。是否运行与级别由调用方传入：
/// 确认 Native AOT 为 Error，仅 IsAotCompatible 的模糊态为 Warning。
/// </para>
/// <para>
/// 定位契约：XML 判定来自 [SerializationMethod(Xml)] 时定位到该特性，来自 content-type 时定位到方法。
/// </para>
/// </remarks>
internal static class AotXmlRejectionAnalyzer
{
    private const string HttpClientApiAttributeFullName = "Mud.HttpUtils.Attributes.HttpClientApiAttribute";
    private const string SerializationMethodAttributeFullName = "Mud.HttpUtils.Attributes.SerializationMethodAttribute";

    /// <summary>
    /// 返回编译单元内 AOT 上下文下的 AOT007 诊断。
    /// </summary>
    /// <param name="compilation">编译单元。</param>
    /// <param name="isAotContext">是否处于 AOT 相关上下文；false 时返回空集。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <param name="descriptor">诊断描述符；为 null 时使用默认的 AOT007 描述符。</param>
    /// <returns>诊断集合；无 AOT 信号时为空。</returns>
    public static ImmutableArray<Diagnostic> Analyze(
        Compilation compilation,
        bool isAotContext,
        CancellationToken cancellationToken,
        DiagnosticDescriptor? descriptor = null)
    {
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();

        // 无 AOT 信号的项目即使引用本分析器也不受影响（设计意图：XML 在 JIT 部署仍完全可用）。
        if (!isAotContext)
            return diagnostics.ToImmutable();

        // [F-2c 修复·B-4] 语法级预筛前移：无 [HttpClientApi] 文本的项目直接返回（保守不漏报，
        // 详见 SyntaxPrefilter）。AOT007 的分析对象就是 [HttpClientApi] 接口方法，命中后才付全树遍历。
        if (!SyntaxPrefilter.MayContain(compilation, "HttpClientApi"))
            return diagnostics.ToImmutable();

        var httpClientApiAttr = compilation.GetTypeByMetadataName(HttpClientApiAttributeFullName);
        if (httpClientApiAttr == null)
            return diagnostics.ToImmutable();

        // [F10] 默认 Error（保持既有调用面兼容）。
        var effectiveDescriptor = descriptor ?? Diagnostics.AotXmlNotSupportedInAot;

        var serializationMethodAttr = compilation.GetTypeByMetadataName(SerializationMethodAttributeFullName);

        // 复用 AotDtoCoverageAnalyzer 已验证的遍历模式：从 SyntaxTrees 获取 InterfaceDeclarationSyntax，
        // 再通过 SemanticModel.GetDeclaredSymbol 获取 INamedTypeSymbol。
        foreach (var syntaxTree in compilation.SyntaxTrees)
        {
            if (cancellationToken.IsCancellationRequested)
                return diagnostics.ToImmutable();

            var semanticModel = compilation.GetSemanticModel(syntaxTree);
            var root = syntaxTree.GetRoot(cancellationToken);

            foreach (var interfaceDecl in root.DescendantNodes().OfType<InterfaceDeclarationSyntax>())
            {
                var interfaceSymbol = semanticModel.GetDeclaredSymbol(interfaceDecl, cancellationToken);
                if (interfaceSymbol == null)
                    continue;

                // [F-2c] 两段式属性判定：先比对属性名字符串（廉价），命中再走符号精确比较（语义不变）。
                var hasHttpClientApi = interfaceSymbol.GetAttributes()
                    .Any(a => a.AttributeClass?.Name == "HttpClientApiAttribute"
                        && SymbolEqualityComparer.Default.Equals(a.AttributeClass, httpClientApiAttr));
                if (!hasHttpClientApi)
                    continue;

                // [E-5] 接口级 [IgnoreGenerator]：用户明确自行实现，不生成实现类 ⇒ 不存在
                // XmlSerializer 代码 ⇒ AOT007 不应报（当前以 Error 阻断，属特性豁免失败）。
                if (GeneratorAttributeFilters.HasIgnoreGenerator(interfaceSymbol))
                    continue;

                foreach (var method in interfaceSymbol.GetMembers().OfType<IMethodSymbol>())
                {
                    if (cancellationToken.IsCancellationRequested)
                        return diagnostics.ToImmutable();

                    // [GEN-22][§8.7] 与 MudHttpInterfaceAnalyzer.cs:102 同口径：仅普通显式声明的方法，
                    // 排除属性/索引器访问器等非 Ordinary 及隐式成员，消除「同一接口在两分析器中方法集合不同」的口径漂移。
                    if (method.MethodKind != MethodKind.Ordinary || method.IsImplicitlyDeclared)
                        continue;

                    // [P1-2] 廉价预门控：只对该方法可能使用 XML 时才调用重型 MethodAnalyzer.AnalyzeMethod。
                    if (!MayUseXml(method, interfaceDecl, cancellationToken))
                        continue;

                    MethodAnalysisResult methodInfo;
                    try
                    {
                        methodInfo = MethodAnalyzer.AnalyzeMethod(compilation, method, interfaceDecl, semanticModel);
                    }
                    catch (Exception ex)
                    {
                        // [T8 修复] 单个方法分析失败不应阻断其他方法的诊断，但记录日志以便排查
                        GeneratorDebugLogger.LogError("AOT007_MethodAnalyze", ex);
                        continue;
                    }

                    if (!methodInfo.IsValid)
                        continue;

                    // XML 使用判定（D17）：接口/方法级 [SerializationMethod(Xml)]、响应 XML、Body XML。
                    bool usesXml =
                        methodInfo.SerializationMethod == "Xml" ||
                        ContentTypeHelper.IsXmlContentType(methodInfo.ResponseContentType) ||
                        ContentTypeHelper.IsXmlContentType(methodInfo.GetEffectiveContentType());

                    if (!usesXml)
                        continue;

                    // 诊断定位：优先定位到 [SerializationMethod(Xml)] 特性（方法级优先，其次接口级），
                    // 使 CodeFix 能从诊断位置直接定位到可替换的特性；否则回退到方法位置。
                    Location? location = null;
                    if (methodInfo.SerializationMethod == "Xml" && serializationMethodAttr != null)
                    {
                        var attr = method.GetAttributes().FirstOrDefault(a =>
                                SymbolEqualityComparer.Default.Equals(a.AttributeClass, serializationMethodAttr))
                            ?? interfaceSymbol.GetAttributes().FirstOrDefault(a =>
                                SymbolEqualityComparer.Default.Equals(a.AttributeClass, serializationMethodAttr));
                        location = attr?.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
                    }

                    // [GEN-20][§8.7] 定位提升：无 [SerializationMethod(Xml)] 特性时（XML 由
                    // ResponseContentType/Body 推断），优先定位到 [Get]/[Post] 等 HTTP 方法特性语法，
                    // 再回退到方法声明，最后才回退到接口声明——span 落在特性或方法声明范围内，而非整个接口。
                    location ??= GetHttpMethodAttributeSyntaxLocation(method, cancellationToken)
                        ?? method.Locations.FirstOrDefault()
                        ?? interfaceDecl.GetLocation();

                    diagnostics.Add(Diagnostic.Create(
                        effectiveDescriptor,
                        location,
                        interfaceSymbol.Name,
                        method.Name));
                }

                // [修复] 基接口继承方法的方法级 [SerializationMethod(Xml)] 补扫：
                // 生成器经 TypeSymbolHelper.GetAllMethods(includeParentInterfaces: true) 将继承方法纳入
                // 生成管线并真实走 XML 管线（AOT 下 XmlSerializer 字段构造抛 PlatformNotSupportedException），
                // 而上方循环仅遍历声明成员（GetMembers）→ 继承方法编译期静默放行。
                // 只读方法级特性（接口级特性不被生成器继承——勘误：运行时实际走 Json，
                // 此处若报 AOT007 即误导性误报，故刻意不读接口级）；
                // 不进入重型 MethodAnalyzer.AnalyzeMethod，符合 [P1-2] 预门控精神。
                var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);   // 防菱形继承重复诊断
                try
                {
                    foreach (var baseIface in interfaceSymbol.AllInterfaces)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return diagnostics.ToImmutable();

                        // 跳过「本编译 且 自身带 [HttpClientApi]」的基接口：它会被外层循环独立访问
                        //（其方法级特性已在那一轮报告），重复扫描会产生重复诊断。其余基接口
                        //（引用程序集、或同编译但未标注 [HttpClientApi]）外层循环不可达，必须在此补扫。
                        if (SymbolEqualityComparer.Default.Equals(baseIface.ContainingAssembly, compilation.Assembly)
                            && baseIface.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, httpClientApiAttr)))
                            continue;

                        foreach (var baseMethod in baseIface.GetMembers().OfType<IMethodSymbol>())
                        {
                            if (baseMethod.MethodKind != MethodKind.Ordinary || baseMethod.IsImplicitlyDeclared)
                                continue;
                            if (!visited.Add(baseMethod))
                                continue;

                            var methodAttr = baseMethod.GetAttributes().FirstOrDefault(a =>
                                serializationMethodAttr != null
                                && SymbolEqualityComparer.Default.Equals(a.AttributeClass, serializationMethodAttr));
                            if (methodAttr == null)
                                continue;

                            var methodName = MethodAnalyzer.ReadSerializationMethodName(methodAttr);
                            if (!string.Equals(methodName, "Xml", StringComparison.Ordinal))
                                continue;

                            // 定位契约：基接口在本编译且有语法 → 方法声明（CodeFix 补写路径可用）；
                            // 跨程序集（元数据符号无语法）→ 回退接口声明（CodeFix 无操作，由消息引导——
                            // 与既有「跨程序集 content-type 来源」回退行为一致）。
                            var inheritedLocation = baseMethod.DeclaringSyntaxReferences.Length > 0
                                ? baseMethod.Locations.FirstOrDefault()
                                : interfaceDecl.GetLocation();
                            diagnostics.Add(Diagnostic.Create(
                                effectiveDescriptor,
                                inheritedLocation,
                                interfaceSymbol.Name,
                                baseMethod.Name));
                        }
                    }
                }
                catch (Exception ex)
                {
                    // [修复] 异常护栏：宁少报不可抛；异常时保留已收集诊断返回。
                    GeneratorDebugLogger.LogError("AOT007_InheritedXml", ex);
                }
            }
        }

        return diagnostics.ToImmutable();
    }

    /// <summary>
    /// 语法级预门控：判定该方法是否可能使用 XML。
    /// </summary>
    /// <param name="method">待判定的方法符号。</param>
    /// <param name="interfaceDecl">方法所属接口的语法声明（接口级特性对全部方法生效）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>可能存在 XML 信号时返回 true，放行到全量分析。</returns>
    /// <remarks>
    /// <para>
    /// 只扫描特性语法（接口声明、方法声明、参数声明），不扫全语法树文本：生成代码含 ResponseContentType
    /// 字面量，全树文本匹配会恒为放行。判定为超集近似，命中后可能仍判为非 XML。
    /// </para>
    /// <para>
    /// XML 信号源来自特性语法，新增信号源时必须同步扩展 <see cref="AttributeMaySignalXml"/>，否则 AOT007 漏报。
    /// </para>
    /// </remarks>
    private static bool MayUseXml(
        IMethodSymbol method,
        InterfaceDeclarationSyntax interfaceDecl,
        CancellationToken cancellationToken)
    {
        // 接口级信号（接口级 [SerializationMethod(Xml)] / [HttpClientApi(ContentType = "...")]）对全部方法生效
        if (HasXmlSignal(interfaceDecl.AttributeLists))
            return true;

        var methodSyntax = method.DeclaringSyntaxReferences.FirstOrDefault()
            ?.GetSyntax(cancellationToken) as MethodDeclarationSyntax;

        // 语法不可用（极端场景）→ 保守放行，宁可多分析不可漏报
        if (methodSyntax == null)
            return true;

        if (HasXmlSignal(methodSyntax.AttributeLists))
            return true;

        foreach (var parameter in methodSyntax.ParameterList.Parameters)
        {
            if (HasXmlSignal(parameter.AttributeLists))
                return true;
        }

        return false;
    }

    /// <summary>扫描一组特性列表是否含 XML 信号（超集近似，详见 <see cref="MayUseXml"/>）。</summary>
    private static bool HasXmlSignal(SyntaxList<AttributeListSyntax> attributeLists)
    {
        foreach (var attributeList in attributeLists)
        {
            foreach (var attribute in attributeList.Attributes)
            {
                if (AttributeMaySignalXml(attribute))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 单个特性语法是否可能携带 XML 信号（特性名、命名参数名、字面量内容三处，文本级超集判定）。
    /// </summary>
    private static bool AttributeMaySignalXml(AttributeSyntax attribute)
    {
        var text = attribute.ToString();
        return text.IndexOf("SerializationMethod", StringComparison.Ordinal) >= 0
            // 命名参数 ResponseContentType / ContentType（"ResponseContentType" 含 "ContentType" 子串）
            || text.IndexOf("ContentType", StringComparison.Ordinal) >= 0
            // 字面量内容类型（如 [Body("application/xml")]、[Post("/x", ResponseContentType = "text/xml")]）
            || text.IndexOf("xml", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// 取 HTTP 方法特性在源码中的位置。
    /// </summary>
    /// <returns>特性位置；无 HTTP 方法特性时为 null。</returns>
    private static Location? GetHttpMethodAttributeSyntaxLocation(IMethodSymbol method, CancellationToken cancellationToken)
    {
        var httpAttr = MethodAnalyzer.FindHttpMethodAttributeFromAttributes(method.GetAttributes());
        if (httpAttr == null)
            return null;
        return httpAttr.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
    }
}
