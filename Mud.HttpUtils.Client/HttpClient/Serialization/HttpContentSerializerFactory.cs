// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mud.HttpUtils;

/// <summary>构建并合并 JSON 序列化选项。</summary>
/// <remarks>
/// 合并消费方解析器、库内置源生成上下文，并在 JIT 环境下补充反射解析器，各条代码路径口径一致。
/// 返回值始终是新实例，不会改写共享静态状态。
/// </remarks>
public static class HttpContentSerializerFactory
{
    private static readonly JsonSerializerOptions s_defaultJsonSerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>构建默认 JSON 序列化选项。</summary>
    /// <param name="injected">消费方经 DI 或编程式注入的选项，可为 null。</param>
    /// <param name="explicitResolver">编程式注入的类型解析器。</param>
    /// <returns>合并后的新 <see cref="JsonSerializerOptions"/> 实例。</returns>
    /// <remarks>
    /// <paramref name="injected"/> 非 null 时以其副本为合并基座，其命名策略、枚举转换与自定义转换器全部生效；
    /// 为 null 时使用库默认模板。AOT 分支只组合源生成上下文。
    /// </remarks>
    public static JsonSerializerOptions BuildOptions(
    JsonSerializerOptions? injected,
#if NET8_0_OR_GREATER
    System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? explicitResolver = null)
#else
 object? explicitResolver = null)
#endif
    => BuildOptionsCore(injected, explicitResolver, null);

    /// <summary>构建选项并应用显式编码器。</summary>
    /// <remarks>
    /// 与 <see cref="BuildOptions"/> 的唯一差异是接受编码器，且编码器在合并基座之后写入，
    /// 不会被消费方注入的选项反向覆盖。裁剪与 AOT 告警的抑制挂在本方法上，因为实际告警位置在此。
    /// </remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "DefaultJsonTypeInfoResolver 仅在 RuntimeFeature.IsDynamicCodeSupported==true 的 JIT 分支实例化；AOT 分支只组合源生成 context，永不执行该行。")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3050",
    Justification = "同上：JIT 专属分支，Native AOT 运行时不可达。")]
#endif
    private static JsonSerializerOptions BuildOptionsCore(
    JsonSerializerOptions? injected,
    object? explicitResolver,
    System.Text.Encodings.Web.JavaScriptEncoder? encoder)
    {
        // 优先使用 EnhancedHttpClientOptions.JsonTypeInfoResolver（编程式注入）
        // 其次使用 IOptions<JsonSerializerOptions>.TypeInfoResolver（DI 注入）。
        // netstandard2.0/net6.0 下 explicitResolver 形参为 object?（公共 API 兼容），按接口强转。
        // [遗留修复] 旧实现以 #if NET8_0_OR_GREATER 包裹整个合并逻辑，net6/netstandard2.0 走 #else
        // 直接返回默认选项副本，静默丢弃消费方注入的 resolver（JsonOptionsAotTests 在 net6 上确定性失败）。
        // T11 已证明 resolver 类型由 System.Text.Json ≥ 8.0 包覆盖所有 TFM，故合并逻辑不再按 TFM 裁剪。
        System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? resolver =
        explicitResolver as System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver;
        resolver ??= injected?.TypeInfoResolver;

        // 库内置兜底上下文（始终包含，保证内部类型可用）
        System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver builtIn = MudHttpJsonContext.Default;

        // 合并基座。消费方注入的 options 非 null 时以其副本为基座，
        // 保留 camelCase/枚举字符串化/自定义 converter 等全量设置（此前仅取 resolver，其余设置被静默丢弃）；
        // injected 为 null 时维持库默认模板。始终返回新实例，避免改写消费方或库级共享状态。
        JsonSerializerOptions mergeBase = injected is null
        ? new JsonSerializerOptions(s_defaultJsonSerializerOptions)
        : new JsonSerializerOptions(injected);

        // B7：显式编码器在合并基座之后写入（优先级高于消费方注入的 Encoder）。
        if (encoder != null)
            mergeBase.Encoder = encoder;

        if (resolver != null)
        {
            // 消费方提供了 resolver
#if NET6_0_OR_GREATER
            if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
            {
                // JIT：再 Combine 一个 DefaultJsonTypeInfoResolver 作反射兜底，兼容未声明类型
                return new JsonSerializerOptions(mergeBase)
                {
                    TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(
                resolver, builtIn,
                new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver())
                };
            }
            // AOT：仅源生成，杜绝静默回退反射
            return new JsonSerializerOptions(mergeBase)
            {
                TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(resolver, builtIn)
            };
#else
// netstandard2.0：无 RuntimeFeature.IsDynamicCodeSupported，且不参与 Native AOT，恒走 JIT 合并路径
 return new JsonSerializerOptions(mergeBase)
 {
 TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(
 resolver, builtIn,
 new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver())
 };
#endif
        }

        // 未提供 resolver：
#if NET6_0_OR_GREATER
        if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported == false)
        {
            // AOT 且未提供 resolver：仅组合库内置上下文，避免回退反射
            return new JsonSerializerOptions(mergeBase)
            {
                TypeInfoResolver = builtIn
            };
        }
#endif

        // JIT（或 netstandard2.0）且未提供 resolver：必须合并库内置上下文（builtIn）+ 反射兜底（DefaultJsonTypeInfoResolver）。
        // 若此处只返回无 resolver 的裸副本，库内部类型（MudHttpJsonContext 覆盖的类型）在消费方
        // 未注入 resolver 时将无法解析，默认序列化器在“零配置”场景下会退化为不可用。
        // 返回副本而非共享静态实例，避免消费方通过 Options 属性改写库级共享状态。
        return new JsonSerializerOptions(mergeBase)
        {
            TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(
        builtIn,
        new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver())
        };
    }

    /// <summary>
    /// 未注入序列化器时创建默认实例。内部调用 <see cref="BuildOptions"/> 合并库内置 <c>MudHttpJsonContext.Default</c>。
    /// </summary>
    /// <param name="injected">消费方通过 DI 注入的选项。</param>
    /// <param name="explicitResolver">编程式注入的类型解析器。</param>
    /// <returns>带合并 options 的 <see cref="SystemTextJsonContentSerializer"/> 实例。</returns>
    public static IHttpContentSerializer CreateDefault(
    JsonSerializerOptions? injected = null,
#if NET8_0_OR_GREATER
    System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? explicitResolver = null)
#else
 object? explicitResolver = null)
#endif
    => new SystemTextJsonContentSerializer(BuildOptionsCore(injected, explicitResolver, null));

    /// <summary>
    /// B7：带显式编码器的重载（供 <c>EnhancedHttpClientOptions.JsonEncoder</c> 按客户端粒度生效）。
    /// </summary>
    /// <param name="injected">消费方通过 DI 注入的选项。</param>
    /// <param name="explicitResolver">编程式注入的类型解析器。</param>
    /// <param name="encoder">显式编码器；为 <c>null</c> 时保持既有优先级（消费方注入 → 库默认）。</param>
    /// <returns>带合并 options 的 <see cref="SystemTextJsonContentSerializer"/> 实例。</returns>
    public static IHttpContentSerializer CreateDefault(
    JsonSerializerOptions? injected,
#if NET8_0_OR_GREATER
    System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver? explicitResolver,
#else
 object? explicitResolver,
#endif
    System.Text.Encodings.Web.JavaScriptEncoder? encoder)
    => new SystemTextJsonContentSerializer(BuildOptionsCore(injected, explicitResolver, encoder));
}
