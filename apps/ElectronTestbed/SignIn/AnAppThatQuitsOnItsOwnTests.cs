// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('an app that quits on its own')</c> of <c>apps/electron-testbed/tests/sign-in.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AnAppThatQuitsOnItsOwnTests : TestbedTest
{
    private const string QuitSoon = "({ app: main }) => setTimeout(() => main.quit(), 50)";

    [Fact]
    public async Task Relaunches_with_app_restart_and_ends_the_test_cleanly()
    {
        await App.OpenAsync();
        await Screen.GetByTestId("username").FillAsync("ada");
        await ElectronContext.EvaluateAsync(QuitSoon);
        await Expect.Poll(() => Electron.Windows().Count).ToBeAsync(0);
        await App.RestartAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        await ElectronContext.EvaluateAsync(QuitSoon);
        await Expect.Poll(() => Electron.Windows().Count).ToBeAsync(0);
    }
}

#pragma warning restore CS0618
