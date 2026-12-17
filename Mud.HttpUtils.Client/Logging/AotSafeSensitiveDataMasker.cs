// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目开发而产生的一切法律纠纷和责任，我们不承担任何责任！
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Mud.HttpUtils;

/// <summary>
/// 提供 AOT 安全的对象脱敏（预注册规则字典）。
/// </summary>
/// <remarks>
/// 无运行时反射：对象脱敏只走 <see cref="Register{T}"/> 注册的规则；未注册类型输出不含量值的类型占位串（fail-safe）并发出一次性告警。
/// 字符串脱敏行为与 <see cref="DefaultSensitiveDataMasker.Mask"/> 一致；实例线程安全。
/// </remarks>
/// <example>
/// <code>
/// masker.Register&lt;UserDto&gt;(obj => {
/// var node = JsonSerializer.SerializeToNode((UserDto)obj, AppJsonContext.Default.UserDto)!.AsObject();
/// node["email"] = masker.Mask(((UserDto)obj).Email);
/// return node.ToJsonString();
/// });
/// </code>
/// </example>
public class AotSafeSensitiveDataMasker : ISensitiveDataMasker
{
    /// <summary>掩码字符串常量，用于替换敏感数据。</summary>
    private const string MaskString = "***";

    private readonly ConcurrentDictionary<Type, Func<object, string>> _maskers = new();
    // 未注册类型的一次性告警去重表
    private readonly ConcurrentDictionary<Type, byte> _unregisteredWarned = new();
    private readonly ILogger? _logger;
    // 基类注册兜底开关（默认关闭，保持精确匹配契约）
    private readonly bool _enableBaseTypeFallback;

    /// <summary>
    /// 初始化 <see cref="AotSafeSensitiveDataMasker"/> 实例。
    /// </summary>
    /// <param name="logger">日志记录器（可选）。未注册类型命中时发出一次性告警。</param>
    /// <param name="enableBaseTypeFallback">
    /// 未注册类型回退时是否在占位串中标注已注册的基类名。默认 <c>false</c>；两种取值都不套用基类规则，也不输出任何字段值。
    /// </param>
    public AotSafeSensitiveDataMasker(ILogger? logger = null, bool enableBaseTypeFallback = false)
    {
        _logger = logger;
        _enableBaseTypeFallback = enableBaseTypeFallback;
    }

    /// <summary>
    /// 注册类型的脱敏规则。
    /// </summary>
    /// <typeparam name="T">需要脱敏的类型。</typeparam>
    /// <param name="maskFunc">脱敏函数，接收类型实例并返回脱敏后的字符串表示。</param>
    public void Register<T>(Func<T, string> maskFunc) where T : class
    {
        if (maskFunc == null)
            throw new ArgumentNullException(nameof(maskFunc));
        _maskers[typeof(T)] = obj => maskFunc((T)obj);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// 字符串脱敏规则与 <see cref="DefaultSensitiveDataMasker.Mask"/> 一致，便于在两种实现间切换。
    /// </remarks>
    public virtual string Mask(string value, SensitiveDataMaskMode mode = SensitiveDataMaskMode.Mask, int prefixLength = 2, int suffixLength = 2)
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

    /// <inheritdoc/>
    /// <remarks>
    /// 仅使用预注册的规则字典，无运行时反射；未注册类型返回类型占位串（不含字段值）而非脱敏结果。
    /// 未注册命中会发出一次性告警：注入了 <see cref="ILogger"/> 时走日志，否则写 <see cref="Console.Error"/>，脱敏路径不静默。
    /// 开启基类回退时，命中「未注册但基类已注册」同样降级为带基类名的占位串，不套用基类规则。
    /// </remarks>
    public virtual string MaskObject(object obj)
    {
        if (obj == null)
            return "null";

        var type = obj.GetType();
        if (_maskers.TryGetValue(type, out var masker))
            return masker(obj);

        // 基类注册兜底开关命中时降级为类型占位输出，不套用基类规则：
        // 基类规则看不到派生类新增的敏感字段，套用会明文输出。
        if (_enableBaseTypeFallback)
        {
            var baseType = type.BaseType;
            while (baseType != null)
            {
                if (_maskers.TryGetValue(baseType, out _))
                {
                    WarnUnregistered(
                    $"AotSafeSensitiveDataMasker: 类型 {type} 未注册脱敏规则，检测到基类 {baseType} 已注册，为防漏脱敏已降级为类型占位输出。请调用 Register<{type.Name}>() 注册专用规则。",
                    type,
                    "AotSafeSensitiveDataMasker: 类型 {Type} 未注册脱敏规则，检测到基类 {BaseType} 已注册，为防漏脱敏已降级为类型占位输出。请调用 Register<{TypeName}>() 注册专用规则。",
                    type,
                    baseType,
                    type.Name);
                    return $"[{type.Name}, BaseType={baseType.Name}]";
                }
                baseType = baseType.BaseType;
            }
        }

        // 未注册类型一次性告警。
        // 注意：消息模板占位符数量必须与参数数量一致，否则日志格式化会抛 FormatException。
        WarnUnregistered(
        $"AotSafeSensitiveDataMasker: 类型 {type} 未注册脱敏规则，已按 [{type.Name}] 兜底输出。请调用 Register<{type.Name}>() 注册。",
        type,
        "AotSafeSensitiveDataMasker: 类型 {Type} 未注册脱敏规则，已按 [{TypeName}] 兜底输出。请调用 Register<T>() 注册该类型。",
        type,
        type.Name);

        // 未注册的类型返回类型信息（不序列化未知类型，避免反射）
        return $"[{type.Name}]";
    }

    /// <summary>
    /// 未注册类型的一次性告警（每个类型仅一次）：优先走注入的日志，否则回退 <see cref="Console.Error"/>。
    /// </summary>
    /// <param name="fallbackMessage">无 <see cref="ILogger"/> 时输出的完整消息。</param>
    /// <param name="dedupKey">去重键（命中过的类型不再重复告警）。</param>
    /// <param name="messageTemplate">日志消息模板（占位符须与 <paramref name="logArgs"/> 数量一致）。</param>
    /// <param name="logArgs">日志消息参数。</param>
    private void WarnUnregistered(string fallbackMessage, Type dedupKey, string messageTemplate, params object[] logArgs)
    {
        if (!_unregisteredWarned.TryAdd(dedupKey, 0))
            return;

        if (_logger != null)
            _logger.LogWarning(messageTemplate, logArgs);
        else
            Console.Error.WriteLine(fallbackMessage);
    }
}
