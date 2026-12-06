// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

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
        await Expect.That(Screen.GetByRole("switch", "Dark mode")).ToBeVisibleAsync();
        await Electron.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              BrowserWindow.getAllWindows().find((window) => window.getTitle() === 'Settings')?.destroy();
            }
            """
        );
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Not signed in", timeout: TimeSpan.FromSeconds(2));
    }
}
