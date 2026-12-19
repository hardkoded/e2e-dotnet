// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Logs;

/// <summary>Upstream's <c>describe('app logs')</c> of <c>apps/electron-testbed/tests/logs.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AppLogsTests : TestbedTest
{
    private static IEnumerable<(AppLogLevel Level, string Text)> Lines(IEnumerable<LogEntry> entries) =>
        entries.Select(entry => (entry.Level, entry.Text));

    private static IEnumerable<(string Name, string Message)> ErrorsOf(IEnumerable<AppError> entries) =>
        entries.Select(entry => (entry.Name, entry.Message));

    [Fact]
    public async Task Keeps_each_windows_console_and_uncaught_errors_apart_and_the_main_processs_console_in_app_logs()
    {
        var screen = ScreenContext.Screen;
        await App.OpenAsync();
        await screen
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  console.info('sign-in info');
                  console.debug('sign-in debug');
                  setTimeout(() => {
                    throw new TypeError('sign-in broke');
                  });
                  return null;
                }
                """
            );
        await ElectronContext.EvaluateAsync("() => console.warn('main warned')");
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            screen.GetByRole("button", "Open settings").TapAsync()
        );
        await settings
            .Members<ElectronScreenMembers>()
            .EvaluateAsync(
                """
                () => {
                  console.error('settings failed');
                  void Promise.reject(new Error('settings refused'));
                  return null;
                }
                """
            );

        await Expect
            .Poll(async () =>
                ErrorsOf(await App.Errors.SnapshotAsync())
                    .OrderBy(error => error.Message, StringComparer.Ordinal)
                    .ToList()
            )
            .ToEqualAsync(new List<(string, string)> { ("Error", "settings refused"), ("TypeError", "sign-in broke") });
        Assert.Equal([("TypeError", "sign-in broke")], ErrorsOf(await screen.Errors.SnapshotAsync()));
        Assert.Matches(@"^TypeError: sign-in broke\n {4}at ", (await screen.Errors.SnapshotAsync())[0].Stack);
        Assert.Equal([("Error", "settings refused")], ErrorsOf(await settings.Errors.SnapshotAsync()));

        await Expect
            .Poll(async () =>
            {
                var lines = Lines(await App.Logs.SnapshotAsync()).ToList();
                return new[]
                {
                    (AppLogLevel.Info, "sign-in info"),
                    (AppLogLevel.Debug, "sign-in debug"),
                    // The main process is no window: only app.logs holds its lines, which say where they came from.
                    (AppLogLevel.Warning, "[main] main warned"),
                    (AppLogLevel.Error, "settings failed"),
                }.All(lines.Contains);
            })
            .ToBeAsync(true);
        Assert.Equal(
            [(AppLogLevel.Info, "sign-in info"), (AppLogLevel.Debug, "sign-in debug")],
            Lines(await screen.Logs.SnapshotAsync())
        );
        Assert.Equal([(AppLogLevel.Error, "settings failed")], Lines(await settings.Logs.SnapshotAsync()));

        // A closed window keeps what it logged.
        await settings.CloseAsync();
        Assert.Equal([(AppLogLevel.Error, "settings failed")], Lines(await settings.Logs.SnapshotAsync()));
    }

    [Fact]
    public async Task Watches_only_what_arrives_after_it_was_asked_for()
    {
        var screen = ScreenContext.Screen;
        await App.OpenAsync();
        await screen.Members<ElectronScreenMembers>().EvaluateAsync("() => { console.log('before'); return null; }");
        await Expect
            .Poll(async () => Lines(await screen.Logs.SnapshotAsync()).ToList())
            .ToEqualAsync(new List<(AppLogLevel, string)> { (AppLogLevel.Info, "before") });

        var later = screen.Logs.Watch();
        var laterInApp = App.Logs.Watch();
        await screen.Members<ElectronScreenMembers>().EvaluateAsync("() => { console.log('after'); return null; }");

        await Expect
            .Poll(async () => Lines(await later.SnapshotAsync()).ToList())
            .ToEqualAsync(new List<(AppLogLevel, string)> { (AppLogLevel.Info, "after") });
        Assert.Equal([(AppLogLevel.Info, "after")], Lines(await laterInApp.SnapshotAsync()));
    }
}
