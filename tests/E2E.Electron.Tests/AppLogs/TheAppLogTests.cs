// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;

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
}
