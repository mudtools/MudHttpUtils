// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 判定接口方法的返回类型是否受支持。
/// </summary>
/// <remarks>
/// <para>
/// 生成器与 MUD002 共用本判定：只接受 Task、Task&lt;T&gt;、ValueTask、ValueTask&lt;T&gt; 与 IAsyncEnumerable&lt;T&gt;，
/// 裸返回类型（含 void）一律不支持。判定按符号名与元数而非显示串，避免两处上下文退化出不同结论。
/// </para>
/// <para>
/// 新增受支持形态时必须同步：本类判定、生成器的执行体分支、MUD002 文案、README 清单与能力契约测试。
/// </para>
/// </remarks>
internal static class ReturnTypeSupport
{
    /// <summary>
    /// 受支持返回形态清单，供 README 守卫比对。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 与 <see cref="IsSupported"/> 是同一能力的两处表达，判定逻辑仍以 <see cref="IsSupported"/> 为准。
    /// </para>
    /// </remarks>
    public static readonly string[] SupportedReturnShapes =
    [
        "Task", "Task<T>", "ValueTask", "ValueTask<T>", "IAsyncEnumerable<T>",
    ];

    /// <summary>元素类型显示格式：全限定 + 特殊类型关键字，保证生成的类型名在任意上下文中可用。</summary>
    private static readonly SymbolDisplayFormat ElementTypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier |
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    /// <summary>
    /// 判断接口方法的返回类型是否为生成器支持的类型形态。
    /// </summary>
    /// <param name="returnType">接口方法的返回类型符号（非方法体的内部响应类型）。</param>
    /// <returns>受支持返回 <c>true</c>。</returns>
    public static bool IsSupported(ITypeSymbol returnType) =>
        // Task / Task<T> / ValueTask / ValueTask<T>：复用生成器判定（名称 + 元数）。
        TypeSymbolHelper.IsAsyncType(returnType) ||
        // IAsyncEnumerable<T>（流式返回）。
        IsAsyncEnumerable(returnType);

    /// <summary>
    /// 判断返回类型是否为 <c>IAsyncEnumerable&lt;T&gt;</c>。
    /// </summary>
    public static bool IsAsyncEnumerable(ITypeSymbol returnType) =>
        returnType is INamedTypeSymbol { Name: "IAsyncEnumerable" } named && named.TypeArguments.Length == 1;

    /// <summary>
    /// 提取 <c>IAsyncEnumerable&lt;T&gt;</c> 的元素类型 <c>T</c> 的显示名（非该方法参数时返回 <c>null</c>）。
    /// </summary>
    public static string? GetAsyncEnumerableElementType(ITypeSymbol returnType) =>
        IsAsyncEnumerable(returnType)
            ? ((INamedTypeSymbol)returnType).TypeArguments[0].ToDisplayString(ElementTypeFormat)
            : null;
}
