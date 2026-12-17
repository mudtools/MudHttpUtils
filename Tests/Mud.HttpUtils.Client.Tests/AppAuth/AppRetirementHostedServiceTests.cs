// -----------------------------------------------------------------------
//  作者：Mud Studio  版权所有 (c) Mud Studio 2026
//  Mud.HttpUtils 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//  本项目主要遵循 MIT 许可证进行分发和使用。许可证位于源代码树根目录中的 LICENSE-MIT 文件。
// -----------------------------------------------------------------------

using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Mud.HttpUtils;
using Xunit;

namespace Mud.HttpUtils.Tests;

/// <summary>
/// CR-04：容器托管退役调度器。
/// 验证 <see cref="AppRetirementHostedService.StopAsync"/> 会立即 flush 待释放上下文，
/// 且 <c>Delay ≤ 0</c> 或未托管（无 Host）时回退默认调度仍立即释放。
/// </summary>
public class AppRetirementHostedServiceTests
{
    private sealed class FakeDisposable : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public async Task StopAsync_FlushesPendingRetirement_Immediately()
    {
        using var service = new AppRetirementHostedService(NullLogger<AppRetirementHostedService>.Instance);
        await service.StartAsync(default);

        var context = new FakeDisposable();
        service.Schedule("app-1", context, TimeSpan.FromMinutes(5)); // 远未到期

        await service.StopAsync(default);

        context.Disposed.Should().BeTrue("容器停机时必须立即 flush 待释放上下文，不能等待原延迟窗口");
    }

    [Fact]
    public async Task ScheduledRetirement_FiresAfterDelay_WhenNotStopped()
    {
        using var service = new AppRetirementHostedService(NullLogger<AppRetirementHostedService>.Instance);
        await service.StartAsync(default);

        var context = new FakeDisposable();
        service.Schedule("app-2", context, TimeSpan.FromMilliseconds(40));

        // 到期前不应释放。
        context.Disposed.Should().BeFalse("延迟窗口内不得提前释放");

        await Task.Delay(300);
        context.Disposed.Should().BeTrue("到期后须释放");
    }

    [Fact]
    public void Schedule_ZeroDelay_DisposesImmediately()
    {
        using var service = new AppRetirementHostedService(NullLogger<AppRetirementHostedService>.Instance);
        var context = new FakeDisposable();

        service.Schedule("app-3", context, TimeSpan.Zero);

        context.Disposed.Should().BeTrue("Delay ≤ 0 表示立即释放（逃生闸门）");
    }
}