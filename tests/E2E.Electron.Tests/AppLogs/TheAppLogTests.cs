// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using Core = E2E;

namespace E2E.Electron.Tests.AppLogs;

/// <summary>Upstream's <c>describe('the app log')</c> of <c>packages/electron/tests/integration/app-logs.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class TheAppLogTests
{
    [Fact]
    public async Task Reports_what_a_window_logs_and_throws_while_it_shows_a_file_outside_the_app()
    {
        var folder = Directory.CreateTempSubdirectory("e2e-electron-outside-").FullName;
        try
        {
            var outside = Path.Combine(folder, "outside.html");
            await File.WriteAllTextAsync(
                outside,
                "<title>Outside</title><script>console.error(\"outside line\"); setTimeout(() => { throw new Error(\"outside error\"); });</script>"
            );
            await using var context = await PublicApp.LaunchAsync(
                $$"""
                app.whenReady().then(async () => {
                  const window = new BrowserWindow({ show: false });
                  await window.loadFile(require('node:path').join(__dirname, 'index.html'));
                  const other = new BrowserWindow({ show: false });
                  await other.loadFile({{PublicApp.Literal(outside)}});
                });
                """,
                files: new Dictionary<string, string>
                {
                    ["index.html"] = "<title>App</title><script>console.error(\"app line\")</script>",
                }
            );
            await context.App.OpenAsync();

            await LaunchTestHelpers.PollAsync(
                async () => string.Join('|', (await context.App.Errors.SnapshotAsync()).Select(error => error.Message)),
                "outside error"
            );
            Assert.Equal(
                ["app line", "outside line"],
                (await context.App.Logs.SnapshotAsync()).Select(entry => entry.Text)
            );
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task Leaves_what_the_DevTools_of_an_app_window_logs_out_of_app_logs()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL({{PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title>"))}}));"""
        );
        await app.App.OpenAsync();

        await app.ElectronApp.EvaluateAsync(
            """
            async ({ BrowserWindow }) => {
              const contents = BrowserWindow.getAllWindows()[0]?.webContents;
              if (contents === undefined) throw new Error('the app has no window');
              const opened = new Promise((resolve) => contents.once('devtools-opened', () => resolve()));
              contents.openDevTools({ mode: 'detach', activate: false });
              await opened;
              await contents.devToolsWebContents?.executeJavaScript("console.error('from devtools')");
              await contents.executeJavaScript("console.log('from the window')");
            }
            """
        );

        async Task<List<string>> TextsAsync() =>
            (await app.App.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList();
        await DomReads.PollUntilAsync(TextsAsync, texts => texts.Contains("from the window"));
        Assert.Equal(["from the window"], await TextsAsync());
    }

    [Fact]
    public async Task Logs_each_main_process_console_call_once_at_the_level_of_the_call_not_again_as_Nodes_console_prints_it()
    {
        await using var app = await PublicApp.OneWindowAsync("<title>Loaded</title>");

        await app.EvaluateAsync<object>(
            "() => { console.trace('traced'); console.count('counted'); console.log('logged'); }"
        );

        async Task<List<string>> TextsAsync() =>
            (await app.App.Logs.SnapshotAsync()).Select(entry => entry.Text).ToList();
        await DomReads.PollUntilAsync(TextsAsync, texts => texts.Contains("[main] logged"));
        Assert.Equal(
            [
                (Core.AppLogLevel.Debug, "[main] traced"),
                (Core.AppLogLevel.Info, "[main] counted: 1"),
                (Core.AppLogLevel.Info, "[main] logged"),
            ],
            (await app.App.Logs.SnapshotAsync()).Select(entry => (entry.Level, entry.Text))
        );
    }
}
