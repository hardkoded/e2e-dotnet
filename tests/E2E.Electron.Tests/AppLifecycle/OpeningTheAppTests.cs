// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;
using Core = E2E;

namespace E2E.Electron.Tests.AppLifecycle;

/// <summary>
/// Upstream's <c>describe('opening the app')</c> of <c>integration/app-lifecycle.test.ts</c>: the shapes of app that a launcher which waits on
/// every window, or on the main process's inspector, cannot start, and how a failed open says why.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class OpeningTheAppTests
{
    private static readonly string s_loaded =
        $"new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title><h1>Loaded</h1>"))})";

    /// <summary>A server whose first page never ends, for a window that starts loading and never finishes.</summary>
    private const string UnfinishedServer = """
        require('node:http').createServer((_request, response) => {
          response.writeHead(200, { 'Content-Type': 'text/html' });
          response.write('<title>Splash</title><p>partial');
        })
        """;

    /// <summary>The processes still alive that the app started with its user-data directory. Upstream's <c>processesOf</c>, polled.</summary>
    private static async Task AssertNoProcessesAsync(string userDataDir) =>
        Assert.True(await LaunchApp.GoneAsync(userDataDir), "a process of the app is still running");

    /// <summary>What a call failed with, as text. Upstream's <c>failureOf</c>.</summary>
    private static async Task<string> FailureOfTextAsync(Func<Task> call) =>
        (await FailureOfAsync(call))?.Message ?? "resolved";

    [Fact]
    public async Task Opens_on_the_window_that_loads_a_page_even_when_another_window_or_view_loads_nothing()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => { new BrowserWindow({ show: false }); {{s_loaded}}; });"""
        );
        await app.App.OpenAsync();

        Assert.Equal("Loaded", await app.Screen.TitleAsync());
        Assert.Single(await app.Context.ScreensAsync());
        Assert.Equal(2, await app.EvaluateAsync<int>("({ BrowserWindow }) => BrowserWindow.getAllWindows().length"));

        await using var withView = await PublicApp.LaunchAsync(
            $$"""
            app.whenReady().then(() => {
              const window = new BrowserWindow({ show: false });
              window.contentView.addChildView(new (require('electron').WebContentsView)());
              window.loadURL({{PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title>"))}});
            });
            """
        );
        await withView.App.OpenAsync();

        Assert.Equal("Loaded", await withView.Screen.TitleAsync());
        Assert.Single(await withView.Context.ScreensAsync());
    }

    [Fact]
    public async Task Lists_a_webview_guest_as_a_separate_screen_that_reloads_and_closes_without_its_host_and_gives_an_untitled_guest_or_view_no_title_of_its_host_window()
    {
        const string page =
            "<title>Host</title><webview src=\"data:text/html,<title>Guest</title>\"></webview><webview src=\"data:text/html,<p>Untitled</p>\"></webview>";
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false, webPreferences: { webviewTag: true } }).loadURL({{PublicApp.Literal(PublicApp.DataUrl(page))}}));"""
        );
        await app.App.OpenAsync();

        var guest = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Guest" });

        var untitled = await app.Context.WaitForScreenAsync(
            new ScreenMatcher { Url = "data:text/html,<p>Untitled</p>" }
        );

        Assert.Equal("Host", await app.Screen.TitleAsync());
        Assert.Equal("", await untitled.TitleAsync());
        Assert.Single(await app.Context.ScreensAsync(new ScreenMatcher { Title = "Host" }));

        await app.ElectronApp.EvaluateAsync(
            """
            ({ BaseWindow, WebContentsView }, url) => {
              const view = new WebContentsView();
              new BaseWindow({ show: false, title: 'Base' }).contentView.addChildView(view);
              void view.webContents.loadURL(url);
            }
            """,
            "data:text/html,<p>Viewed</p>"
        );
        var viewed = await app.Context.WaitForScreenAsync(new ScreenMatcher { Url = "data:text/html,<p>Viewed</p>" });

        Assert.Equal("", await viewed.TitleAsync());
        Assert.False(await guest.IsActiveAsync());

        var host = app.Screen.Members<ElectronScreenMembers>();
        var inGuest = guest.Members<ElectronScreenMembers>();
        await host.EvaluateAsync("() => { Reflect.set(window, 'kept', true); }", null);
        await inGuest.EvaluateAsync("() => { Reflect.set(window, 'kept', true); }", null);
        await inGuest.ReloadAsync();

        Assert.False(await guest.IsClosedAsync());
        var kept = await inGuest.EvaluateAsync("() => Reflect.get(window, 'kept') ?? null", null);
        Assert.True(kept is null or JsonElement { ValueKind: JsonValueKind.Null });
        Assert.Equal(
            JsonValueKind.True,
            Assert
                .IsType<JsonElement>(await host.EvaluateAsync("() => Reflect.get(window, 'kept') ?? null", null))
                .ValueKind
        );

        await guest.CloseAsync();

        Assert.True(await guest.IsClosedAsync());
        Assert.Empty(await app.Context.ScreensAsync(new ScreenMatcher { Title = "Guest" }));
        Assert.Equal("Host", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Waits_for_a_window_that_loads_its_first_page_late_and_lists_a_later_window_once_it_loads()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            app.whenReady().then(() => {
              const late = new BrowserWindow({ show: false });
              setTimeout(() => late.loadURL({{PublicApp.Literal(PublicApp.DataUrl("<title>Late</title>"))}}), 700);
            });
            """
        );
        await app.App.OpenAsync();

        Assert.Equal("Late", await app.Screen.TitleAsync());

        await app.ElectronApp.EvaluateAsync(
            "({ BrowserWindow }, url) => void new BrowserWindow({ show: false }).loadURL(url)",
            PublicApp.DataUrl("<title>Second</title>")
        );

        await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Second" });
        Assert.Equal(2, (await app.Context.ScreensAsync()).Count);
    }

    [Fact]
    public async Task Waits_for_a_first_page_that_the_server_is_slow_to_send()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              const server = require('node:http').createServer((_request, response) => setTimeout(() => response.end('<title>Slow</title><h1>Slow</h1>'), 800));
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.App.OpenAsync();

        Assert.Matches(@"\Ahttp://127\.0\.0\.1:\d+/\z", await app.Screen.Members<ElectronScreenMembers>().UrlAsync());
        Assert.Equal("Slow", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Waits_for_a_module_script_that_the_server_is_slow_to_send_and_stays_on_the_window_when_its_webview_guest_loads_first()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              const server = require('node:http').createServer((request, response) => {
                if (request.url === '/bundle.js') setTimeout(() => response.writeHead(200, { 'Content-Type': 'text/javascript' }).end('document.title = "Ready"'), 800);
                else response.writeHead(200, { 'Content-Type': 'text/html' }).end('<title>Waiting</title><webview src="data:text/html,<title>Guest</title>"></webview><script type="module" src="/bundle.js"></script>');
              });
              server.listen(0, '127.0.0.1', () => new BrowserWindow({ show: false, webPreferences: { webviewTag: true } }).loadURL('http://127.0.0.1:' + server.address().port + '/'));
            });
            """
        );
        await app.App.OpenAsync();

        Assert.Equal("Ready", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Opens_on_a_later_window_when_the_first_one_closes_before_it_loads()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            app.on('window-all-closed', () => undefined);
            app.whenReady().then(() => {
              const server = {{UnfinishedServer}};
              server.listen(0, '127.0.0.1', () => {
                const splash = new BrowserWindow({ show: false });
                splash.loadURL('http://127.0.0.1:' + server.address().port + '/').catch(() => undefined);
                setTimeout(() => splash.destroy(), 600);
                setTimeout(() => { {{s_loaded}}; }, 900);
              });
            });
            """
        );
        await app.App.OpenAsync();

        Assert.Equal("Loaded", await app.Screen.TitleAsync());
    }

    [Fact]
    public async Task Sets_screen_to_the_first_window_that_loads_while_an_earlier_window_is_still_loading()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            app.whenReady().then(() => {
              const server = {{UnfinishedServer}};
              server.listen(0, '127.0.0.1', () => {
                new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + server.address().port + '/').catch(() => undefined);
                setTimeout(() => { {{s_loaded}}; }, 500);
              });
            });
            """
        );
        await app.App.OpenAsync();

        Assert.Equal(2, (await app.Context.ScreensAsync()).Count);
        Assert.Equal("Loaded", await app.Screen.TitleAsync());
        Assert.True(await app.Screen.IsActiveAsync());
    }

    [Fact]
    public async Task Fails_and_reports_that_the_app_quit_before_opening_a_window_with_its_exit_code_and_stderr_including_a_last_line_without_a_newline_and_leaves_no_running_process()
    {
        await using var app = await PublicApp.LaunchAsync("console.error('license check failed'); process.exit(3);");

        var failure = await FailureOfTextAsync(() => app.App.OpenAsync());
        Assert.Matches(
            @"the app quit before it opened a window \(with exit code 3\)\. The app wrote to stderr:\n(.*\n)*license check failed",
            failure
        );
        await AssertNoProcessesAsync(app.UserDataDir);

        await using var unterminated = await PublicApp.LaunchAsync(
            "process.stderr.write('license failure'); process.exit(3);"
        );

        Assert.Matches("license failure", await FailureOfTextAsync(() => unterminated.App.OpenAsync()));
    }

    [Fact]
    public async Task Shows_only_the_length_of_a_long_stderr_line_so_no_part_of_a_secret_appears_in_the_error()
    {
        await using var app = await PublicApp.LaunchAsync(
            "process.stderr.write('short line\\n' + 'x'.repeat(498) + ' secret value ' + 'y'.repeat(5000) + '\\n'); process.exit(3);"
        );

        var message = await FailureOfTextAsync(() => app.App.OpenAsync());

        Assert.Contains("short line\n(a line of 5512 characters)", message, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex("x{2}|secret"), message);
        Assert.True(message.Length < 2000);
    }

    [Fact]
    public async Task Fails_when_a_window_loads_nothing_reports_that_as_the_reason_and_leaves_no_running_process()
    {
        await using var app = await PublicApp.LaunchAsync(
            "app.whenReady().then(() => new BrowserWindow({ show: false }));",
            new Core.LaunchOptions { Timeout = TimeSpan.FromSeconds(4) }
        );

        var started = DateTime.UtcNow;
        var message = await FailureOfTextAsync(() => app.App.OpenAsync());

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(4));
        Assert.Matches(@"opened no window that loaded a page within \d+ms: 1 window has loaded nothing yet", message);
        await AssertNoProcessesAsync(app.UserDataDir);
    }

    [Fact]
    public async Task Fails_when_its_only_window_could_not_load_its_page_and_names_the_address()
    {
        await using var app = await PublicApp.LaunchAsync(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadFile('missing.html').catch(() => undefined));",
            new Core.LaunchOptions { Timeout = TimeSpan.FromSeconds(4) }
        );

        var message = await FailureOfTextAsync(() => app.App.OpenAsync());

        Assert.Matches(
            @"opened no window that loaded a page within \d+ms: its window could not load file:.*/missing\.html",
            message
        );
        await AssertNoProcessesAsync(app.UserDataDir);
    }

    [Fact]
    public async Task Fails_a_restart_and_reports_the_reason_when_quitting_the_old_app_uses_part_of_the_timeout()
    {
        // The app takes two seconds to quit, and opens a window that loads nothing once it has been opened before.
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            const marker = require('node:path').join(app.getPath('userData'), 'opened');
            const reopened = require('node:fs').existsSync(marker);
            require('node:fs').writeFileSync(marker, '');
            app.on('will-quit', () => {
              const until = Date.now() + 2000;
              while (Date.now() < until);
            });
            app.whenReady().then(() => reopened ? new BrowserWindow({ show: false }) : {{s_loaded}});
            """
        );
        await app.App.OpenAsync();

        var failure = await FailureOfTextAsync(() =>
            app.App.OpenAsync(new AppOpenOptions { Restart = true, Timeout = TimeSpan.FromSeconds(10) })
        );
        Assert.Matches("1 window has loaded nothing yet", failure);
    }

    [Fact]
    public async Task Fails_within_the_open_timeout_to_open_an_app_whose_main_process_hangs_reports_the_reason_and_leaves_no_running_process()
    {
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              new BrowserWindow({ show: false });
              const until = Date.now() + 60_000;
              while (Date.now() < until);
            });
            """,
            new Core.LaunchOptions { Timeout = TimeSpan.FromSeconds(8) }
        );

        var started = DateTime.UtcNow;
        var message = await FailureOfTextAsync(() => app.App.OpenAsync());

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(8));
        // The window is known when the engine attached before the main process hung, and then it is one that loaded nothing.
        Assert.Matches(@"the app opened no window (?:that loaded a page )?within \d+ms", message);
        await AssertNoProcessesAsync(app.UserDataDir);
    }

    [Fact]
    public async Task Starts_no_app_when_quitting_the_old_one_uses_up_the_restart_timeout()
    {
        // The app takes two seconds to quit, and adds a line to a file each time it starts.
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            require('node:fs').appendFileSync(require('node:path').join(app.getPath('userData'), 'starts'), 'started\n');
            app.on('will-quit', () => {
              const until = Date.now() + 2000;
              while (Date.now() < until);
            });
            app.whenReady().then(() => { {{s_loaded}}; });
            """
        );
        await app.App.OpenAsync();

        var message = await FailureOfTextAsync(() =>
            app.App.OpenAsync(new AppOpenOptions { Restart = true, Timeout = TimeSpan.FromMilliseconds(500) })
        );

        Assert.Matches("timed out", message);
        await app.App.CloseAsync();
        Assert.Equal("started\n", await File.ReadAllTextAsync(Path.Combine(app.UserDataDir, "starts")));
    }

    [Fact]
    public async Task Kills_the_whole_app_when_its_launch_is_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        await using var app = await PublicApp.LaunchAsync(
            """
            app.whenReady().then(() => {
              new BrowserWindow({ show: false });
              require('node:fs').writeFileSync(require('node:path').join(app.getPath('userData'), 'ready'), '');
            });
            """,
            new Core.LaunchOptions { Signal = cancel.Token }
        );

        var opening = FailureOfTextAsync(() => app.App.OpenAsync());
        await PollValueAsync(() => File.Exists(Path.Combine(app.UserDataDir, "ready")), true, TimeSpan.FromSeconds(10));
        await cancel.CancelAsync();

        Assert.Matches("cancelled", await opening);
        await AssertNoProcessesAsync(app.UserDataDir);
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Fails_and_reports_that_the_operating_system_could_not_start_the_app_binary()
    {
        await using var app = await PublicApp.LaunchAsync("app.quit();", executable: "#!/no/such/interpreter\n");

        Assert.Matches(
            @"could not launch .*executable with \.: spawn ",
            await FailureOfTextAsync(() => app.App.OpenAsync())
        );
    }

    [Fact]
    public async Task Passes_a_Chromium_switch_from_app_launchArguments_to_Chromium()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => { {{s_loaded}}; });""",
            new Core.LaunchOptions
            {
                App = new Core.LaunchApp { AppPath = ".", LaunchArguments = ["--lang=de"] },
            }
        );
        await app.App.OpenAsync(
            new ElectronAppOpenOptions
            {
                Env = new Dictionary<string, string> { ["LANGUAGE"] = "", ["LC_ALL"] = "en_US.UTF-8" },
            }
        );

        Assert.Equal("de", await app.ScreenEvaluateAsync<string>("() => navigator.language"));
        Assert.Equal("de", await app.EvaluateAsync<string>("({ app }) => app.commandLine.getSwitchValue('lang')"));
    }

    [FactSkipOnWindows]
    public async Task Opens_the_app_when_TMPDIR_is_a_relative_path()
    {
        // The engine reads TMPDIR as it makes the attempt's data directory. This suite runs one test at a time, so no other test sees it.
        var previous = Environment.GetEnvironmentVariable("TMPDIR");
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), Path.GetTempPath());
        Environment.SetEnvironmentVariable("TMPDIR", relative);
        try
        {
            await using var app = await PublicApp.OneWindowAsync("<title>Loaded</title>");

            Assert.Equal("Loaded", await app.Screen.TitleAsync());
            Assert.True(Path.IsPathRooted(app.UserDataDir));
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMPDIR", previous);
        }
    }
}
