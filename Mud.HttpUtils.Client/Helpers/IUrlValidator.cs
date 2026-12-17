// -----------------------------------------------------------------------
// 作者：Mud Studio 版权所有 (c) Mud Studio 2026
// 本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System.Collections.Generic;

namespace Mud.HttpUtils;

/// <summary>
/// URL 安全校验器：拒绝私有地址与非白名单域名。
/// </summary>
/// <remarks>
/// 实现需线程安全。容器未注册本接口时，主链路回落进程级默认策略。
/// 按应用隔离的白名单不属于本接口职责，见 ADR-003。
/// </remarks>
public interface IUrlValidator
{
    /// <summary>整体替换白名单：调用后白名单恰好等于传入集合。</summary>
    void ConfigureAllowedDomains(IEnumerable<string> domains);

    /// <summary>仅替换配置来源的域名，保留运行期新增项。</summary>
    void SetConfigurationDomains(IEnumerable<string> domains);

    /// <summary>获取白名单快照。</summary>
    IReadOnlyCollection<string> GetAllowedDomains();

    /// <summary>新增一个运行期域名。</summary>
    void AddAllowedDomain(string domain);

    /// <summary>移除一个运行期域名。</summary>
    void RemoveAllowedDomain(string domain);

    /// <summary>校验 URL：需在白名单内且不解析到私有地址，不通过时抛出异常。</summary>
    void ValidateUrl(string? url, bool allowCustomBaseUrls = false);

    /// <summary>异步校验 URL，DNS 解析不阻塞调用线程。</summary>
    System.Threading.Tasks.ValueTask ValidateUrlAsync(string? url, bool allowCustomBaseUrls = false, System.Threading.CancellationToken cancellationToken = default);

    /// <summary>校验基础 URL，规则与 <see cref="ValidateUrl"/> 相同。</summary>
    void ValidateBaseUrl(string? baseUrl, bool allowCustomBaseUrls = false);

    /// <summary>清空 DNS 解析结果缓存。</summary>
    void ClearDnsCache();
}
