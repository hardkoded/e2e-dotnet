// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.Controls;

/// <summary>Upstream's <c>describe('a shown window that closes')</c> of <c>apps/electron-testbed/tests/controls.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AShownWindowThatClosesTests : TestbedTest
{
    [Fact]
    public async Task Reads_the_window_shown_before_it_at_once_though_its_close_event_comes_later()
    {
        await App.OpenAsync();
        await Electron.WaitForWindowAsync(() => Screen.GetByRole("button", "Open settings").TapAsync());
        // `Electron.Locator` reads the active window, which is what falls back; `Screen` stays on the first window throughout.
        await Expect.That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("#dark")).ToBeVisibleAsync();
        await ElectronContext.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              BrowserWindow.getAllWindows().find((window) => window.getTitle() === 'Settings')?.destroy();
            }
            """
        );
        await Expect
            .That(ElectronContext.Screen.Members<ElectronScreenMembers>().Locator("[data-testid=\"status\"]"))
            .ToHaveTextAsync("Not signed in", timeout: TimeSpan.FromSeconds(2));
    }
}

#pragma warning restore CS0618
