// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026   
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
//  不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷与责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Mud.HttpUtils;

/// <summary>
/// scope 缓存键构建的单一实现（Single Source of Truth）。
/// </summary>
/// <remarks>
/// 规范化规则：先按序数去重、再按序数排序、逐元素转义，最后以 U+001F 连接；null 或空数组归一为 "default" 键。
/// 分隔符为不可见 U+001F，元素内出现的 U+001F 与 U+001E 做可逆转义，避免元素内含分隔符时键碰撞（碰撞会令语义不同的作用域共享缓存条目与同一把锁，构成越权面）。
/// 规范化结果按内容哈希记忆化，上限与 MaxScopeCacheSize 联动、超出清空重建；用户复合键亦委托本实现，保证两套键语义一致。
/// </remarks>
internal static class ScopeKeyBuilder
{
    /// <summary>空 / null scope 集合的规范化键。</summary>
    internal const string DefaultKey = "default";

    /// <summary>scope 元素之间的分隔符（Unit Separator，不可见控制字符）。</summary>
    internal const char ScopeSeparator = '\u001F';

    /// <summary>转义前缀（Record Separator），在元素内出现 U+001F / U+001E 时使用。</summary>
    private const char Escape = '\u001E';

    /// <summary>元素内 U+001E 的转义形式。</summary>
    private const string EscapedEscape = "\u001E\u001E";

    /// <summary>元素内 U+001F 的转义形式。</summary>
    private const string EscapedSeparator = "\u001E\u001F";

    /// <summary>记忆化缓存上限（与 TokenManagerBase.MaxScopeCacheSize 对齐）。</summary>
    private const int MemoCacheLimit = 1024;

    /// <summary>scope 数组 → 规范化键的记忆化缓存。键为内容哈希，值为规范化字符串。</summary>
    private static readonly ConcurrentDictionary<string, string> s_memoCache = new();

    /// <summary>
    /// 对单个 scope 元素做可逆转义，保证「转义 → 拼接」是单射：
    /// 转义后拼接的解析结果唯一，不会因元素内含分隔符而产生歧义。
    /// </summary>
    private static string EscapeElement(string value)
    {
        // 先转义转义符本身（否则 U+001E 会被二次解释），再转义分隔符。
        if (value.AsSpan().IndexOfAny(Escape, ScopeSeparator) < 0)
            return value;   // 绝大多数 scope 不含控制字符：零分配快路径

        // 注：string.Replace(string, string, StringComparison) 在 netstandard2.0 不可用；
        // string 重载本身即为序数（ordinal）比较，语义一致。
        return value
            .Replace(Escape.ToString(), EscapedEscape)
            .Replace(ScopeSeparator.ToString(), EscapedSeparator);
    }

    /// <summary>构建廉价的缓存键（长度 + 内容拼接），保证等价数组产生同一键。</summary>
    private static string BuildMemoKey(string[] sorted)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append(sorted.Length).Append(':');
        for (var i = 0; i < sorted.Length; i++)
        {
            if (i > 0)
                builder.Append(ScopeSeparator);
            builder.Append(EscapeElement(sorted[i]));
        }
        return builder.ToString();
    }


    /// <summary>
    /// 构建 scope 缓存键：Distinct(Ordinal) → OrderBy(Ordinal) → 转义 → Join(US)；null / 空数组 → "default"。
    /// 结果记忆化，等价 scope 数组复用同一 string 实例。
    /// BuildMemoKey 与值工厂共享一次 Distinct/OrderBy，消除命中路径的重复分配；
    /// Clear 改为按容量触发的批量淘汰（仅当超限时执行，且用 TryAdd 原子性保证）。
    /// </summary>
    internal static string Build(string[]? scopes)
    {
        if (scopes == null || scopes.Length == 0)
            return DefaultKey;

        // 只做一次 Distinct/OrderBy，复用排序结果构建 memoKey 和值（memoKey 使用可逆转义）
        var sorted = scopes.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        var memoKey = BuildMemoKey(sorted);

        // 无界保护：超限时清空重建（廉价清空，不逐条枚举）
        // 用 Count 检查移到 GetOrAdd 外面，避免命中路径的额外 volatile read
        if (s_memoCache.Count >= MemoCacheLimit)
            s_memoCache.Clear();

        return s_memoCache.GetOrAdd(memoKey, _ =>
        {
            var builder = new System.Text.StringBuilder();
            for (var i = 0; i < sorted.Length; i++)
            {
                if (i > 0)
                    builder.Append(ScopeSeparator);
                builder.Append(EscapeElement(sorted[i]));
            }
            return builder.ToString();
        });
    }
}
