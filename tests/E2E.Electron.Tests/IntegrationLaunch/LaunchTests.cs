// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('opening the app')</c> in upstream's <c>packages/electron/tests/integration/app-lifecycle.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class LaunchTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Opens_an_app_beside_a_window_that_loads_nothing_which_is_no_window_to_read()
    {
        var app = _launch.AppWith(
            $$"""app.whenReady().then(() => { new BrowserWindow({ show: false }); {{Loaded}}; });"""
        );
        await app.LaunchAsync();
        Assert.Single(app.Windows.Open());
        Assert.Equal("Loaded", await app.Windows.Require().Page.TitleAsync());
        var count = await app.App.EvaluateAsync("({ BrowserWindow }) => BrowserWindow.getAllWindows().length", null);
        Assert.Equal(2, ((JsonElement)count!).GetInt32());
    }

    [Fact]
    public async Task Lists_a_webview_guest_as_a_window_of_its_own()
    {
        const string page = "<title>Host</title><webview src=\"data:text/html,<title>Guest</title>\"></webview>";
        var app = _launch.AppWith(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false, webPreferences: { webviewTag: true } }).loadURL('data:text/html,' + {{JsonSerializer.Serialize(Uri.EscapeDataString(page))}}));"""
        );
        await app.LaunchAsync();
        // A window is listed once it starts loading, before its document has a title.
        await PollAsync(
            async () =>
            {
                var titles = await Task.WhenAll(app.Windows.Open().Select(window => window.Page.TitleAsync()));
                return string.Join("|", titles);
            },
            "Host|Guest"
        );
    }

    [Fact]
    public async Task Opens_an_app_with_a_view_that_loads_nothing()
    {
        var app = _launch.AppWith(
            "app.whenReady().then(() => { const window = new BrowserWindow({ show: false }); window.contentView.addChildView(new WebContentsView()); window.loadURL('data:text/html,<title>Loaded</title>'); });"
        );
        await app.LaunchAsync();
        Assert.Single(app.Windows.Open());
    }

    [Fact]
    public async Task Waits_for_a_window_that_loads_its_page_late_and_makes_a_blank_one_a_window_once_it_loads()
    {
        var app = _launch.AppWith(
            "app.whenReady().then(() => { const late = new BrowserWindow({ show: false }); setTimeout(() => late.loadURL('data:text/html,<title>Late</title>'), 700); globalThis.late = late; });"
        );
        await app.LaunchAsync();
        Assert.Equal("Late", await app.Windows.Require().Page.TitleAsync());
        await app.App.EvaluateAsync(OpenNewWindow, null);
        await PollValueAsync(() => app.Windows.Open().Count, 2);
    }

    [Fact]
    public async Task Waits_for_a_first_page_its_server_is_slow_to_send()
    {
        var app = _launch.AppWith(
            """
            app.whenReady().then(() => {
              const server = require('node:http').createServer((_request, response) => setTimeout(() => response.end('<title>Slow</title><h1>Slow</h1>'), 800));
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.LaunchAsync();
        var window = app.Windows.Require();
        var result = await EvaluateRawAsync(window, new { expression = "location.href", returnByValue = true });
        Assert.Matches(@"^http://127\.0\.0\.1:\d+/\z", result.GetProperty("value").GetString());
        Assert.Equal("Slow", await window.Page.TitleAsync());
    }

    [Fact]
    public async Task Opens_on_the_window_that_loads_when_the_first_one_closes_before_it_ever_does()
    {
        var app = _launch.AppWith(
            $$"""
            app.on('window-all-closed', () => {}); app.whenReady().then(() => {
              const server = require('node:http').createServer((_request, response) => { response.writeHead(200, { 'Content-Type': 'text/html' }); response.write('<title>Splash</title><p>partial'); });
              server.listen(0, '127.0.0.1', () => {
                const splash = new BrowserWindow({ show: false });
                splash.loadURL('http://127.0.0.1:' + server.address().port + '/').catch(() => {});
                setTimeout(() => splash.destroy(), 600);
                setTimeout(() => { {{Loaded}}; }, 900);
              });
            });
            """
        );
        await app.LaunchAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Loaded", await app.Windows.Require().Page.TitleAsync());
    }

    [Fact]
    public async Task Reads_the_window_that_loaded_not_a_first_one_still_on_its_way()
    {
        var app = _launch.AppWith(
            $$"""
            app.whenReady().then(() => {
              const server = require('node:http').createServer((_request, response) => { response.writeHead(200, { 'Content-Type': 'text/html' }); response.write('<title>Splash</title><p>partial'); });
              server.listen(0, '127.0.0.1', () => {
                new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/').catch(() => {});
                setTimeout(() => { {{Loaded}}; }, 500);
              });
            });
            """
        );
        await app.LaunchAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, app.Windows.Open().Count);
        Assert.Equal("Loaded", await app.Windows.Require().Page.TitleAsync());
        // The window the launch ended on is the first one, the one a test's `screen` stays on, not the one registered first.
        Assert.Equal(app.Windows.Require(), app.Windows.First());
    }

    [Fact]
    public async Task Quotes_a_last_stderr_line_that_has_no_newline()
    {
        var app = _launch.AppWith("process.stderr.write('license failure'); process.exit(3);");
        var failure = await FailureOfAsync(() => app.LaunchAsync());
        Assert.Matches("license failure", failure?.ToString());
    }

    [Fact]
    public async Task Quotes_no_part_of_a_long_stderr_line_which_could_cut_a_secret_that_holds_white_space()
    {
        var app = _launch.AppWith(
            "process.stderr.write('short line\\n' + 'x'.repeat(498) + ' secret value ' + 'y'.repeat(5000) + '\\n'); process.exit(3);"
        );
        var failure = await FailureOfAsync(() => app.LaunchAsync());
        var message = failure?.ToString() ?? "";
        Assert.Contains("short line\n(a line of 5512 characters)", message, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex("x{2}|secret"), message);
        Assert.True(message.Length < 2000);
    }

    [Fact]
    public async Task Says_how_the_app_ended_with_what_it_wrote_to_stderr_when_it_quits_before_a_window()
    {
        var app = _launch.AppWith("console.error('license check failed'); process.exit(3);");
        var failure = await FailureOfAsync(() => app.LaunchAsync());
        Assert.Equal("INVALID_STATE", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Matches(
            @"the app quit before it opened a window \(with exit code 3\)\. The app wrote to stderr:\n(.*\n)*license check failed",
            failure!.ToString()
        );
        Assert.True(await LaunchApp.GoneAsync(app.Directory));
    }

    [Fact]
    public async Task Says_a_window_that_loaded_nothing_is_why_no_window_opened_and_leaves_no_process()
    {
        var app = _launch.AppWith("app.whenReady().then(() => new BrowserWindow({ show: false }));");
        var failure = await FailureOfAsync(() => app.LaunchAsync(TimeSpan.FromSeconds(2)));
        Assert.Matches(
            @"opened no window that loaded a page within \d+ms: 1 window has loaded nothing yet",
            failure?.ToString()
        );
        Assert.True(await LaunchApp.GoneAsync(app.Directory));
    }

    [Fact]
    public async Task Says_why_a_launch_failed_when_the_operation_spent_part_of_its_time_before_it_as_a_restarts_quit_does()
    {
        var app = _launch.AppWith("app.whenReady().then(() => new BrowserWindow({ show: false }));");
        // The operation's signal ends with its time, as the runner's does; the quit before the launch spent half of it.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var failure = await FailureOfAsync(() =>
            app.LaunchAsync(TimeSpan.FromSeconds(4), timeout.Token, TimeSpan.FromSeconds(2))
        );
        Assert.NotEqual("CANCELLED", (failure as E2EException)?.Code);
        Assert.Matches("1 window has loaded nothing yet", failure?.ToString());
    }

    [Fact]
    public async Task Reports_why_a_launch_failed_within_the_operations_time_for_an_app_whose_main_process_is_stuck()
    {
        var app = _launch.AppWith(
            "app.whenReady().then(() => { new BrowserWindow({ show: false }); const until = Date.now() + 60_000; while (Date.now() < until); });"
        );
        var started = DateTime.UtcNow;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var failure = await FailureOfAsync(() => app.LaunchAsync(TimeSpan.FromSeconds(8), timeout.Token));
        // Its reasons and its quit fit in what the launch left, so the caller's own timeout never takes the failure's place.
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(8));
        // The window is attached as it is created, when the engine's attach reached the app before it got stuck, and then it
        // is one that loaded nothing; else the stuck app never answers for it, and there is none.
        Assert.Matches(@"the app opened no window (?:that loaded a page )?within \d+ms", failure?.ToString());
        Assert.True(await LaunchApp.GoneAsync(app.Directory));
    }

    [Fact]
    public async Task Gives_the_first_window_nearly_all_of_the_launchs_time_keeping_only_a_moment_to_say_why_it_failed()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => setTimeout(() => { {{Loaded}}; }, 2500));""");
        await app.LaunchAsync(TimeSpan.FromSeconds(4));
        Assert.Single(app.Windows.Open());
    }

    [Fact]
    public async Task Starts_no_app_when_the_operation_spent_all_its_time_before_the_launch()
    {
        var app = _launch.AppWith(
            $$"""require('node:fs').writeFileSync(require('node:path').join(__dirname, 'started'), '1'); app.whenReady().then(() => { {{Loaded}}; });"""
        );
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var failure = await FailureOfAsync(() =>
            app.LaunchAsync(TimeSpan.FromMilliseconds(500), timeout.Token, TimeSpan.FromMilliseconds(700))
        );
        Assert.Equal("OPERATION_TIMEOUT", Assert.IsAssignableFrom<E2EException>(failure).Code);
        await Task.Delay(1000);
        Assert.False(File.Exists(Path.Combine(app.Directory, "started")));
    }

    [Fact]
    public async Task Kills_the_whole_app_when_its_launch_is_cancelled()
    {
        var app = _launch.AppWith(
            "app.whenReady().then(() => { new BrowserWindow({ show: false }); require('node:fs').writeFileSync(require('node:path').join(__dirname, 'ready'), '1'); });"
        );
        using var cancel = new CancellationTokenSource();
        var launching = FailureOfAsync(() => app.LaunchAsync(TimeSpan.FromSeconds(20), cancel.Token));
        await PollValueAsync(() => File.Exists(Path.Combine(app.Directory, "ready")), true, TimeSpan.FromSeconds(10));
        await cancel.CancelAsync();
        Assert.Equal("CANCELLED", Assert.IsAssignableFrom<E2EException>(await launching).Code);
        Assert.True(await LaunchApp.GoneAsync(app.Directory));
    }

    [Fact]
    public async Task Names_the_OS_window_of_a_windows_own_page_and_none_for_a_view_inside_it_which_a_native_key_would_miss()
    {
        var app = _launch.AppWith(
            """
            app.whenReady().then(() => {
              const window = new BrowserWindow({ show: false });
              const view = new WebContentsView();
              window.contentView.addChildView(view);
              window.loadURL('data:text/html,<title>Host</title>');
              view.webContents.loadURL('data:text/html,<title>View</title>');
            });
            """
        );
        await app.LaunchAsync();
        await PollAsync(
            async () =>
                string.Join(
                    "|",
                    (await Task.WhenAll(app.Windows.Open().Select(window => window.Page.TitleAsync()))).OrderBy(
                        title => title,
                        StringComparer.Ordinal
                    )
                ),
            "Host|View"
        );
        var ids = new Dictionary<string, string?>();
        foreach (var window in app.Windows.Open())
        {
            ids[await window.Page.TitleAsync()] = await app.App.OsWindowIdAsync(window.Page);
        }

        Assert.Matches(@"\A\d+\z", ids["Host"]!);
        Assert.Null(ids["View"]);
    }

    [Fact]
    public async Task Says_the_binary_could_not_be_started()
    {
        var launched = _launch.AppWith("app.quit();");
        var app = new AppProcess(ElectronOptionsResolver.Resolve(null), new E2E.Electron.Windows(), new DialogRouter());
        var setup = launched.Setup with { Executable = Path.Combine(launched.Directory, "no-such-binary") };
        var failure = await FailureOfAsync(() => app.LaunchAsync(setup, Operation(TimeSpan.FromSeconds(5))));
        Assert.Equal("ENGINE_FAILURE", Assert.IsAssignableFrom<E2EException>(failure).Code);
        Assert.Matches(@"could not launch .*no-such-binary with \.: spawn .* ENOENT", failure!.Message);
    }
}
