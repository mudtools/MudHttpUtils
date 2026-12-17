// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils.HttpInvoke.Implementation;

using Mud.HttpUtils.HttpInvoke.Context;

internal static class TokenMethodHelper
{
    public static bool ShouldGenerateTokenMethods(GeneratorContext context)
    {
        return !context.HasHttpClient && context.HasTokenManager;
    }

    /// <summary>
    /// 解析令牌请求头名称。
    /// </summary>
    /// <param name="methodInfo">方法分析结果。</param>
    /// <returns>令牌头名；无法解析时返回 null，由调用方回退 Authorization。</returns>
    /// <remarks>
    /// <para>
    /// 仅 Header 与 ApiKey 模式消费 Name（Query、Cookie、Path 模式中 Name 另有语义），
    /// 取值按方法级优先于接口级，接口级 Header 特性作为回退来源。令牌注入与参数绑定必须共用本方法，
    /// 否则两处口径漂移会让服务端取不到令牌。
    /// </para>
    /// </remarks>
    public static string? GetTokenHeaderName(MethodAnalysisResult methodInfo)
    {
        var mode = methodInfo.EffectiveTokenInjectionMode;
        var tokenName = methodInfo.EffectiveTokenName;
        if ((mode == HttpClientGeneratorConstants.TokenInjectionModeHeader ||
             mode == HttpClientGeneratorConstants.TokenInjectionModeApiKey) &&
            !string.IsNullOrEmpty(tokenName))
        {
            return tokenName;
        }

        var headerAttr = methodInfo.InterfaceAttributes?
            .FirstOrDefault(attr => attr.StartsWith("Header:", StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(headerAttr))
            return headerAttr!.Substring("Header:".Length);

        return null;
    }

    public static void GenerateTokenManagerKeyFieldAndMethod(StringBuilder codeBuilder, GeneratorContext context)
    {
        if (!ShouldGenerateTokenMethods(context))
            return;

        var tokenManagerKey = !string.IsNullOrEmpty(context.Configuration.TokenManagerKey)
            ? context.Configuration.TokenManagerKey
            : !string.IsNullOrEmpty(context.Configuration.TokenType)
                ? context.Configuration.TokenType
                : TokenHelper.GetDefaultTokenType();

        // 从 TokenType 自动推断 TokenManagerKey 是正常且推荐的行为，无需发出 #warning。
        // TokenManagerKey 仅在需要将多个不同 TokenType 映射到同一令牌管理器时才需显式指定。

        codeBuilder.AppendLine("        /// <summary>");
        codeBuilder.AppendLine("        /// 令牌管理器查找键。保留供子类覆盖使用。");
        codeBuilder.AppendLine("        /// 新代码应使用 GetTokenAsync(tokenManagerKey, ...) 方法指定查找键。");
        codeBuilder.AppendLine("        /// </summary>");
        codeBuilder.AppendLine($"        private readonly string _tokenManagerKey = \"{StringEscapeHelper.EscapeString(tokenManagerKey)}\";");
        codeBuilder.AppendLine();

        // 基类有 TokenManager 时使用 override，否则使用 virtual
        string accessibility;
        if (context.HasInheritedFrom && context.Configuration.BaseHasTokenManager)
            accessibility = "override";
        else
            accessibility = "virtual";

        codeBuilder.AppendLine("        /// <summary>");
        codeBuilder.AppendLine("        /// 获取用于远程API访问的Token令牌管理器查找键。");
        codeBuilder.AppendLine("        /// 保留供子类覆盖使用。新代码应使用 GetTokenAsync(tokenManagerKey, ...) 方法指定查找键。");
        codeBuilder.AppendLine("        /// </summary>");
        codeBuilder.AppendLine("        /// <returns>返回Token令牌管理器查找键。</returns>");
        codeBuilder.AppendLine($"        protected {accessibility} string GetTokenManagerKey() => _tokenManagerKey;");
        codeBuilder.AppendLine();
    }

    /// <summary>
    /// 判断方法是否需要 UserId。
    /// 优先使用方法级 RequiresUserId，其次使用接口级 RequiresUserId，
    /// 最后根据 IsUserAccessToken 自动推断。
    /// </summary>
    public static bool MethodRequiresUserId(GeneratorContext context, MethodAnalysisResult methodInfo)
    {
        if (methodInfo.MethodRequiresUserId.HasValue)
            return methodInfo.MethodRequiresUserId.Value;

        if (context.Configuration.RequiresUserId.HasValue)
            return context.Configuration.RequiresUserId.Value;

        return context.Configuration.IsUserAccessToken;
    }

    /// <summary>
    /// 获取方法的 TokenManagerKey。
    /// 优先使用方法级 TokenManagerKey，其次使用接口级 TokenManagerKey，
    /// 最后使用 TokenType。
    /// </summary>
    public static string GetMethodTokenManagerKey(GeneratorContext context, MethodAnalysisResult methodInfo)
    {
        if (!string.IsNullOrEmpty(methodInfo.MethodTokenManagerKey))
            return methodInfo.MethodTokenManagerKey!;

        if (!string.IsNullOrEmpty(context.Configuration.TokenManagerKey))
            return context.Configuration.TokenManagerKey!;

        return !string.IsNullOrEmpty(context.Configuration.TokenType)
            ? context.Configuration.TokenType!
            : TokenHelper.GetDefaultTokenType();
    }
}
