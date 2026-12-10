// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.TestsAgent.SignIn;

/// <summary>Upstream's <c>apps/electron-testbed/tests-agent/sign-in.e2e.ts</c>: the agent against the same app. Needs a model login.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class SignInTests : TestbedTest
{
    [Fact]
    public async Task The_agent_signs_in_on_the_Team_plan()
    {
        await App.OpenAsync();
        await Agent.ActAsync(
            "sign in with the given credentials on the Team plan, with \"Remember me\" checked",
            new ActOptions
            {
                Params = new Dictionary<string, object?>
                {
                    ["username"] = "ada",
                    ["password"] = Credentials.User("ada").Password,
                },
            }
        );
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as ada on Team, remembered (main process saw 7 characters)");
        await Agent.AssertAsync("the status line says the user is signed in on the Team plan");
    }

    [Fact]
    public async Task The_agent_turns_on_dark_mode_in_the_settings_window()
    {
        await App.OpenAsync();
        await Agent.ActAsync("open the settings window and turn dark mode on");
        var settings = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Settings" }))[0];
        await Expect.That(settings.GetByTestId("theme")).ToHaveTextAsync("Theme: dark");
    }
}
