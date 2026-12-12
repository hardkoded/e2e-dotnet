// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.Controls;

/// <summary>Upstream's <c>describe('an app that quits on its own')</c> of <c>apps/electron-testbed/tests/controls.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AnAppThatQuitsOnItsOwnTests : TestbedTest
{
    [Fact]
    public async Task Says_so_rather_than_that_it_was_never_opened()
    {
        await App.OpenAsync();
        await ElectronContext.EvaluateAsync("({ app: main }) => setTimeout(() => main.quit(), 50)");
        await Expect.Poll(() => Electron.Windows().Count).ToBeAsync(0);
        var failure = await RefusedAsync(() =>
            Screen.GetByRole("button", "Sign in").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.Equal("APP_NOT_OPEN", failure.Code);
        Assert.Contains("quit on its own", failure.Message, StringComparison.Ordinal);
    }
}

#pragma warning restore CS0618
