// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mud.HttpUtils;

/// <summary>
/// 以驼峰字符串序列化枚举值。
/// </summary>
/// <typeparam name="TEnum">目标枚举类型。</typeparam>
/// <remarks>
/// 写入驼峰名称，读取时大小写不敏感并兼容原始名称；无法匹配时抛 <see cref="JsonException"/>。
/// 枚举类型由泛型参数在编译期确定，Native AOT 安全。
/// </remarks>
/// <example>
/// <code>
/// options.Converters.Add(new CamelCaseStringEnumConverter&lt;ErrorCode&gt;());
/// </code>
/// </example>
public sealed class CamelCaseStringEnumConverter<TEnum> : JsonConverter<TEnum>
 where TEnum : struct, Enum
{
    private static readonly string[] s_enumNames = Enum.GetNames(typeof(TEnum));

    /// <inheritdoc/>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
            $"期望字符串形式的枚举值 {typeof(TEnum).Name}，实际为 {reader.TokenType}。");
        }

        var value = reader.GetString();
        if (!string.IsNullOrEmpty(value))
        {
            // 1) 匹配原始名称；2) 匹配 camelCase 名称。均大小写不敏感。
            for (var i = 0; i < s_enumNames.Length; i++)
            {
                var name = s_enumNames[i];
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(JsonNamingPolicy.CamelCase.ConvertName(name), value, StringComparison.OrdinalIgnoreCase))
                {
                    return (TEnum)Enum.Parse(typeof(TEnum), name);
                }
            }
        }

        throw new JsonException($"无法将 JSON 值 '{value}' 转换为枚举类型 {typeof(TEnum).Name}。");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    => writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
}
