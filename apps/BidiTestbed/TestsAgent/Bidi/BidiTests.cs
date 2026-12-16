// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.TestsAgent.Bidi;

/// <summary>Upstream's <c>apps/bidi-testbed/tests-agent/bidi.e2e.ts</c>: the agent against the same app. Needs a model login.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class BidiTests : TestbedTest
{
    [Fact]
    public async Task Agent_signs_in_and_navigates_the_BiDi_testbed()
    {
        var ada = Credentials.User("ada");
        await Screen.NavigateAsync("/login");
        await Agent.ActAsync(
            "Sign in with the given credentials and select the Forest theme",
            new ActOptions
            {
                Params = new Dictionary<string, object?> { ["username"] = ada.Username, ["password"] = ada.Password },
            }
        );

        await BidiContext.Expect.ToHaveUrlAsync("/dashboard");
        await Expect.That(Screen.GetByRole("status", "Greeting")).ToContainTextAsync("ada");
        await Expect.That(Screen.GetByRole("status", "Saved theme")).ToHaveTextAsync("forest");
        await Agent.AssertAsync("The dashboard greets ada and shows the Forest theme");
    }
}
