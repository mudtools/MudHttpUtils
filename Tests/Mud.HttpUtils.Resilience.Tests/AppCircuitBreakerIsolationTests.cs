// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using FluentAssertions;
using Mud.HttpUtils;
using Xunit;

namespace Mud.HttpUtils.Resilience.Tests;

/// <summary>
/// CR-02：熔断状态跨应用隔离与按前缀清理。
/// 验证存储键以 <c>{appKey}\u001F</c> 前缀隔离不同应用（同 host 不互相覆盖），
/// 对外 tag 仍暴露可读 policyKey，且应用失效/清空时按前缀清理、不误伤全局状态。
/// </summary>
public class AppCircuitBreakerIsolationTests
{
    private const char Sep = '\u001F';

    /// <summary>把 CurrentStates 物化为普通元组快照（避免 FluentAssertions 表达式树触碰 ReadOnlySpan）。</summary>
    private static List<(int Value, string? PolicyKey)> Snapshot()
    {
        var list = new List<(int Value, string? PolicyKey)>();
        foreach (var m in CircuitBreakerStateObserver.CurrentStates)
        {
            string? pk = null;
            foreach (var t in m.Tags)
            {
                if (t.Key == "policy_key")
                    pk = t.Value as string;
            }

            list.Add((m.Value, pk));
        }

        return list;
    }

    [Fact]
    public void AppScopedKeys_AreIsolated_AndExposedWithReadablePolicyKey()
    {
        CircuitBreakerStateObserver.Clear();
        try
        {
            // 同 host 的两应用，状态键各自带应用前缀 ⇒ 不互相覆盖（否则只会剩 1 条）。
            CircuitBreakerStateObserver.SetState("appA" + Sep + "host:circuitBreaker", CircuitBreakerState.Open);
            CircuitBreakerStateObserver.SetState("appB" + Sep + "host:circuitBreaker", CircuitBreakerState.Closed);

            var snap = Snapshot();
            snap.Should().HaveCount(2, "两个应用各自持有独立状态条目");
            snap.Should().OnlyContain(x => x.PolicyKey == "host:circuitBreaker",
                "对外 tag 需剥离应用前缀，保持可读 policyKey");
        }
        finally
        {
            CircuitBreakerStateObserver.Clear();
        }
    }

    [Fact]
    public void Invalidate_RemovesOnlyThatAppStates_KeepsGlobalAndOtherApps()
    {
        CircuitBreakerStateObserver.Clear();
        try
        {
            // 用不同 host 区分两应用（strip 前缀后 tag 不同，便于断言谁被清理）。
            CircuitBreakerStateObserver.SetState("appA" + Sep + "hostA:circuitBreaker", CircuitBreakerState.Open);
            CircuitBreakerStateObserver.SetState("appB" + Sep + "hostB:circuitBreaker", CircuitBreakerState.Open);
            CircuitBreakerStateObserver.SetState("global:circuitBreaker", CircuitBreakerState.Open);

            using var resolver = new AppResiliencePolicyResolver(_ => new ResilienceOptions());

            resolver.Invalidate("appA");

            var snap = Snapshot();
            snap.Should().HaveCount(2, "仅清理 appA，appB 与全局状态保留");
            snap.Should().OnlyContain(
                x => x.PolicyKey == "hostB:circuitBreaker" || x.PolicyKey == "global:circuitBreaker");
            snap.Should().NotContain(x => x.PolicyKey == "hostA:circuitBreaker");
        }
        finally
        {
            CircuitBreakerStateObserver.Clear();
        }
    }

    [Fact]
    public void InvalidateAll_RemovesAllAppScoped_KeepsGlobal()
    {
        CircuitBreakerStateObserver.Clear();
        try
        {
            CircuitBreakerStateObserver.SetState("appA" + Sep + "hostA:circuitBreaker", CircuitBreakerState.Open);
            CircuitBreakerStateObserver.SetState("appB" + Sep + "hostB:circuitBreaker", CircuitBreakerState.Open);
            CircuitBreakerStateObserver.SetState("global:circuitBreaker", CircuitBreakerState.Open);

            using var resolver = new AppResiliencePolicyResolver(_ => new ResilienceOptions());

            resolver.InvalidateAll();

            var snap = Snapshot();
            snap.Should().ContainSingle("仅保留全局无前缀状态");
            snap[0].PolicyKey.Should().Be("global:circuitBreaker");
        }
        finally
        {
            CircuitBreakerStateObserver.Clear();
        }
    }
}