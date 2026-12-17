// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Mud.HttpUtils;

/// <summary>
/// 多应用管理接线自检选项。
/// </summary>
public sealed class MudHttpAppManagementOptions
{
    /// <summary>是否要求必须注册 <see cref="IAppContextHolder"/>。默认 <c>true</c>。</summary>
    public bool RequireAppContextHolder { get; set; } = true;

    /// <summary>是否要求必须注册 <see cref="IAppManager{IMudAppContext}"/>。默认 <c>false</c>（仅告警不阻断）。</summary>
    public bool RequireAppManager { get; set; }

    /// <summary>
    /// 是否要求必须注册 <see cref="IAppAccessAuthorizer"/>。默认 <c>false</c>（仅告警不阻断）。
    /// </summary>
    /// <remarks>
    /// 未注册授权器时按 appKey 的切换在运行期必然抛异常，本开关仅决定是否把该缺陷提升为启动期阻断；
    /// 多租户宿主建议设为 <c>true</c>。
    /// </remarks>
    public bool RequireAppAccessAuthorizer { get; set; }

    /// <summary>已注册应用（用于校验 DefaultClientName/AppKey 映射闭合）。默认为空。</summary>
    public IList<string> RegisteredAppKeys { get; } = new List<string>();

    /// <summary>是否要求 <see cref="RegisteredAppKeys"/> 中的应用必须已在
    /// <see cref="IAppManager{IMudAppContext}"/> 中注册。默认 <c>false</c>（仅告警不阻断）。</summary>
    public bool RequireRegisteredAppKeys { get; set; }

    /// <summary>
    /// 是否允许令牌管理器键重复。默认 <c>false</c>。
    /// </summary>
    /// <remarks>
    /// <c>false</c> 时重复键（序数比较）在启动期抛异常阻断启动；<c>true</c> 时降级为警告，
    /// 后注册的键覆盖先前注册。仅在宿主有意复用键时开启。
    /// </remarks>
    public bool AllowDuplicateTokenManagerKeys { get; set; }
}

/// <summary>
/// 多应用管理接线自检选项校验器。
/// </summary>
internal sealed class MudHttpAppManagementOptionsValidator : IValidateOptions<MudHttpAppManagementOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, MudHttpAppManagementOptions options)
    {
        if (options is null)
            return ValidateOptionsResult.Success;

        var errors = new List<string>();

        // 校验 RegisteredAppKeys 中的 key 格式
        foreach (var appKey in options.RegisteredAppKeys)
        {
            try
            {
                AppKeyValidator.Validate(appKey, nameof(appKey));
            }
            catch (ArgumentException ex)
            {
                errors.Add($"RegisteredAppKeys 包含非法 appKey '{appKey}'：{ex.Message}");
            }
        }

        if (errors.Count > 0)
            return ValidateOptionsResult.Fail(string.Join("; ", errors));

        return ValidateOptionsResult.Success;
    }
}
