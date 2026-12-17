// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System.Collections.Generic;

namespace Mud.HttpUtils;

/// <summary>提供 <see cref="IUrlValidator"/> 的默认实现。</summary>
/// <remarks>
/// 全部成员委托给 <see cref="UrlValidator"/> 静态实现，本类自身不持有状态；
/// 行为与直接调用静态门面一致。无状态，可单例注册。
/// </remarks>
internal sealed class DefaultUrlValidator : IUrlValidator
{
    /// <inheritdoc/>
    public void ConfigureAllowedDomains(IEnumerable<string> domains)
    => UrlValidator.ConfigureAllowedDomains(domains);

    /// <inheritdoc/>
    public void SetConfigurationDomains(IEnumerable<string> domains)
    => UrlValidator.SetConfigurationDomains(domains);

    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetAllowedDomains()
    => UrlValidator.GetAllowedDomains();

    /// <inheritdoc/>
    public void AddAllowedDomain(string domain)
    => UrlValidator.AddAllowedDomain(domain);

    /// <inheritdoc/>
    public void RemoveAllowedDomain(string domain)
    => UrlValidator.RemoveAllowedDomain(domain);

    /// <inheritdoc/>
    public void ValidateUrl(string? url, bool allowCustomBaseUrls = false)
    => UrlValidator.ValidateUrl(url, allowCustomBaseUrls);

    /// <inheritdoc/>
    public System.Threading.Tasks.ValueTask ValidateUrlAsync(
    string? url, bool allowCustomBaseUrls = false, System.Threading.CancellationToken cancellationToken = default)
    => UrlValidator.ValidateUrlAsync(url, allowCustomBaseUrls, cancellationToken);

    /// <inheritdoc/>
    public void ValidateBaseUrl(string? baseUrl, bool allowCustomBaseUrls = false)
    => UrlValidator.ValidateBaseUrl(baseUrl, allowCustomBaseUrls);

    /// <inheritdoc/>
    public void ClearDnsCache()
    => UrlValidator.ClearDnsCache();
}
