// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.E2ETests.Fixtures;

namespace DesktopTestbed.E2ETests.TestsAgent.SignIn;

/// <summary>Upstream's <c>tests-agent/sign-in.e2e.ts</c>.</summary>
public sealed class SignInTests : TestbedTest
{
    [Test]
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
            .ToHaveTextAsync("Signed in as ada on Team, remembered (password: 7 characters)");
        await Agent.AssertAsync("the status line says the user is signed in on the Team plan");
    }
}
