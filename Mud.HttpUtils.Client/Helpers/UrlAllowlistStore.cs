// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Mud.HttpUtils;

/// <summary>
/// 域名白名单双桶存储：内聚"配置桶 + 运行期桶"的状态与操作，可按应用独立实例化。
/// </summary>
/// <remarks>
/// 不可变快照 + <see cref="Volatile.Write"/> 原子替换：读端只读快照，不会出现空集误判的空窗；
/// 两个桶独立维护，配置热更新只重写配置桶。
/// </remarks>
internal sealed class UrlAllowlistStore
{
    private HashSet<string> _configurationDomains = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _runtimeDomains = new(StringComparer.OrdinalIgnoreCase);

    private HashSet<string> ConfigurationSnapshot => Volatile.Read(ref _configurationDomains);

    private HashSet<string> RuntimeSnapshot => Volatile.Read(ref _runtimeDomains);

    /// <summary>整体替换白名单（同时清空运行期桶），并记录审计。</summary>
    public void Configure(IEnumerable<string> domains)
    {
        if (domains == null)
            throw new ArgumentNullException(nameof(domains));

        var previous = GetAll();
        var next = BuildDomainSet(domains);
        Volatile.Write(ref _configurationDomains, next);
        // 公开契约：调用后白名单恰好等于传入集合 ⇒ 运行期桶必须清空
        Volatile.Write(ref _runtimeDomains, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        AllowedDomainAuditLog.Record(previous, next);
    }

    /// <summary>仅替换配置桶（配置热更新重放用，不清除运行期桶）。</summary>
    public void SetConfiguration(IEnumerable<string> domains)
    {
        if (domains == null)
            throw new ArgumentNullException(nameof(domains));

        Volatile.Write(ref _configurationDomains, BuildDomainSet(domains));
    }

    /// <summary>获取两桶并集快照副本。</summary>
    public IReadOnlyCollection<string> GetAll()
    {
        var configurationSnapshot = ConfigurationSnapshot;
        var runtimeSnapshot = RuntimeSnapshot;

        if (runtimeSnapshot.Count == 0)
            return configurationSnapshot.ToArray();
        if (configurationSnapshot.Count == 0)
            return runtimeSnapshot.ToArray();

        var union = new HashSet<string>(configurationSnapshot, StringComparer.OrdinalIgnoreCase);
        union.UnionWith(runtimeSnapshot);
        return union.ToArray();
    }

    /// <summary>向运行期桶添加域名。</summary>
    public void Add(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
            throw new ArgumentNullException(nameof(domain));

        var current = RuntimeSnapshot;
        var newSet = new HashSet<string>(current, StringComparer.OrdinalIgnoreCase);
        newSet.Add(domain.Trim().ToLowerInvariant());
        Volatile.Write(ref _runtimeDomains, newSet);
    }

    /// <summary>从两桶移除域名（运行期移除永久生效；配置桶移除会被下次热更新重放覆盖）。</summary>
    public void Remove(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
            throw new ArgumentNullException(nameof(domain));

        var trimmed = domain.Trim();

        var runtimeCurrent = RuntimeSnapshot;
        var runtimeNew = new HashSet<string>(runtimeCurrent, StringComparer.OrdinalIgnoreCase);
        runtimeNew.Remove(trimmed);
        Volatile.Write(ref _runtimeDomains, runtimeNew);

        var configurationCurrent = ConfigurationSnapshot;
        if (configurationCurrent.Count > 0)
        {
            var configurationNew = new HashSet<string>(configurationCurrent, StringComparer.OrdinalIgnoreCase);
            configurationNew.Remove(trimmed);
            Volatile.Write(ref _configurationDomains, configurationNew);
        }
    }

    /// <summary>主机名是否在任一桶中（含子域名匹配）。</summary>
    public bool IsDomainAllowed(string host)
    {
        // 各自取一次快照后判定：任一次并发写入最多使判定略微滞后，不会出现「空集」误判。
        var configurationSnapshot = ConfigurationSnapshot;
        if (configurationSnapshot.Count > 0 && IsAllowedDomain(host, configurationSnapshot))
            return true;

        var runtimeSnapshot = RuntimeSnapshot;
        return runtimeSnapshot.Count > 0 && IsAllowedDomain(host, runtimeSnapshot);
    }

    private static HashSet<string> BuildDomainSet(IEnumerable<string> domains)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in domains)
        {
            if (!string.IsNullOrWhiteSpace(domain))
                set.Add(domain.Trim());
        }

        return set;
    }

    private static bool IsAllowedDomain(string host, HashSet<string> allowedDomains)
    {
        if (allowedDomains.Contains(host))
            return true;

        var parts = host.Split('.');
        for (int i = parts.Length - 2; i >= 0; i--)
        {
            var domain = string.Join(".", parts.Skip(i));
            if (allowedDomains.Contains(domain))
                return true;
        }

        return false;
    }
}