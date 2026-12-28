// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Electron.Tests.Settle;
using E2E.Engine;
using static E2E.Electron.Tests.ScreenMembers.ScreenMembersSupport;

namespace E2E.Electron.Tests.ScreenMembers;

/// <summary>Ported from <c>describe('a screen\'s waitForURL while the app quits')</c> in upstream's <c>packages/electron/tests/unit/screen-members.test.ts</c>.</summary>
public sealed class AScreensWaitForUrlWhileTheAppQuitsTests
{
    [Theory]
    [InlineData(OperationContext.FirstScreen)]
    [InlineData("2")]
    public async Task Waits_for_the_app_to_exit_after_all_windows_close_on_screen(string screen)
    {
        var (surface, _) = SettleSupport.NewSurface(out var app);
        app.RunningOverride = true;
        var waiting = Members(surface, screen).WaitForUrlAsync(new Regex(@"never\.html$"), TimeSpan.FromSeconds(5));
        await Task.Delay(200);
        Assert.False(waiting.IsCompleted);
        app.RunningOverride = false;
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => waiting);
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Matches("the app is not running", error.Message);
    }
}
