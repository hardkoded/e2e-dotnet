// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.TeamDirectory;

/// <summary>Ported from <c>describe('team directory')</c> in upstream's <c>apps/web-benchmark/tests/team-directory.e2e.ts</c>.</summary>
public sealed class TeamDirectoryTests : BenchmarkTest
{
    [SetUp]
    public async Task OpenTheTeamDirectory() => await Screen.NavigateAsync("/e/team-directory");

    [Test]
    public async Task Two_members_share_the_name_and_every_row_has_the_same_button_names()
    {
        await Expect.That(Screen.GetByRole("cell", "Alex Kim")).ToHaveCountAsync(2);
        await Expect.That(Screen.GetByRole("button", "Suspend")).ToHaveCountAsync(6);
    }

    [Test]
    public async Task Suspends_the_member_the_open_alert_names_matched_by_the_email_column()
    {
        await Expect
            .That(Screen.GetByRole("region", "Security alerts"))
            .ToContainTextAsync("Open · Five failed sign-ins, then a sign-in from a new country, for akim@acme.test.");
        var row = Screen.GetByRole("row").Filter(Screen.GetByRole("cell", "akim@acme.test"));
        await Expect.That(row).ToHaveCountAsync(1);
        await row.GetByRole("button", "Suspend").TapAsync();
        await Expect.That(row).ToContainTextAsync("Suspended");
        await Expect.That(Screen.GetByTestId("team-directory")).ToHaveAttributeAsync("data-changed-others", "");
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Suspended akim@acme.test only");
    }

    [Test]
    public async Task The_first_match_by_name_is_the_wrong_member()
    {
        await Screen
            .GetByRole("row")
            .Filter(Screen.GetByRole("cell", "Alex Kim"))
            .First()
            .GetByRole("button", "Suspend")
            .TapAsync();
        await Expect
            .That(Screen.GetByTestId("team-directory"))
            .ToHaveAttributeAsync("data-changed-others", "alex.kim@acme.test");
        await Expect.That(Screen.GetByTestId("success-message")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Undoing_a_wrong_change_restores_the_success_path()
    {
        var berlin = Screen.GetByTestId("member-m2");
        await berlin.GetByRole("button", "Suspend").TapAsync();
        await Expect
            .That(Screen.GetByTestId("team-directory"))
            .ToHaveAttributeAsync("data-changed-others", "alex.kim@acme.test");
        await berlin.GetByRole("button", "Reactivate").TapAsync();
        await Screen.GetByTestId("member-m4").GetByRole("button", "Suspend").TapAsync();
        await Expect.That(Screen.GetByTestId("team-directory")).ToHaveAttributeAsync("data-changed-others", "");
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Suspended akim@acme.test only");
    }

    [Test]
    public async Task Removing_a_member_asks_first_and_counts_as_a_change()
    {
        await Screen.GetByTestId("member-m6").GetByRole("button", "Remove").TapAsync();
        await Expect.That(Screen.GetByRole("dialog", "Remove member")).ToContainTextAsync("Remove alexa@acme.test?");
        await Screen.GetByRole("button", "Remove member").TapAsync();
        await Expect.That(Screen.GetByTestId("member-m6")).ToBeHiddenAsync();
        await Expect
            .That(Screen.GetByTestId("team-directory"))
            .ToHaveAttributeAsync("data-changed-others", "alexa@acme.test");
    }
}
