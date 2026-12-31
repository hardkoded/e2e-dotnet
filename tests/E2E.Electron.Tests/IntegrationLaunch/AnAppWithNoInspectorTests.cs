// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('an app with no inspector')</c> of <c>packages/electron/tests/integration/no-inspector.test.ts</c>. Each test is skipped on Windows, as upstream's <c>it.skipIf(process.platform === 'win32')</c> skips it.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AnAppWithNoInspectorTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Opens_and_saves_a_download_inside_the_attempt()
    {
        var launched = _apps.AppWith(
            """
            app.whenReady().then(() => {
              const server = require('node:http').createServer((request, response) => {
                if (request.url !== '/file') return response.end('<title>Loaded</title><a href="/file">file</a>');
                response.setHeader('Content-Disposition', 'attachment; filename="saved.txt"');
                response.end('saved');
              });
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await LaunchTestHelpers.LaunchWithoutInspectorAsync(launched);
        var data = Path.Combine(launched.Directory, "data");
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => launched.App.EvaluateAsync("() => 1", null));
        Assert.Matches("opened no inspector", refused.Message);
        await launched.Windows.Require().Page.EvaluateAsync<object>("() => document.querySelector('a')?.click()");
        await DomReads.PollUntilAsync(
            () =>
                Task.FromResult(
                    Directory.Exists(Path.Combine(data, "Downloads"))
                        ? Directory
                            .GetFileSystemEntries(Path.Combine(data, "Downloads"))
                            .Select(Path.GetFileName)
                            .ToList()
                        : []
                ),
            names => names.Contains("saved.txt")
        );
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Reads_the_pages_of_a_packaged_app_whose_splash_window_closes_while_the_app_opens()
    {
        // A packaged app's binary: no app path on the command line, and no inspector to report one.
        await using var context = await PublicApp.LaunchAsync(
            """
            app.on('window-all-closed', () => undefined);
            app.whenReady().then(() => {
              const splash = new BrowserWindow({ show: false });
              splash.webContents.once('did-finish-load', () => setTimeout(() => {
                splash.destroy();
                new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'bundle', 'ui', 'index.html'));
              }, 150));
              splash.loadFile(require('node:path').join(__dirname, 'bundle', 'splash', 'index.html'));
            });
            """,
            executable: $"#!/bin/sh\nshift\nexec \"{ElectronBinary.Binary()}\" \"$(dirname \"$0\")\" \"$@\"\n",
            files: new Dictionary<string, string>
            {
                ["bundle/splash/index.html"] = "<title>splash</title>",
                ["bundle/ui/index.html"] = "<title>ui</title><h1>Welcome</h1><a href=\"../other/index.html\">Other</a>",
                ["bundle/other/index.html"] = "<title>other</title><h1>Other</h1>",
            },
            packaged: true
        );
        await context.App.OpenAsync();

        Assert.Equal("ui", await context.Screen.TitleAsync());
        Assert.Contains("Welcome", await context.Screen.TreeAsync(), StringComparison.Ordinal);

        await context.Screen.GetByRole("link", "Other").TapAsync();
        await Expect.That(context.Screen.GetByRole("heading")).ToHaveTextAsync("Other");
    }

    private static OperationContext Operation() =>
        new(OperationOrigin.Test)
        {
            Signal = CancellationToken.None,
            Timeout = TimeSpan.FromSeconds(20),
            RunId = "run",
            AttemptId = "attempt",
        };
}
