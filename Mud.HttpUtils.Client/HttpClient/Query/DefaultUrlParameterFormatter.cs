// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026 
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任。
// -----------------------------------------------------------------------

using System;
using System.Globalization;
using System.Reflection;

namespace Mud.HttpUtils;

/// <summary>提供默认的查询参数格式化。</summary>
/// <remarks>
/// 支持枚举的 EnumMember 特性取值与 IFormattable 格式串，数值与日期统一按不变区域性格式化。
/// 依赖运行时反射，不具备 AOT 与裁剪安全性；AOT 场景请自定义实现，或在接口参数上使用查询参数格式化特性。
/// </remarks>
public class DefaultUrlParameterFormatter : IUrlParameterFormatter
{
    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Uses reflection for enum [EnumMember] and [Query] attribute lookup. Not AOT-compatible.")]
#endif
#if NET7_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Uses reflection for enum [EnumMember] and [Query] attribute lookup. Not AOT-compatible.")]
#endif
    public string? Format(object? value, ICustomAttributeProvider? attributeProvider, Type type)
    {
        if (value is null) return null;

        // 枚举支持 [EnumMember] 特性（反射——AOT 不兼容，已标注）
        if (type.IsEnum)
        {
            var enumMemberAttr = type.GetField(value.ToString()!)
            ?.GetCustomAttribute<System.Runtime.Serialization.EnumMemberAttribute>();
            if (enumMemberAttr?.Value is not null) return enumMemberAttr.Value;
        }

        // IFormattable 支持 format string（通过反射读取特性上的 Format 属性，避免项目间依赖）
        if (value is IFormattable formattable)
        {
            if (attributeProvider is ParameterInfo paramInfo)
            {
                var format = TryGetQueryFormat(paramInfo);
                if (format is not null)
                    return formattable.ToString(format, CultureInfo.InvariantCulture);
            }

            // 无显式 format 时同样固定 InvariantCulture，
            // 避免 DateTime/decimal 等按 CurrentCulture 生成区域敏感串（如 ar-SA 的历法/小数分隔符分叉）。
            return formattable.ToString(null, CultureInfo.InvariantCulture);
        }

        return value.ToString();
    }

    /// <summary>读取参数特性上的格式串。</summary>
    /// <remarks>与 <see cref="Format"/> 同属反射路径，不具备 AOT 安全性。</remarks>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075",
    Justification = "仅由已标注 RUC/RDC 的 Format 调用的非 AOT 反射路径；GetType() 结果无法声明 DAM。")]
#endif
    private static string? TryGetQueryFormat(ParameterInfo paramInfo)
    {
        foreach (var attr in paramInfo.GetCustomAttributes(inherit: false))
        {
            var formatProp = attr.GetType().GetProperty("Format", BindingFlags.Public | BindingFlags.Instance);
            if (formatProp?.GetValue(attr) is string format && !string.IsNullOrEmpty(format))
                return format;
        }
        return null;
    }
}

/// <summary>
/// CamelCase 键格式化器（PascalCase/snake_case/kebab-case → camelCase）。
/// </summary>
public class CamelCaseUrlParameterKeyFormatter : IUrlParameterKeyFormatter
{
    /// <inheritdoc/>
    public string Format(string key)
    {
        if (string.IsNullOrEmpty(key)) return key;

        // 若包含分隔符（_ 或 -），先拆分再以 camelCase 重组
        if (key.Contains('_') || key.Contains('-'))
        {
            var parts = key.Split(['_', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return key;
            var sb = new System.Text.StringBuilder(key.Length);
            sb.Append(parts[0].ToLowerInvariant());
            for (int i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length > 0)
                {
                    sb.Append(char.ToUpperInvariant(parts[i][0]));
                    sb.Append(parts[i].Substring(1).ToLowerInvariant());
                }
            }
            return sb.ToString();
        }

        // 无分隔符：仅首字母小写（PascalCase → camelCase）
        if (char.IsLower(key[0])) return key;
        if (key.Length == 1) return char.ToLowerInvariant(key[0]).ToString();
        return char.ToLowerInvariant(key[0]) + key.Substring(1);
    }
}

/// <summary>
/// SnakeCase 键格式化器（PascalCase → snake_case）。
/// </summary>
public class SnakeCaseUrlParameterKeyFormatter : IUrlParameterKeyFormatter
{
    /// <inheritdoc/>
    public string Format(string key)
    {
        if (string.IsNullOrEmpty(key)) return key;
        var sb = new System.Text.StringBuilder(key.Length * 2);
        for (int i = 0; i < key.Length; i++)
        {
            if (i > 0 && char.IsUpper(key[i]))
                sb.Append('_');
            sb.Append(char.ToLowerInvariant(key[i]));
        }
        return sb.ToString();
    }
}
