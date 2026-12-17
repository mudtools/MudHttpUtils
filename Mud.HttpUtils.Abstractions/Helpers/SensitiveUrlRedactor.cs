// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯用户合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.Helpers;

/// <summary>
/// 掩码 URL 中的凭据。
/// </summary>
/// <remarks>
/// 剥离 <c>scheme://user:pass@host</c> 形式的 userinfo，并掩码 query 中命中敏感词表的参数值，保留键名与其余 URL 结构。
/// 无 query 与 userinfo 的 URL 原样返回，未命中词表的参数保留原值。
/// 全局开关为 <see cref="MudHttpObservabilityOptions.RedactUrlInTelemetry"/>，关闭时仍掩码已显式登记的键。
/// </remarks>
internal static class SensitiveUrlRedactor
{
    private const string Mask = "***REDACTED***";

    /// <summary>
    /// 敏感字段名单，URL query 脱敏与消息体脱敏共用。
    /// </summary>
    /// <remarks>只读使用，任何代码不得修改本集合。</remarks>
    internal static readonly HashSet<string> SensitiveFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "app_access_token", "appAccessToken", "token", "password", "secret",
        "access_token", "refresh_token", "auth_token", "session_token",
        "api_key", "apiKey", "private_key", "privateKey",
        "phone", "mobile", "tel", "telephone",
        "email", "mail",
        "id_card", "idcard", "id_number", "idNumber",
        "card_no", "card_number", "bank_card", "bankCard",
        "real_name", "realName",
        "住址",
        "passport", "driver_license",
        // URL query 中常见的敏感键（与消息体脱敏共用本词表）
        "authorization", "client_secret", "signature", "sig",
        // 易漏的凭据类键名
        "pwd", "credential", "sessionid", "session_id", "bearer", "sign", "auth",
        // code / nonce / address 过于宽泛（亦常为业务编码或网络地址），只收具体变体：
        "auth_code", "authorization_code", "verify_code", "sms_code", "captcha", "otp",
        "home_address", "detail_address", "billing_address", "shipping_address",
        // 企业微信把凭据放在 query，其参数名既非通用变体也不含后缀，必须显式列出，
        // 否则会随异常、日志与遥测 URL 明文外泄；本组同样供消息体与异常字段脱敏复用。
        "corpsecret", "suite_access_token", "provider_access_token",
        "suite_secret", "provider_secret", "permanent_code", "suite_ticket"
    };

    /// <summary>
    /// 进程级的额外敏感键登记表。
    /// </summary>
    /// <remarks>
    /// 登记的键无论遥测 URL 脱敏开关为何都强制掩码，用于词表未覆盖的自定义凭据参数名。
    /// 写入经锁保护，重复登记幂等。
    /// </remarks>
    private static readonly HashSet<string> ExtraSensitiveKeys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 登记一个进程级敏感键。
    /// </summary>
    /// <param name="key">参数名或字段名，大小写不敏感；空值忽略。</param>
    public static void RegisterExtraSensitiveKey(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return;

        lock (ExtraSensitiveKeys)
        {
            ExtraSensitiveKeys.Add(key);
        }
    }

    /// <summary>
    /// 脱敏 URL：剥离 userinfo 并掩码词表内的 query 参数值。
    /// </summary>
    /// <param name="url">原始 URL，可为 <c>null</c>。</param>
    /// <returns>脱敏后的 URL；无 query 与 userinfo 或未命中敏感键时与输入一致。</returns>
    public static string Redact(string? url) => Redact(url, null);

    /// <summary>
    /// 脱敏 URL，并额外掩码调用点指定的敏感键。
    /// </summary>
    /// <param name="url">原始 URL；为 <c>null</c> 或空时返回空字符串。</param>
    /// <param name="extraKeys">本次调用强制掩码的参数名集合，可为 <c>null</c>；与进程级登记键同样不受脱敏开关约束。</param>
    /// <returns>脱敏后的 URL。</returns>
    public static string Redact(string? url, IReadOnlyCollection<string>? extraKeys)
    {
        if (url is null || url.Length == 0)
            return string.Empty;

        // M1-#5.3：运维开关。关闭时保留完整 URL（仅供已自行治理日志下游的排障场景）。
        // 不影响 URL 安全校验（始终用原始 URL）。
        var globalRedaction = MudHttpObservabilityOptions.RedactUrlInTelemetry;
        var hasMandatoryKeys = ExtraSensitiveKeys.Count > 0 || extraKeys is { Count: > 0 };

        // 全局关闭且无强制登记键 ⇒ 与历史行为逐字节一致。
        if (!globalRedaction && !hasMandatoryKeys)
            return url;

        // userinfo 剥离仍只随全局开关生效（保持该开关的既有语义边界）。
        if (globalRedaction)
            url = RedactUserInfo(url);

        var qIndex = url.IndexOf('?');
        if (qIndex < 0 || qIndex == url.Length - 1)
            return url;                    // 无 query，无需处理

        var basePart = url.Substring(0, qIndex + 1);
        var query = url.Substring(qIndex + 1);

        // 按 & 切分（key=value 或裸 key），key 命中敏感词表则掩码 value
        var redacted = string.Join("&", query.Split('&').Select(pair => RedactOne(pair, extraKeys, globalRedaction)));
        return basePart + redacted;
    }

    /// <summary>
    /// 按请求上下文脱敏 URL。
    /// </summary>
    /// <remarks>从请求的 <see cref="TokenRecoveryContext"/> 取 Query 注入模式的参数名作为强制掩码键，不产生进程级登记。</remarks>
    /// <param name="request">当前请求。</param>
    /// <param name="url">待脱敏 URL。</param>
    /// <returns>脱敏后的 URL。</returns>
    internal static string RedactForRequest(HttpRequestMessage request, string? url)
    {
        var keys = CollectRequestSensitiveKeys(request);
        return Redact(url, keys);
    }

    /// <summary>
    /// 收集请求级的强制掩码键。
    /// </summary>
    private static List<string>? CollectRequestSensitiveKeys(HttpRequestMessage request)
    {
        var context = TokenRecoveryContext.FromRequest(request);
        if (context is not { InjectionMode: TokenInjectionMode.Query } ||
            string.IsNullOrEmpty(context.QueryParameterName))
        {
            return null;
        }

        return new List<string>(1) { context.QueryParameterName! };
    }

    /// <summary>
    /// 判断键是否为强制掩码项（进程级登记键 或 请求级登记键）。
    /// </summary>
    private static bool IsMandatorySensitiveKey(string key, IReadOnlyCollection<string>? extraKeys)
    {
        lock (ExtraSensitiveKeys)
        {
            if (ExtraSensitiveKeys.Contains(key))
                return true;
        }

        if (extraKeys is { Count: > 0 })
        {
            foreach (var candidate in extraKeys)
            {
                if (!string.IsNullOrEmpty(candidate) &&
                    string.Equals(key, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 剥离 URL 中的 userinfo（<c>scheme://user:pass@host</c> → <c>scheme://***@host</c>）。
    /// 仅处理 scheme 之后、首个 path/query/fragment 分隔符之前的 authority 段，避免误伤 path 中的 '@'。
    /// </summary>
    private static string RedactUserInfo(string url)
    {
        var schemeIndex = url.IndexOf("://", StringComparison.Ordinal);
        if (schemeIndex < 0)
            return url;

        var authorityStart = schemeIndex + 3;
        if (authorityStart >= url.Length)
            return url;

        // authority 段终止于首个 '/'、'?' 或 '#'
        var authorityEnd = url.Length;
        for (var i = authorityStart; i < url.Length; i++)
        {
            var c = url[i];
            if (c == '/' || c == '?' || c == '#')
            {
                authorityEnd = i;
                break;
            }
        }

        var userInfoEnd = url.IndexOf('@', authorityStart);
        if (userInfoEnd < 0 || userInfoEnd >= authorityEnd)
            return url;                    // authority 段内无 userinfo

        return url.Substring(0, authorityStart) + "***@" + url.Substring(userInfoEnd + 1);
    }

    private static string RedactOne(string pair, IReadOnlyCollection<string>? extraKeys, bool globalRedaction)
    {
        if (pair.Length == 0)
            return pair;

        var eqIndex = pair.IndexOf('=');
        if (eqIndex < 0)
            return pair;                  // 裸 key 无值

        var key = pair.Substring(0, eqIndex);
        var value = pair.Substring(eqIndex + 1);

        // 值为空或已掩码的参数直接返回
        if (value.Length == 0 || value == Mask)
            return pair;

        // 强制掩码项（进程级 / 请求级登记键）不受全局开关约束。
        if (IsMandatorySensitiveKey(key, extraKeys))
            return key + "=" + Mask;

        if (!globalRedaction)
            return pair;                   // 全局脱敏关闭：词表外参数保留原文

        if (!IsSensitiveKey(key))
            return pair;                   // 非敏感键，保留原文（排障可用性）

        return key + "=" + Mask;
    }

    private static bool IsSensitiveKey(string key)
    {
        foreach (var field in SensitiveFieldNames)
        {
            if (string.Equals(key, field, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}