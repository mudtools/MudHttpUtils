// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Diagnostics;

namespace Mud.HttpUtils.Models;

/// <summary>
/// FormContent 类生成模型，作为增量管道中 transform 阶段的输出。
/// </summary>
/// <remarks>
/// 将 <see cref="ClassDeclarationSyntax"/> 与其 <see cref="GeneratorAttributeSyntaxContext"/> 打包为可比较单元，
/// 并预解析 <see cref="INamedTypeSymbol"/> 避免下游重复解析。<see cref="Fingerprint"/> 为类声明去除琐事后的源文本，
/// 用于相等性比较与增量缓存：源文本未变化即不触发输出，故不把 <c>CompilationProvider</c> 纳入管道。
/// </remarks>
[DebuggerDisplay("{Syntax.Identifier.Text} (Fingerprint={Fingerprint?.Length} chars)")]
internal readonly struct FormContentModel : IEquatable<FormContentModel>
{
    /// <summary>
    /// 类声明语法节点。
    /// </summary>
    public ClassDeclarationSyntax Syntax { get; }

    /// <summary>
    /// 特性语法上下文，提供 SemanticModel（含 Compilation）和匹配的 AttributeData。
    /// </summary>
    public GeneratorAttributeSyntaxContext Context { get; }

    /// <summary>
    /// 预解析的类类型符号，避免下游重复调用 <c>SemanticModel.GetDeclaredSymbol</c>。
    /// 当类存在语法错误时可能为 null。
    /// </summary>
    public INamedTypeSymbol? Symbol { get; }

    /// <summary>
    /// 类声明的完整源文本指纹，用于增量缓存比较。
    /// </summary>
    public string Fingerprint { get; }

    public FormContentModel(ClassDeclarationSyntax syntax, GeneratorAttributeSyntaxContext context)
    {
        Syntax = syntax;
        Context = context;
        Symbol = context.SemanticModel.GetDeclaredSymbol(syntax) as INamedTypeSymbol;
        // 使用 WithoutTrivia 排除注释/空白，避免仅 trivia 变更触发重新生成（与 InterfaceModel 一致）
        Fingerprint = syntax.WithoutTrivia().ToString();
    }

    public bool Equals(FormContentModel other) =>
        string.Equals(Fingerprint, other.Fingerprint, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is FormContentModel other && Equals(other);

    public override int GetHashCode() => Fingerprint is { Length: > 0 } fp ? StringComparer.Ordinal.GetHashCode(fp) : 0;
}
