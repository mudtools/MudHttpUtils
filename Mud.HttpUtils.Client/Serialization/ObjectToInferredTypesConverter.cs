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
/// 将 JSON 字面量推断为 CLR 类型。
/// </summary>
/// <remarks>
/// 服务于 ProblemDetails.Extensions 的 object 值：字符串读为 string、数字读为 decimal、
/// 布尔读为 bool、null 保持 null，其余保留为 <see cref="JsonElement"/>。不使用反射，Native AOT 安全。
/// </remarks>
internal sealed class ObjectToInferredTypesConverter : JsonConverter<object?>
{
    /// <inheritdoc/>
    public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => reader.GetDecimal(),
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Null => null,
            _ => JsonDocument.ParseValue(ref reader).RootElement.Clone()
        };
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 与 <see cref="Read"/> 的产出严格对称，额外接受 double/float/int/long 等数值类型。
    /// 全程使用 <see cref="Utf8JsonWriter"/> 原生 API，无需反射或动态代码。
    /// </remarks>
    public override void Write(Utf8JsonWriter writer, object? value, JsonSerializerOptions options)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case decimal d:
                writer.WriteNumberValue(d);
                break;
            case double dbl:
                writer.WriteNumberValue(dbl);
                break;
            case float f:
                writer.WriteNumberValue(f);
                break;
            case int i:
                writer.WriteNumberValue(i);
                break;
            case long l:
                writer.WriteNumberValue(l);
                break;
            case JsonElement je:
                je.WriteTo(writer);
                break;
            default:
                // 不引入反射（AOT 安全）；未知类型退化为类型占位而非 ToString 全文，
                // 防止对象内部状态经 ProblemDetails.Extensions 旁路输出（可能绕过脱敏管线）。
                writer.WriteStringValue($"[unserializable:{value.GetType().Name}]");
                break;
        }
    }
}
