// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;
using E2E.XUnit.V3;

namespace BidiTestbed.E2ETests.AuthSetup;

/// <summary>Upstream's <c>apps/bidi-testbed/tests/auth.setup.e2e.ts</c>: the setup test every <c>ada</c> session starts from.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class AuthSetupTests : TestbedTest
{
    [E2ESetup("authenticate as ada", Saves = ["ada"])]
    public async Task Authenticate_as_ada()
    {
        var ada = Credentials.User("ada");

        await Screen.NavigateAsync("/login");
        await Screen.GetByLabel("Username").FillAsync(ada.Username);
        await Screen.GetByLabel("Password").FillAsync(ada.Password);
        await Screen.GetByLabel("Theme").SelectOptionAsync(new SelectOption { Value = "forest" });
        await Screen.GetByRole("button", "Sign in").TapAsync();

        await BidiContext.Expect.ToHaveUrlAsync("/dashboard");
        await Expect.That(Screen.GetByRole("status", "Greeting")).ToContainTextAsync("ada");
        await Expect.That(Screen.GetByRole("status", "Saved theme")).ToHaveTextAsync("forest");

        await SaveSessionAsync("ada");
    }
}
