// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mud.HttpUtils;

/// <summary>按敏感字段掩码异常中的请求与响应正文。</summary>
/// <remarks>
/// 掩码 <see cref="ApiException.Content"/> 与 <see cref="ApiException.RequestContent"/> 中命中词表的字段值，
/// 支持 JSON 与 form 两种形态，其余形态原样返回，不截断正文。
/// 容器以 TryAdd 注册，宿主先注册的实现优先。
/// </remarks>
public sealed class DefaultSensitiveFieldExceptionRedactor : IExceptionRedactor
{
    /// <summary>掩码后的占位符（与 URL query 脱敏同文案，便于日志检索对齐）。</summary>
    private const string Mask = "***REDACTED***";

    /// <inheritdoc />
    public void Redact(ApiException exception)
    {
        if (exception is null)
            return;

        exception.RequestContent = RedactBody(exception.RequestContent);
        exception.Content = RedactBody(exception.Content);
    }

    /// <summary>按正文形态掩码敏感字段。</summary>
    /// <param name="body">正文，可为 null 或空。</param>
    /// <returns>掩码后的正文；非 JSON / form 形态时与输入一致。</returns>
    /// <remarks>JSON 对象与数组按属性名匹配，键值对按字段名匹配；解析失败时原样返回。</remarks>
    internal static string? RedactBody(string? body)
    {
        if (string.IsNullOrEmpty(body))
            return body;

        var trimmed = body!.TrimStart();
        if (trimmed.Length == 0)
            return body;

        if (trimmed[0] == '{' || trimmed[0] == '[')
        {
            try
            {
                var node = JsonNode.Parse(body, new JsonNodeOptions { PropertyNameCaseInsensitive = true });
                return node is null ? body : (RedactJsonNode(node, 0)?.ToJsonString() ?? body);
            }
            catch (JsonException)
            {
                return body; // 形态像 JSON 但解析失败：保持原样，不做启发式改写
            }
        }

        return RedactForm(body);
    }

    private static JsonNode? RedactJsonNode(JsonNode? node, int depth)
    {
        // 与 MessageSanitizer 同口径的深度护栏：畸形深嵌套输入不得导致栈溢出。
        if (node == null || depth > 32)
            return "***";

        switch (node)
        {
            case JsonObject obj:
                var redactedObj = new JsonObject();
                foreach (var property in obj)
                {
                    redactedObj[property.Key] = IsSensitiveField(property.Key)
                    ? Mask
                    : RedactJsonNode(property.Value, depth + 1);
                }
                return redactedObj;

            case JsonArray arr:
                var redactedArr = new JsonArray();
                foreach (var item in arr)
                {
                    redactedArr.Add(RedactJsonNode(item, depth + 1));
                }
                return redactedArr;

            default:
                return node.DeepClone();
        }
    }

    /// <summary>掩码 form 形态正文中的敏感字段值。</summary>
    /// <remarks>仅处理含 '=' 的键值对正文，其他内容原样返回。</remarks>
    private static string RedactForm(string body)
    {
        // 无分隔且无 '=' ⇒ 不可能是 form（如纯文本 "unauthorized"），零改写返回。
        if (body.IndexOf('=') < 0)
            return body;

        var parts = body.Split('&');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue; // 裸键或空键：无值可掩码

            var key = part.Substring(0, eq);
            if (!IsSensitiveField(Uri.UnescapeDataString(key)))
                continue;

            parts[i] = key + "=" + Mask;
        }

        return string.Join("&", parts);
    }

    private static bool IsSensitiveField(string fieldName)
    => Helpers.SensitiveUrlRedactor.SensitiveFieldNames.Contains(fieldName);
}
