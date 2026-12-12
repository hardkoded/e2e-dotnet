// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Contexts;

/// <summary>Upstream's <c>describe('contexts')</c> of <c>apps/electron-testbed/tests/contexts.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ContextsTests : TestbedTest
{
    private const string UserData = "() => globalThis.testbed.userData()";

    [Fact]
    public async Task A_second_app_process_keeps_data_of_its_own()
    {
        await App.OpenAsync();
        var second = (WindowContext)await ScreenContext.CreateAsync(new ContextOptions { Name = "second" });
        Assert.Equal("second", second.Name);
        await second.App.OpenAsync();

        var own = await ScreenContext.Screen.Members<ElectronScreenMembers>().EvaluateAsync(UserData);
        var theirs = await second.Screen.Members<ElectronScreenMembers>().EvaluateAsync(UserData);
        Assert.NotEqual(Json(own), Json(theirs));

        var ada = Credentials.User("ada");
        await Screen.GetByRole("textbox", "Username").FillAsync(ada.Username);
        await Screen.GetByRole("textbox", "Password").FillAsync(ada.Password);
        await Screen.GetByRole("checkbox", "Remember me").CheckAsync();
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToContainTextAsync("Signed in as ada");
        await Expect.That(second.Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");

        await second.Screen.GetByRole("button", "Add one").TapAsync();
        await Expect.That(second.Screen.GetByTestId("count")).ToHaveTextAsync("1");
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("0");

        // Each relaunches on its own data: only the first remembers a user.
        await App.RestartAsync();
        await second.App.RestartAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Welcome back, ada");
        await Expect.That(second.Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        Assert.Single(await second.ScreensAsync());
    }
}
