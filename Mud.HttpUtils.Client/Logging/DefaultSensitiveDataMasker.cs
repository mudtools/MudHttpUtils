// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Encodings.Web;

#if NET6_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif

namespace Mud.HttpUtils;

/// <summary>
/// 提供基于反射的敏感数据掩码（非 AOT 场景）。
/// </summary>
/// <remarks>
/// 字符串掩码支持完全隐藏、部分掩码、仅类型信息三种模式；对象掩码按 SensitiveData 特性反射识别字符串属性并递归处理嵌套对象。
/// 具备引用相等性循环检测与 5 层深度上限，属性元数据按类型缓存；实例线程安全。
/// Native AOT 下属性与特性元数据可能被裁剪导致漏脱敏，AOT 场景应使用 <see cref="AotSafeSensitiveDataMasker"/>。
/// </remarks>
/// <example>
/// <code>
/// var masker = new DefaultSensitiveDataMasker();
/// var masked = masker.Mask("1234567890", SensitiveDataMaskMode.Mask, 2, 2); // "12***90"
/// var maskedObj = masker.MaskObject(new { Username = "john", Password = "secret123" });
/// </code>
/// </example>
[Obsolete("AOT 下不安全，请使用 AotSafeSensitiveDataMasker。详见 https://learn.microsoft.com/dotnet/core/deploying/native-aot")]
public class DefaultSensitiveDataMasker : ISensitiveDataMasker
{
    /// <summary>
    /// 掩码字符串常量，用于替换敏感数据。
    /// </summary>
    private const string MaskString = "***";

    /// <summary>
    /// 敏感数据特性名称常量，用于反射识别敏感属性。
    /// </summary>
    private const string SensitiveDataAttributeName = "SensitiveDataAttribute";

    /// <summary>
    /// 最大掩码深度，防止递归处理嵌套对象时发生栈溢出。
    /// </summary>
    private const int MaxMaskDepth = 5;

    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IHttpContentSerializer _contentSerializer;

    /// <summary>
    /// 初始化 DefaultSensitiveDataMasker 实例。
    /// </summary>
    /// <param name="contentSerializer">HTTP 内容序列化器（可选）。未注入时使用 <see cref="HttpContentSerializerFactory.CreateDefault"/> 默认实现。</param>
    public DefaultSensitiveDataMasker(IHttpContentSerializer? contentSerializer = null)
    {
        _contentSerializer = contentSerializer ?? HttpContentSerializerFactory.CreateDefault();
    }

    /// <summary>
    /// 属性掩码信息缓存，使用类型作为键，避免重复反射开销。
    /// </summary>
    /// <remarks>
    /// 该缓存在应用程序生命周期内持续存在，使用弱引用的对象不会导致内存泄漏，
    /// 因为缓存的键是 Type 对象，而 Type 对象在应用程序域中是单例的。
    /// </remarks>
    private static readonly ConcurrentDictionary<Type, PropertyMaskInfo[]> s_propertyCache = new();

    private sealed class PropertyMaskInfo
    {
        public PropertyInfo Property { get; set; } = null!;
        public bool IsSensitive { get; set; }
        public SensitiveDataMaskMode MaskMode { get; set; }
        public int PrefixLength { get; set; }
        public int SuffixLength { get; set; }
        public bool IsComplexType { get; set; }
    }

    /// <summary>
    /// 获取或创建类型的属性掩码信息数组，使用缓存机制提高性能。
    /// </summary>
    /// <param name="type">要获取属性信息的类型。</param>
    /// <returns>该类型的属性掩码信息数组。</returns>
    /// <remarks>
    /// 首次访问某类型时反射分析并缓存，后续直接命中缓存。
    /// </remarks>
    private static PropertyMaskInfo[] GetOrCreatePropertyInfos(Type type)
    => s_propertyCache.GetOrAdd(type, BuildPropertyInfos);

    /// <summary>
    /// 反射构建指定类型的属性掩码信息（缓存未命中时调用）。
    /// </summary>
    /// <remarks>
    /// IL2070 压制说明：反射式脱敏仅在非 AOT 场景使用（AOT 场景应注入
    /// <see cref="AotSafeSensitiveDataMasker"/>），此处 <c>GetProperties</c> 的 DAM 无法在编译期满足，
    /// 属该类的设计前提。压制挂在本方法（而非 <see cref="MaskObject"/>），以匹配实际告警位置。
    /// </remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2070",
    Justification = "反射式脱敏仅在非 AOT 场景使用；AOT 场景请注入 AotSafeSensitiveDataMasker。此处 GetProperties 的 DAM 无法在编译期满足，属该类的设计前提。")]
#endif
    private static PropertyMaskInfo[] BuildPropertyInfos(Type type)
    {
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var infos = new List<PropertyMaskInfo>(properties.Length);

        foreach (var property in properties)
        {
            if (!property.CanRead)
                continue;

            var sensitiveAttr = property.GetCustomAttributesData()
            .FirstOrDefault(a => a.AttributeType.Name == SensitiveDataAttributeName);

            var isSensitive = sensitiveAttr != null && property.PropertyType == typeof(string);
            var isComplex = property.PropertyType != typeof(string) &&
            !property.PropertyType.IsPrimitive;

            infos.Add(new PropertyMaskInfo
            {
                Property = property,
                IsSensitive = isSensitive,
                MaskMode = isSensitive ? GetNamedArgument(sensitiveAttr!, "MaskMode", SensitiveDataMaskMode.Mask) : SensitiveDataMaskMode.Mask,
                PrefixLength = isSensitive ? GetNamedArgument(sensitiveAttr!, "PrefixLength", 2) : 2,
                SuffixLength = isSensitive ? GetNamedArgument(sensitiveAttr!, "SuffixLength", 2) : 2,
                IsComplexType = isComplex
            });
        }

        return infos.ToArray();
    }

    /// <summary>
    /// 对字符串值进行敏感数据掩码处理。
    /// </summary>
    /// <param name="value">需要进行掩码处理的原始字符串值。</param>
    /// <param name="mode">掩码模式，控制如何显示掩码后的数据。默认为 <see cref="SensitiveDataMaskMode.Mask"/>。</param>
    /// <param name="prefixLength">在掩码模式下，保留的前缀字符数量。默认为 2。</param>
    /// <param name="suffixLength">在掩码模式下，保留的后缀字符数量。默认为 2。</param>
    /// <returns>经过掩码处理后的字符串。如果输入为 null 或空字符串，则返回掩码常量。</returns>
    /// <remarks>
    /// Hide 返回固定掩码，Mask 保留指定长度的前后缀（长度不足时返回完整掩码），TypeOnly 返回类型与长度信息。
    /// </remarks>
    public string Mask(string value, SensitiveDataMaskMode mode = SensitiveDataMaskMode.Mask, int prefixLength = 2, int suffixLength = 2)
    {
        if (string.IsNullOrEmpty(value))
            return MaskString;

        switch (mode)
        {
            case SensitiveDataMaskMode.Hide:
                return MaskString;

            case SensitiveDataMaskMode.Mask:
                if (value.Length <= prefixLength + suffixLength)
                    return MaskString;

                var prefix = value.Substring(0, prefixLength);
                var suffix = value.Substring(value.Length - suffixLength);
                return $"{prefix}{MaskString}{suffix}";

            case SensitiveDataMaskMode.TypeOnly:
                return $"[String, Length={value.Length}]";

            default:
                return MaskString;
        }
    }

    /// <summary>
    /// 对对象进行敏感数据掩码处理，返回 JSON 格式的掩码后对象表示。
    /// </summary>
    /// <param name="obj">需要进行掩码处理的对象实例。</param>
    /// <returns>经过掩码处理后的对象 JSON 字符串表示。</returns>
    /// <remarks>
    /// 仅对标记 SensitiveData 的字符串属性掩码，其余属性原样输出；循环引用与超过最大深度的节点输出固定占位标记。
    /// Native AOT 下属性与特性元数据可能被裁剪导致漏脱敏，请改用 <see cref="AotSafeSensitiveDataMasker"/>。
    /// </remarks>
#if NET6_0_OR_GREATER
    [RequiresUnreferencedCode("脱敏使用反射遍历对象属性和特性，Native AOT 下属性/特性可能被裁剪导致漏脱敏。请改用编译期安全的 ISensitiveDataMasker 实现。")]
#endif
#if NET7_0_OR_GREATER
    [RequiresDynamicCode("脱敏使用反射遍历对象属性和特性，Native AOT 不支持。请改用编译期安全的 ISensitiveDataMasker 实现。")]
#endif
#if NET6_0_OR_GREATER
    // 接口刻意不标注 RUC/RDC（否则会迫使 AOT 安全的 AotSafeSensitiveDataMasker 也带标注，
    // 导致其调用方在 AOT 安全路径收到误导性告警）。本类作为显式非 AOT 的反射实现，
    // 因此出现"标注不匹配"告警，这里压制并注明理由。
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2046",
    Justification = "接口刻意不标注 RUC；本实现基于反射、已 [Obsolete] 且仅用于非 AOT 场景。AOT 场景请使用 AotSafeSensitiveDataMasker。")]
#endif
#if NET7_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AotAnalysis", "IL3051",
    Justification = "接口刻意不标注 RDC；本实现基于反射、已 [Obsolete] 且仅用于非 AOT 场景。AOT 场景请使用 AotSafeSensitiveDataMasker。")]
#endif
    public string MaskObject(object obj)
    {
        return MaskObjectInternal(obj, 0, new HashSet<object>(ReferenceEqualityComparer.Instance));
    }

    /// <summary>
    /// 内部递归方法，用于执行对象掩码处理。
    /// </summary>
    /// <param name="obj">当前要处理的对象。</param>
    /// <param name="depth">当前递归深度，用于防止无限递归。</param>
    /// <param name="visited">已访问对象集合，用于检测循环引用。</param>
    /// <returns>掩码处理后的对象 JSON 字符串表示。</returns>
    /// <remarks>
    /// null 输出 null 字面量，超过深度上限与循环引用分别输出固定占位标记，简单类型直接转字符串。
    /// </remarks>
    private string MaskObjectInternal(object obj, int depth, HashSet<object> visited)
    {
        if (obj == null)
            return "null";

        if (depth > MaxMaskDepth)
            return "[深度超限]";

        var type = obj.GetType();

        if (IsSimpleType(type))
        {
            return obj.ToString() ?? "null";
        }

        if (!visited.Add(obj))
            return "[循环引用]";

        try
        {
            var maskedObject = new Dictionary<string, object?>();
            var propertyInfos = GetOrCreatePropertyInfos(type);

            foreach (var info in propertyInfos)
            {
                object? value;
                try
                {
                    value = info.Property.GetValue(obj);
                }
                catch
                {
                    continue;
                }

                if (info.IsSensitive && value is string stringValue)
                {
                    maskedObject[info.Property.Name] = Mask(stringValue, info.MaskMode, info.PrefixLength, info.SuffixLength);
                }
                else if (value != null && info.IsComplexType)
                {
                    var maskedValue = MaskObjectInternal(value, depth + 1, visited);
                    maskedObject[info.Property.Name] = maskedValue;
                }
                else
                {
                    maskedObject[info.Property.Name] = value;
                }
            }

            return _contentSerializer.Serialize(maskedObject, s_jsonOptions);
        }
        finally
        {
            visited.Remove(obj);
        }
    }

    private static bool IsSimpleType(Type type)
    {
        if (type.IsPrimitive)
            return true;

        if (type.IsEnum)
            return true;

        return type == typeof(string)
        || type == typeof(decimal)
        || type == typeof(DateTime)
        || type == typeof(DateTimeOffset)
        || type == typeof(TimeSpan)
        || type == typeof(Guid)
        || type == typeof(Uri)
        || type == typeof(byte[])
        || type == typeof(Type);
    }

    /// <summary>
    /// 从自定义特性数据中获取命名参数值。
    /// </summary>
    /// <typeparam name="T">参数值的类型。</typeparam>
    /// <param name="attr">自定义特性数据。</param>
    /// <param name="name">参数名称。</param>
    /// <param name="defaultValue">默认值，当参数不存在或值为 null 时使用。</param>
    /// <returns>特性参数的值，如果不存在则返回默认值。</returns>
    private static T GetNamedArgument<T>(CustomAttributeData attr, string name, T defaultValue)
    {
        var arg = attr.NamedArguments.FirstOrDefault(a => a.MemberName == name);
        if (arg.TypedValue.Value != null)
        {
            return (T)arg.TypedValue.Value;
        }
        return defaultValue;
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceEqualityComparer Instance = new();

        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }
}
