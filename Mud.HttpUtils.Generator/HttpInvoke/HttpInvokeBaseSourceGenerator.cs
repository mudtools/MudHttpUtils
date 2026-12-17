// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 生成Http调用代码的源代码生成器基类
/// </summary>
/// <remarks>
/// 提供Web API相关的公共功能，包括HttpClient特性处理、HTTP方法验证等
/// </remarks>
internal abstract class HttpInvokeBaseSourceGenerator : TransitiveCodeGenerator
{

    #region Configuration

    /// <inheritdoc/>
    /// <remarks>
    /// 本实现仅作**契约声明与测试靶点**（<c>TransitiveCodeGeneratorTests</c> 依赖它验证基类契约），
    /// **不是实现类生成文件的生效 using 源**——实现类生成文件使用
    /// <see cref="GeneratedCodeConsts.ImplementationFileUsings"/>（单一事实源）。
    /// 历史成因：本方法与 <c>ClassStructureGenerator</c> 的私有静态列表曾各自维护一份 using 列表，
    /// 三份分叉导致实现类缺 <c>System.Linq</c>/<c>System.Collections.Generic</c> 而编译失败。
    /// 请勿在子类中再次重写以"补全"实现类 using。
    /// </remarks>
    protected override System.Collections.ObjectModel.Collection<string> GetFileUsingNameSpaces()
    {
        return
        [
            "System",
            "System.Net.Http",
            "System.Text",
            "System.Text.Json",
            "System.Threading.Tasks",
            "System.Collections.Generic",
            "System.Linq",
            "Microsoft.Extensions.Logging",
            "Microsoft.Extensions.Options",
        ];
    }

    protected virtual string[] ApiWrapAttributeNames() => HttpClientGeneratorConstants.HttpClientApiAttributeNames;

    protected virtual string GetFullyQualifiedAttributeName() => "Mud.HttpUtils.Attributes.HttpClientApiAttribute";

    #endregion

    #region Generator Initialization and Execution

    /// <summary>
    /// 注册增量生成管道。
    /// </summary>
    /// <param name="context">初始化上下文。</param>
    /// <remarks>
    /// <para>
    /// 语义数据在 transform 阶段一次捕获并打包为 <see cref="InterfaceModel"/>，以接口源文本指纹做增量比较，
    /// 接口未变化时不触发输出。管道含逐接口与全局两个注册点：前者供单接口产物，后者供需要全量视野的产物；
    /// 子类未重写某注册点即不产生该侧产物。
    /// </para>
    /// <para>
    /// 约束：指纹未变时语义模型可能来自上一次编译，依赖的其它文件语义变化需强制重新生成才会生效。
    /// </para>
    /// </remarks>
    public override void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var interfaceModels = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                fullyQualifiedMetadataName: GetFullyQualifiedAttributeName(),
                predicate: static (node, _) => node is InterfaceDeclarationSyntax,
                transform: static (ctx, _) => new InterfaceModel(
                    (InterfaceDeclarationSyntax)ctx.TargetNode,
                    ctx))
            .WithComparer(EqualityComparer<InterfaceModel>.Default)
            .WithTrackingName("HttpInvokeBase_SyntaxProvider");

        // [F4 修复] 逃生舱 salt：ForceHttpGenerator=true 时强制下游 RegisterSourceOutput 重跑。
        // 判定发生在下游节点，故不把开关塞进 InterfaceModel.Fingerprint（避免污染缓存粒度）；
        // 仅让一个「值相等且稳定」的 salt 参与下游输入组合：force→"force"、normal→"normal"，
        // 值不变时仍命中缓存，值翻转时必然 Modified。
        // [E-3] 追加生成器版本号进 salt：NuGet 升级后生成器行为可能变化，旧产物残留必须被强制刷新。
        var generationSalt = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => BuildSalt(provider.GlobalOptions))
            .WithTrackingName("HttpInvokeBase_GenerationSalt");

        // 配置值快照——把引用型 Provider 中影响生成内容的配置值抽为值相等输入，
        // IDE 重建 Provider 实例但配置值不变时下游命中缓存（原 Combine(provider) 会使全量 Modified）。
        var configSnapshot = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => GeneratorConfigSnapshot.Create(provider))
            .WithComparer(GeneratorConfigSnapshot.Comparer)
            .WithTrackingName("HttpInvokeBase_ConfigSnapshot");

        // ── 注册点 1：逐接口（per-item）────────────────────────────────────────────
        // InterfaceModel 的等价性由 WithComparer(指纹) 决定，故此处每个接口元素独立缓存：
        // 仅当「该接口」的指纹或 salt 变化时，才会重跑对应的 ExecuteInterfaceGenerator。
        var perInterfaceData = interfaceModels
            .Combine(configSnapshot)
            .Combine(generationSalt)
            .WithTrackingName("HttpInvokeBase_CompleteData");

        context.RegisterSourceOutput(perInterfaceData,
            (ctx, provider) => ExecuteInterfaceGenerator(
                model: provider.Left.Left,
                context: ctx,
                configSnapshot: provider.Left.Right,
                generationSalt: provider.Right));

        // ── 注册点 2：全局（需要全量接口视野的产物）─────────────────────────────────
        var collectedModels = interfaceModels
            .Collect()
            .WithTrackingName("HttpInvokeBase_Collected");

        var globalData = collectedModels
            .Combine(configSnapshot)
            .Combine(generationSalt)
            .WithTrackingName("HttpInvokeBase_GlobalData");

        context.RegisterSourceOutput(globalData,
            (ctx, provider) => ExecuteGenerator(
                interfaces: provider.Left.Left,
                context: ctx,
                configSnapshot: provider.Left.Right,
                generationSalt: provider.Right));
    }

    /// <summary>
    /// 构造下游失效信号。仅纳入需要强制重生成的值（ForceHttpGenerator + 生成器版本），
    /// 保持值稳定（避免每次编译都新值导致恒重跑）。
    /// </summary>
    private static string BuildSalt(AnalyzerConfigOptions globalOptions)
    {
        var force = ProjectConfigHelper.ReadConfigValueAsBool(globalOptions, "build_property.ForceHttpGenerator", false);
        return $"{GeneratedCodeConsts.GeneratorVersion}|{(force ? "force" : "normal")}";
    }

    /// <summary>
    /// 逐接口生成逻辑（per-item 注册点，具备真 per-interface 增量缓存）。
    /// </summary>
    /// <param name="model">单个接口模型。通过 <see cref="InterfaceModel.Context"/> 携带
    /// <see cref="SemanticModel"/>（含 <see cref="Compilation"/>）。</param>
    /// <param name="context">源码生成上下文</param>
    /// <param name="configSnapshot">配置值快照（值相等增量输入，替代原引用型 Provider）。</param>
    /// <param name="generationSalt">增量失效信号。仅用于强制重生成，不参与生成内容。</param>
    /// <remarks>
    /// 默认空实现：仅产出全局产物（如 DI 注册扩展方法）的生成器无需重写本方法。
    /// 重写本方法的生成器应<strong>只</strong>产出与该接口一一对应的源文件，
    /// 否则会把可缓存粒度重新拉回「全量」（退化为 Phase3 修复前的行为）。
    /// </remarks>
    protected virtual void ExecuteInterfaceGenerator(
        InterfaceModel model,
        SourceProductionContext context,
        GeneratorConfigSnapshot configSnapshot,
        string generationSalt)
    {
    }

    /// <summary>
    /// 全局生成逻辑（全量注册点，需要全部接口视野的产物）。
    /// </summary>
    /// <param name="interfaces">所有标记目标特性的接口模型。每个 <see cref="InterfaceModel"/> 通过
    /// <see cref="InterfaceModel.Context"/> 携带 <see cref="SemanticModel"/>（含 <see cref="Compilation"/>）。</param>
    /// <param name="context">源码生成上下文</param>
    /// <param name="configSnapshot">配置值快照（值相等增量输入，替代原引用型 Provider）。</param>
    /// <param name="generationSalt">增量失效信号。仅用于强制重生成，不参与生成内容。</param>
    /// <remarks>
    /// 默认空实现：仅产出逐接口产物的生成器无需重写本方法。
    /// 注意本注册点的输入是 <c>Collect()</c> 后的整份数组，任一接口变化都会重跑——
    /// 只应把「必须全局视野」的内容放在这里。
    /// </remarks>
    protected virtual void ExecuteGenerator(
        ImmutableArray<InterfaceModel> interfaces,
        SourceProductionContext context,
        GeneratorConfigSnapshot configSnapshot,
        string generationSalt)
    {
    }

    #endregion
}
