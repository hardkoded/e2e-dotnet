// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('context.waitForDownload')</c> in upstream's <c>packages/electron/tests/integration/downloads.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronWaitForDownloadTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    private async Task<(LaunchApp.Launched App, ElectronSurface Surface)> LaunchedSurfaceAsync()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Loaded}}; });""");
        await app.LaunchAsync();
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null), app.App, app.Windows, app.Dialogs)
        {
            AttemptForTest = new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = Path.Combine(app.Directory, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException(),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
        };
        return (app, surface);
    }

    private static string BusyLoop(int milliseconds) =>
        $"() => {{ const until = Date.now() + {milliseconds}; while (Date.now() < until); }}";

    [Fact]
    public async Task Fails_in_its_time_and_runs_no_trigger_while_the_apps_main_process_is_too_busy_to_answer()
    {
        var (app, surface) = await LaunchedSurfaceAsync();
        // The main process loops for four seconds: nothing it is asked is answered until then.
        _ = FailureOfAsync(() => app.App.EvaluateAsync(BusyLoop(4000), null));
        var triggered = false;
        var operation = Operation(TimeSpan.FromSeconds(1));
        var started = DateTime.UtcNow;
        var failure = await FailureOfAsync(() =>
            surface.WaitForDownloadAsync(
                () =>
                {
                    triggered = true;
                    return Task.CompletedTask;
                },
                operation
            )
        );
        Assert.Equal("ACTION_FAILED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Equal("no download finished within 1000ms: the app's main process did not answer", failure!.Message);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(2));
        Assert.False(triggered);
    }

    [Fact]
    public async Task Ends_as_cancelled_at_once_when_its_step_is_cancelled_while_the_busy_main_process_is_asked()
    {
        var (app, surface) = await LaunchedSurfaceAsync();
        _ = FailureOfAsync(() => app.App.EvaluateAsync(BusyLoop(1500), null));
        using var cancel = new CancellationTokenSource();
        cancel.CancelAfter(50);
        var operation = Operation(TimeSpan.FromSeconds(1), cancel.Token);
        var started = DateTime.UtcNow;
        var failure = await FailureOfAsync(() => surface.WaitForDownloadAsync(() => Task.CompletedTask, operation));
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Equal("context.waitForDownload cancelled", failure!.Message);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task Runs_no_trigger_for_a_step_cancelled_while_the_app_was_asked_for_its_downloads()
    {
        var (_, surface) = await LaunchedSurfaceAsync();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var triggered = false;
        var operation = Operation(TimeSpan.FromSeconds(5), cancel.Token);
        var failure = await FailureOfAsync(() =>
            surface.WaitForDownloadAsync(
                () =>
                {
                    triggered = true;
                    return Task.CompletedTask;
                },
                operation
            )
        );
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Equal("context.waitForDownload cancelled", failure!.Message);
        Assert.False(triggered);
    }

    [Fact]
    public async Task Fails_a_download_wait_at_once_when_the_app_cancels_the_download_inside_its_will_download_listener()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              require('electron').session.defaultSession.on('will-download', (_event, item) => item.cancel());
              const server = require('node:http').createServer((request, response) => {
                if (request.url === '/') return response.end('<title>Loaded</title>');
                response.setHeader('Content-Disposition', 'attachment; filename="report.txt"');
                response.end('report');
              });
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.App.OpenAsync();
        var url = new Uri(new Uri(await app.Screen.Members<ElectronScreenMembers>().UrlAsync()), "/report.txt");

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Electron.WaitForDownloadAsync(
                () =>
                    app.ElectronApp.EvaluateAsync(
                        "({ BrowserWindow }, address) => BrowserWindow.getAllWindows()[0]?.webContents.downloadURL(address)",
                        url.AbsoluteUri
                    ),
                TimeSpan.FromSeconds(20)
            )
        );

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal("the download of report.txt was cancelled", failure.Message);
    }

    [Fact]
    public async Task Fails_a_download_wait_at_once_when_the_app_cancels_the_download_from_its_own_updated_listener()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              require('electron').session.defaultSession.on('will-download', (_event, item) => item.once('updated', () => item.cancel()));
              const server = require('node:http').createServer((request, response) => {
                if (request.url === '/') return response.end('<title>Loaded</title><a href="/export" download="report.csv">Export</a>');
                response.write(' '.repeat(2048));
              });
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.App.OpenAsync();

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Electron.WaitForDownloadAsync(
                () => app.Screen.GetByRole("link", "Export").TapAsync(),
                TimeSpan.FromSeconds(20)
            )
        );

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Equal("the download of report.csv was cancelled", failure.Message);
    }

    [Fact]
    public async Task Fails_a_download_wait_at_once_when_the_server_answers_the_download_with_an_error_status()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              const server = require('node:http').createServer((request, response) => {
                if (request.url === '/') return response.end('<title>Loaded</title><a href="/export" download="report.csv">Export</a>');
                response.statusCode = 500;
                response.end('boom');
              });
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.App.OpenAsync();

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Electron.WaitForDownloadAsync(
                () => app.Screen.GetByRole("link", "Export").TapAsync(),
                TimeSpan.FromSeconds(20)
            )
        );

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(
            "download failed: Electron interrupted the download of report.csv before it finished",
            failure.Message
        );
    }
}
