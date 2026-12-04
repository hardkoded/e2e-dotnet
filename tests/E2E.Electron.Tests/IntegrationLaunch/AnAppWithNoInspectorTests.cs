// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('an app with no inspector')</c> of <c>tests/integration/launch.test.ts</c>. Each test returns at once on Windows, as upstream's <c>it.skipIf(process.platform === 'win32')</c> skips it.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AnAppWithNoInspectorTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Opens_and_saves_a_download_inside_the_attempt()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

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
        // Drops the engine's first switch, --inspect=0, as a binary with the EnableNodeCliInspectArguments fuse off ignores it.
        var wrapper = Path.Combine(launched.Directory, "no-inspector");
        File.WriteAllText(wrapper, $"#!/bin/sh\nshift\nexec \"{ElectronBinary.Binary()}\" \"$@\"\n");
        File.SetUnixFileMode(wrapper, (UnixFileMode)0b111_101_101);
        var data = Path.Combine(launched.Directory, "data");
        var setup = launched.Setup with
        {
            Executable = wrapper,
            ProjectRoot = launched.Directory,
            App = new EngineAppInfo { AppPath = "." },
            UserDataDir = data,
        };
        await launched.App.LaunchAsync(setup, Operation());
        Assert.Matches("opened no inspector", string.Join("\n", launched.Logs));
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

    [Fact]
    public async Task Takes_its_own_directory_from_the_window_the_launch_ends_on_when_the_splash_it_waited_for_closes_during_setup()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var launched = _apps.AppWith(
            """
            app.on('window-all-closed', () => {}); app.whenReady().then(() => {
              const splash = new BrowserWindow({ show: false });
              splash.webContents.once('did-finish-load', () => setTimeout(() => {
                splash.destroy();
                new BrowserWindow({ show: false }).loadFile(require('node:path').join(__dirname, 'bundle', 'ui', 'index.html'));
              }, 150));
              splash.loadFile(require('node:path').join(__dirname, 'bundle', 'splash', 'index.html'));
            });
            """
        );
        foreach (var part in new[] { "splash", "ui" })
        {
            Directory.CreateDirectory(Path.Combine(launched.Directory, "bundle", part));
            File.WriteAllText(Path.Combine(launched.Directory, "bundle", part, "index.html"), $"<title>{part}</title>");
        }

        // A packaged app's binary: no app path on the command line, and no inspector to report one.
        var wrapper = Path.Combine(launched.Directory, "packaged");
        File.WriteAllText(
            wrapper,
            $"#!/bin/sh\nshift\nexec \"{ElectronBinary.Binary()}\" \"{launched.Directory}\" \"$@\"\n"
        );
        File.SetUnixFileMode(wrapper, (UnixFileMode)0b111_101_101);
        var setup = launched.Setup with
        {
            Executable = wrapper,
            ProjectRoot = launched.Directory,
            App = new EngineAppInfo(),
            UserDataDir = Path.Combine(launched.Directory, "data"),
        };
        await launched.App.LaunchAsync(setup, Operation());
        Assert.Equal("ui", await launched.Windows.Require().Page.TitleAsync());
        Assert.Equal(
            ElectronExecutable.RealPath(Path.Combine(launched.Directory, "bundle", "ui")),
            launched.App.AppDirectory
        );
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
