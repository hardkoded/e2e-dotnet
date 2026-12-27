// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.LaunchOptions;

/// <summary>
/// Ported from <c>describe('launch options')</c> in upstream's <c>packages/electron/tests/unit/launch-options.test.ts</c>. Its other
/// <c>it</c>s spy on the surface's app process, which the port's sealed <c>AppProcess</c> does not allow.
/// </summary>
public sealed class LaunchOptionsTests
{
    /// <summary>Leaves out the unknown option (<c>{ timeoutMs: 5 }</c>) upstream refuses on each call, which the port's typed options cannot hold.</summary>
    [Fact]
    public async Task Partial_rejects_invalid_download_triggers_URLs_and_key_names_before_input()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var steps = new TestSteps(TimeSpan.FromSeconds(5));
        var extension = ElectronExtension.Create(surface, steps, TestSteps.Screen(), "attempt");
        var downloads = Assert.IsType<ElectronContextMembers>(extension.Context);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => downloads.WaitForDownloadAsync(null!));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        var screen = ElectronScreenMembers.Create(surface, TestSteps.Screen(), steps);
        error = await Assert.ThrowsAnyAsync<E2EException>(() => screen.WaitForUrlAsync("relative/path"));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        var keyboard = ElectronKeyboard.Create(TestSteps.Screen().Keyboard, surface, steps);
        error = await Assert.ThrowsAnyAsync<E2EException>(() => keyboard.PressAsync("Shift+Nope"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }
}
