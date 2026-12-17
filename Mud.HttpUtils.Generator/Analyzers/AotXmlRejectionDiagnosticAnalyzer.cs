// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任。
// -----------------------------------------------------------------------

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Mud.HttpUtils.Analyzers;

/// <summary>
/// 注册 AOT007 编译级诊断。
/// </summary>
/// <remarks>
/// <para>
/// 通过 <c>RegisterCompilationAction</c> 注册，诊断随每次编译重算，不受生成管道增量失效影响。
/// </para>
/// <para>
/// 按 AOT 模式三态分流：确认 Native AOT 报 Error，仅 IsAotCompatible 的模糊态报 Warning，
/// 无 AOT 信号或显式 JIT 不报；模式与配置由 <see cref="AotModeResolver"/> 读取，与生成器同源。
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class AotXmlRejectionDiagnosticAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(
            Diagnostics.AotXmlNotSupportedInAot,
            Diagnostics.AotXmlNotSupportedInAotWarning);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);

        context.RegisterCompilationAction(ctx =>
        {
            // [Phase2 修复 2.2] 异常护栏：分析器宁少报不可抛，避免 AD0001 整轮禁用。
            try
            {
                var globalOptions = ctx.Options.AnalyzerConfigOptionsProvider?.GlobalOptions;

                // [修复·B-6] AOT 诊断总开关（默认 true 不破坏现有行为），为 false 时整体退出。
                if (!ProjectConfigHelper.ReadConfigValueAsBool(globalOptions, "build_property.MudEnableAotDiagnostics", true))
                    return;

                // [F11 修复] 三态分流（详见类型注释）：确认 AOT → Error；模糊态 → Warning；其余不运行。
                var isAotConfirmed = AotModeResolver.Resolve(globalOptions) == AotRuntimeMode.Aot;
                var isAotAnalyzerOnly = AotModeResolver.IsAotAnalyzerOnly(globalOptions);

                if (!isAotConfirmed && !isAotAnalyzerOnly)
                    return;

                // 级别与状态一一对应：确认 AOT（运行期会真的抛 PlatformNotSupportedException）→ Error；
                // 仅启用 AOT 分析器（运行期未声明）→ Warning 降级提示。
                var descriptor = isAotConfirmed
                    ? Diagnostics.AotXmlNotSupportedInAot
                    : Diagnostics.AotXmlNotSupportedInAotWarning;

                foreach (var diagnostic in AotXmlRejectionAnalyzer.Analyze(
                             ctx.Compilation, isAotContext: true, ctx.CancellationToken, descriptor))
                {
                    ctx.ReportDiagnostic(diagnostic);
                }
            }
            catch (Exception ex)
            {
                GeneratorDebugLogger.LogError(nameof(AotXmlRejectionDiagnosticAnalyzer), ex);
            }
        });
    }
}
