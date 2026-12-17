// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

namespace Mud.HttpUtils;

/// <summary>
/// 表示令牌归属键，由令牌类型、应用键与归属键三段组成。
/// </summary>
/// <remarks>
/// 请经命名工厂构造；作为管理器入参时仅 tokenType 与 appKey 参与一致性校验，不参与缓存键。default 值为未构造形态，不应参与比较或编码。
/// </remarks>
public readonly struct TokenScopeKey : IEquatable<TokenScopeKey>
{
    private readonly string _tokenType;
    private readonly string? _appKey;
    private readonly string? _scopeKey;

    private TokenScopeKey(string tokenType, string? appKey, string? scopeKey)
    {
        _tokenType = tokenType;
        _appKey = appKey;
        _scopeKey = scopeKey;
    }

    /// <summary>令牌类型标识（与 <c>IMudAppContext.GetTokenManager(tokenType)</c> 注册键同口径）。</summary>
    public string TokenType => _tokenType;

    /// <summary>应用归属键；<see cref="ForShared"/> 形态为 null（全租户共享，无应用段）。</summary>
    public string? AppKey => _appKey;

    /// <summary>
    /// 归属键（如企业微信 <c>authCorpId</c>）——不是 OAuth scope；
    /// 仅 <see cref="ForScope"/> 形态非 null。
    /// </summary>
    public string? ScopeKey => _scopeKey;

    /// <summary>
    /// 每应用一份归属：<c>tokenType + appKey</c>（无归属键段）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识（不可为 null / 空串）。</param>
    /// <param name="appKey">应用归属键（不可为 null / 空串）。</param>
    /// <exception cref="ArgumentNullException">段为 null。</exception>
    /// <exception cref="ArgumentException">段为空串。</exception>
    public static TokenScopeKey ForApp(string tokenType, string appKey)
    {
        return new TokenScopeKey(
            RequireSegment(tokenType, nameof(tokenType)),
            RequireSegment(appKey, nameof(appKey)),
            scopeKey: null);
    }

    /// <summary>
    /// 按归属键细分归属（如「一企一份」）：<c>tokenType + appKey + scopeKey</c>。
    /// </summary>
    /// <param name="tokenType">令牌类型标识（不可为 null / 空串）。</param>
    /// <param name="appKey">应用归属键（不可为 null / 空串）。</param>
    /// <param name="scopeKey">
    /// 归属键（如企业微信 <c>authCorpId</c>）——不是 OAuth scope（不可为 null / 空串）。
    /// </param>
    /// <exception cref="ArgumentNullException">段为 null。</exception>
    /// <exception cref="ArgumentException">段为空串。</exception>
    public static TokenScopeKey ForScope(string tokenType, string appKey, string scopeKey)
    {
        return new TokenScopeKey(
            RequireSegment(tokenType, nameof(tokenType)),
            RequireSegment(appKey, nameof(appKey)),
            RequireSegment(scopeKey, nameof(scopeKey)));
    }

    /// <summary>
    /// 全租户共享归属：<c>tokenType</c>（无应用段、无归属键段）。
    /// </summary>
    /// <param name="tokenType">令牌类型标识（不可为 null / 空串）。</param>
    /// <exception cref="ArgumentNullException">段为 null。</exception>
    /// <exception cref="ArgumentException">段为空串。</exception>
    public static TokenScopeKey ForShared(string tokenType)
    {
        return new TokenScopeKey(
            RequireSegment(tokenType, nameof(tokenType)),
            appKey: null,
            scopeKey: null);
    }

    /// <summary>
    /// 编码键形态：输出长度前缀三段式文本（<c>{len}:{tokenType}{len}:{appKey}{len}:{scopeKey}</c>，
    /// 编码委托 internal <c>CompositeKey</c>，对任一分段内容天然单射）。
    /// 仅供下游当字典键 / 分布式键用，不进 <see cref="TokenManagerBase"/> 缓存键。
    /// </summary>
    /// <returns>长度前缀编码后的三段式归属键文本。</returns>
    public string ToCompositeKey()
    {
        return CompositeKey.Combine(_tokenType, _appKey, _scopeKey);
    }

    /// <summary>与 <see cref="ToCompositeKey"/> 同值（长度前缀三段式文本）。</summary>
    /// <returns>长度前缀编码后的三段式归属键文本。</returns>
    public override string ToString()
    {
        return ToCompositeKey();
    }

    /// <summary>
    /// 以分隔符拼接三段生成可读归属键，缺段自动省略。
    /// </summary>
    /// <remarks>
    /// 适合分布式存储键；段内容含分隔符时不可逆，故直接抛异常。进程内字典键请用 <see cref="ToCompositeKey"/>。
    /// </remarks>
    /// <param name="separator">段分隔符，默认冒号。</param>
    /// <returns>分隔符编码后的归属键文本。</returns>
    /// <exception cref="ArgumentException">分隔符为空字符。</exception>
    /// <exception cref="InvalidOperationException">任一非空段包含分隔符。</exception>
    public string ToDelimitedKey(char separator = ':')
    {
        if (separator == '\0')
            throw new ArgumentException("分隔符不得为空字符。", nameof(separator));

        if (_tokenType.Contains(separator))
            throw new InvalidOperationException($"TokenType 段包含分隔符 '{separator}'，分隔符编码不可逆（fail-fast）：{_tokenType}");
        if (_appKey != null && _appKey.Contains(separator))
            throw new InvalidOperationException($"AppKey 段包含分隔符 '{separator}'，分隔符编码不可逆（fail-fast）：{_appKey}");
        if (_scopeKey != null && _scopeKey.Contains(separator))
            throw new InvalidOperationException($"ScopeKey 段包含分隔符 '{separator}'，分隔符编码不可逆（fail-fast）：{_scopeKey}");

        if (_scopeKey != null)
            return string.Concat(_tokenType, separator, _appKey, separator, _scopeKey);
        if (_appKey != null)
            return string.Concat(_tokenType, separator, _appKey);
        return _tokenType;
    }

    /// <summary>
    /// <see cref="ToDelimitedKey"/> 的反向解析（按段数裁断归属形态：3 段 = <see cref="ForScope"/>、
    /// 2 段 = <see cref="ForApp"/>、1 段 = <see cref="ForShared"/>）。
    /// </summary>
    /// <remarks>解析失败（null/空串/空段/超过 3 段）返回 <c>false</c>，不抛异常。</remarks>
    /// <param name="value">分隔符编码键文本。</param>
    /// <param name="separator">段分隔符（须与编码时一致）。</param>
    /// <param name="result">解析成功时为归属键；失败时为 <c>default</c>。</param>
    /// <returns>解析成功返回 <c>true</c>。</returns>
    public static bool TryParseDelimited(string? value, char separator, out TokenScopeKey result)
    {
        result = default;

        if (string.IsNullOrEmpty(value) || separator == '\0')
            return false;

        var segments = value.Split(separator);
        if (segments.Length == 0 || segments.Length > 3)
            return false;

        foreach (var segment in segments)
        {
            if (segment.Length == 0)
                return false;   // 空段无归属语义（与 RequireSegment 同口径）
        }

        if (segments.Length == 1)
        {
            result = ForShared(segments[0]);
            return true;
        }

        if (segments.Length == 2)
        {
            result = ForApp(segments[0], segments[1]);
            return true;
        }

        result = ForScope(segments[0], segments[1], segments[2]);
        return true;
    }

    /// <summary>
    /// 定位符形态内部映射：按段投影到既有 <c>string[] scopes</c> 路径的路由入参——
    /// <c>ForScope</c> → <c>[scopeKey]</c>；<c>ForApp</c> / <c>ForShared</c> → null（"default"）。
    /// tokenType / appKey 段不参与此映射（绝不进缓存键）。
    /// </summary>
    internal string[]? ToScopes()
    {
        return _scopeKey == null ? null : new[] { _scopeKey };
    }

    /// <summary>值相等性（三段均按序数比较）。</summary>
    /// <param name="other">比较对象。</param>
    /// <returns>三段全部相等时为 true。</returns>
    public bool Equals(TokenScopeKey other)
    {
        return string.Equals(_tokenType, other._tokenType, StringComparison.Ordinal)
            && string.Equals(_appKey, other._appKey, StringComparison.Ordinal)
            && string.Equals(_scopeKey, other._scopeKey, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is TokenScopeKey other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = _tokenType == null ? 0 : StringComparer.Ordinal.GetHashCode(_tokenType);
            hash = (hash * 397) ^ (_appKey == null ? 0 : StringComparer.Ordinal.GetHashCode(_appKey));
            hash = (hash * 397) ^ (_scopeKey == null ? 0 : StringComparer.Ordinal.GetHashCode(_scopeKey));
            return hash;
        }
    }

    /// <summary>相等运算符。</summary>
    /// <param name="left">左操作数。</param>
    /// <param name="right">右操作数。</param>
    /// <returns>三段全部相等时为 true。</returns>
    public static bool operator ==(TokenScopeKey left, TokenScopeKey right) => left.Equals(right);

    /// <summary>不等运算符。</summary>
    /// <param name="left">左操作数。</param>
    /// <param name="right">右操作数。</param>
    /// <returns>任一段不等时为 true。</returns>
    public static bool operator !=(TokenScopeKey left, TokenScopeKey right) => !left.Equals(right);

    /// <summary>段合法性守卫：null / 空串无归属语义，构造期拒绝（fail-fast）。</summary>
    private static string RequireSegment(string? value, string paramName)
    {
        if (value == null)
            throw new ArgumentNullException(paramName);
        if (value.Length == 0)
            throw new ArgumentException("TokenScopeKey 的归属段不可为空串。", paramName);
        return value;
    }
}
