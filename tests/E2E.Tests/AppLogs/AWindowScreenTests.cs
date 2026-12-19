// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// Upstream's <c>describe('a window screen')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>): what a window screen's <c>Logs</c> and
/// <c>Errors</c> read, on a fake engine that declares <c>screens</c>, <c>logs</c>, and <c>errors</c>.
/// </summary>
public sealed class AWindowScreenTests
{
    [Fact]
    public async Task Holds_the_entries_of_its_own_screen_the_first_screen_by_its_flag_another_by_its_id_the_app_holds_them_all()
    {
        await using var attempt = await WindowedAttempt.OpenAsync();
        var context = attempt.Context;
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "first before any listing",
                ScreenId: "screen-1",
                FirstScreen: true
            )
        );
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "no screen"));
        var popupId = attempt.Windows.Add("Popup");
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "popup", ScreenId: popupId));
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "popup failed", ScreenId: popupId));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "first failed",
                ScreenId: "screen-1",
                FirstScreen: true
            )
        );

        Assert.Equal(["first before any listing"], AppLogsAttempt.Texts(await context.Screen.Logs.SnapshotAsync()));
        Assert.Equal(["first failed"], AppLogsAttempt.Messages(await context.Screen.Errors.SnapshotAsync()));
        var popup = Assert.Single(await context.ScreensAsync(new ScreenMatcher { Title = "Popup" }));
        Assert.Equal(["popup"], AppLogsAttempt.Texts(await popup.Logs.SnapshotAsync()));
        Assert.Equal(["popup failed"], AppLogsAttempt.Messages(await popup.Errors.SnapshotAsync()));
        Assert.Equal(
            ["first before any listing", "no screen", "popup"],
            AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync())
        );
    }

    [Fact]
    public async Task Keeps_a_closed_screens_entries_and_watches_and_subscribes_on_its_own_screen_only()
    {
        await using var attempt = await WindowedAttempt.OpenAsync();
        var context = attempt.Context;
        var popupId = attempt.Windows.Add("Popup");
        var popup = Assert.Single(await context.ScreensAsync(new ScreenMatcher { Title = "Popup" }));
        var watched = popup.Logs.Watch();
        var seen = new List<string>();
        popup.Logs.Subscribe(entry => seen.Add(entry.Text));
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, "popup says", ScreenId: popupId));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Warning,
                "first says",
                ScreenId: "screen-1",
                FirstScreen: true
            )
        );
        await popup.CloseAsync();
        await attempt.SettleAsync();
        Assert.True(await popup.IsClosedAsync());
        Assert.Equal(["popup says"], AppLogsAttempt.Texts(await popup.Logs.SnapshotAsync()));
        Assert.Equal(["popup says"], AppLogsAttempt.Texts(await watched.SnapshotAsync()));
        Assert.Equal(["popup says"], seen);
        Assert.Equal(["first says"], AppLogsAttempt.Texts(await context.Screen.Logs.SnapshotAsync()));
    }

    [Fact]
    public async Task Records_its_reads_as_screen_steps_of_their_own()
    {
        await using var attempt = await WindowedAttempt.OpenAsync();
        var context = attempt.Context;
        await context.Screen.Logs.SnapshotAsync();
        await context.Screen.Errors.SnapshotAsync();
        Assert.Equal(["screen.logs.snapshot", "screen.errors.snapshot"], attempt.Steps.Select(step => step.Api));
    }

    [Fact]
    public void Is_the_only_screen_with_logs_a_screen_of_an_engine_without_screens_has_none()
    {
        Assert.Null(typeof(Screen).GetProperty("Logs"));
        Assert.Null(typeof(Screen).GetProperty("Errors"));
        Assert.NotNull(typeof(WindowScreen).GetProperty("Logs"));
        Assert.NotNull(typeof(WindowScreen).GetProperty("Errors"));
    }
}
