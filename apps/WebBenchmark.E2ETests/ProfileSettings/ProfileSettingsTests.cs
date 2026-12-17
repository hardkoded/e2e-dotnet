// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.ProfileSettings;

/// <summary>Ported from <c>describe('profile settings')</c> in upstream's <c>apps/web-benchmark/tests/profile-settings.e2e.ts</c>.</summary>
public sealed class ProfileSettingsTests : BenchmarkTest
{
    [SetUp]
    public async Task OpenProfileSettings()
    {
        await Screen.NavigateAsync("/e/profile-settings");
        await Expect.That(Screen.GetByLabel("Display name")).ToBeEnabledAsync();
    }

    [Test]
    public async Task The_time_zone_is_saved_the_public_profile_and_a_reload_show_it()
    {
        await Screen.GetByLabel("Time zone").SelectOptionAsync(new SelectOption { Value = "Asia/Tokyo" });
        await Screen.GetByRole("button", "Save changes").TapAsync();
        await Expect.That(Screen.GetByTestId("toast")).ToHaveTextAsync("Profile saved");

        await Screen.GetByRole("tab", "Public profile").TapAsync();
        await Expect.That(Screen.GetByTestId("public-zone")).ToHaveTextAsync("Asia/Tokyo");

        await Screen.NavigateAsync("/e/profile-settings");
        await Expect.That(Screen.GetByLabel("Display name")).ToBeEnabledAsync();
        await Expect.That(Screen.GetByLabel("Time zone")).ToHaveValueAsync("Asia/Tokyo");
    }

    [Test]
    public async Task An_empty_name_is_refused()
    {
        await Screen.GetByLabel("Display name").FillAsync("   ");
        await Screen.GetByRole("button", "Save changes").TapAsync();
        await Expect.That(Screen.GetByTestId("toast")).ToHaveTextAsync("Display name cannot be empty");
        await Expect.That(Screen.GetByTestId("header-name")).ToHaveTextAsync("Signed in as Jordan Lee");
    }

    [Test]
    public async Task A_saved_name_shows_in_the_header_but_not_on_the_public_profile_or_after_a_reload_planted_bug()
    {
        await Screen.GetByLabel("Display name").FillAsync("Jordan Rivera");
        await Screen.GetByRole("button", "Save changes").TapAsync();
        await Expect.That(Screen.GetByTestId("toast")).ToHaveTextAsync("Profile saved");
        await Expect.That(Screen.GetByTestId("header-name")).ToHaveTextAsync("Signed in as Jordan Rivera");

        await Screen.GetByRole("tab", "Public profile").TapAsync();
        await Expect.That(Screen.GetByTestId("public-name")).ToHaveTextAsync("Jordan Lee");

        await Screen.NavigateAsync("/e/profile-settings");
        await Expect.That(Screen.GetByLabel("Display name")).ToBeEnabledAsync();
        await Expect.That(Screen.GetByTestId("header-name")).ToHaveTextAsync("Signed in as Jordan Lee");
        await Expect.That(Screen.GetByLabel("Display name")).ToHaveValueAsync("Jordan Lee");
    }
}
