// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.AppLifecycle;

/// <summary>Upstream's <c>describe('closing the app')</c> of <c>integration/app-lifecycle.test.ts</c>: what a quit leaves.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ClosingTheAppTests
{
    private static readonly string s_loaded =
        $"new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title><h1>Loaded</h1>"))})";

    [Fact]
    public async Task Quits_an_app_that_cancels_its_own_quit()
    {
        // The app refuses every quit, so a run stopped before app.close() would leave it running: it exits on its own after a while.
        await using var app = await PublicApp.LaunchAsync(
            $$"""setTimeout(() => app.exit(), 25_000); app.on('before-quit', (event) => event.preventDefault()); app.whenReady().then(() => { {{s_loaded}}; });"""
        );
        await app.App.OpenAsync();

        var started = DateTime.UtcNow;
        await app.App.CloseAsync();

        // The app gets a few seconds to quit on its own before it is killed.
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
        Assert.True(await LaunchApp.GoneAsync(app.UserDataDir));
    }

    [Fact]
    public async Task Keeps_the_cookies_that_an_app_saved_when_app_close_ends_an_app_that_hides_its_window_instead_of_closing_it()
    {
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => { const window = new BrowserWindow({ show: false }); window.on('close', (event) => { event.preventDefault(); window.hide(); }); window.loadURL({{PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title>"))}}); });"""
        );
        await app.App.OpenAsync();
        await app.EvaluateAsync<object>(
            "async ({ session }) => { await session.defaultSession.cookies.set({ url: 'https://app.invalid/', name: 'token', value: 'saved', expirationDate: Date.now() / 1000 + 3600 }); }"
        );

        await app.App.CloseAsync();
        await app.App.OpenAsync();

        Assert.Equal(
            "saved",
            await app.EvaluateAsync<string>(
                "async ({ session }) => (await session.defaultSession.cookies.get({ name: 'token' }))[0]?.value"
            )
        );
    }

    [FactSkipOnWindows]
    public async Task Ends_the_instance_that_app_relaunch_starts_so_no_part_of_the_app_runs_after_close()
    {
        await using var app = await PublicApp.LaunchAsync($$"""app.whenReady().then(() => { {{s_loaded}}; });""");
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");

        await app.EvaluateAsync<object>(
            """
            ({ app: main }) => {
              setTimeout(() => {
                main.relaunch();
                main.exit(0);
              }, 50);
            }
            """
        );
        await PollValueAsync(
            () =>
                LaunchApp
                    .ProcessesOf(app.UserDataDir)
                    .Any(line => line.Trim().StartsWith($"{pid} ", StringComparison.Ordinal)),
            false,
            TimeSpan.FromSeconds(30)
        );
        await app.App.OpenAsync();
        await app.App.CloseAsync();

        Assert.True(await LaunchApp.GoneAsync(app.UserDataDir), "a process of the app is still running");
    }

    [Fact]
    public async Task Keeps_using_the_app_when_the_app_cancels_a_quit_that_it_started_and_app_open_does_not_relaunch_it()
    {
        await using var app = await PublicApp.LaunchAsync($$"""app.whenReady().then(() => { {{s_loaded}}; });""");
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");

        await app.EvaluateAsync<object>(
            "({ app: main }) => { main.once('before-quit', (event) => event.preventDefault()); main.quit(); }"
        );
        await app.App.OpenAsync();

        Assert.Equal("Loaded", await app.Screen.TitleAsync());
        Assert.Equal(pid, await app.EvaluateAsync<int>("() => process.pid"));
    }

    [Fact]
    public async Task Opens_the_app_again_when_its_main_process_is_too_busy_quitting_to_answer()
    {
        await using var app = await PublicApp.LaunchAsync($$"""app.whenReady().then(() => { {{s_loaded}}; });""");
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");

        await app.EvaluateAsync<object>(
            """
            ({ app: main }) => new Promise((resolve) => {
              main.once('before-quit', () => {
                resolve();
                setImmediate(() => {
                  const end = Date.now() + 2_000;
                  while (Date.now() < end);
                });
              });
              setImmediate(() => main.quit());
            })
            """
        );
        await app.App.OpenAsync();

        Assert.NotEqual(pid, await app.EvaluateAsync<int>("() => process.pid"));
    }

    [Fact]
    public async Task Keeps_using_the_app_when_a_webview_guest_closes_itself_and_the_host_keeps_the_guest()
    {
        const string page =
            "<title>Host</title><webview src=\"data:text/html,<title>Guest</title><button onclick='window.close()'>Close</button>\"></webview>";
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false, webPreferences: { webviewTag: true } }).loadURL({{PublicApp.Literal(PublicApp.DataUrl(page))}}));"""
        );
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");
        var guest = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Guest" });

        await guest.GetByRole("button", "Close").TapAsync();
        await DomReads.PollUntilAsync(
            async () => await guest.Members<ElectronScreenMembers>().EvaluateAsync("() => window.closed", null),
            closed => closed is JsonElement { ValueKind: JsonValueKind.True }
        );
        await app.App.OpenAsync();

        Assert.Equal(pid, await app.EvaluateAsync<int>("() => process.pid"));
        Assert.Equal("Host", await app.Screen.TitleAsync());

        await guest.CloseAsync();

        Assert.True(await guest.IsClosedAsync());
    }

    [Theory]
    // quits while its main process is busy
    [InlineData(
        "app.on('window-all-closed', () => { const end = Date.now() + 300; while (Date.now() < end); app.quit(); });",
        "window.close()"
    )]
    // quits while the page is busy before its close reaches the main process
    [InlineData(
        "app.on('window-all-closed', () => app.quit());",
        "setTimeout(() => { const end = Date.now() + 300; while (Date.now() < end); }); window.close()"
    )]
    // ends with app.exit()
    [InlineData("app.on('window-all-closed', () => app.exit(0));", "window.close()")]
    // ends with process.exit()
    [InlineData("app.on('window-all-closed', () => process.exit(0));", "window.close()")]
    public async Task Opens_the_app_again_when_a_tap_closes_its_last_window_and_the_app(string quit, string onclick)
    {
        var page = $"<title>Loaded</title><button onclick=\"{onclick}\">Quit</button>";
        await using var app = await PublicApp.LaunchAsync(
            $"{quit} app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl(page))}));"
        );
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");

        var tapped = "tapped";
        try
        {
            await app.Screen.GetByRole("button", "Quit").TapAsync();
        }
        catch (E2EException error)
        {
            tapped = error.Code;
        }

        await app.App.OpenAsync();

        Assert.Contains(tapped, new[] { "tapped", "ACTION_FAILED" });
        Assert.NotEqual(pid, await app.EvaluateAsync<int>("() => process.pid"));
        Assert.Equal("Loaded", await app.Screen.TitleAsync());
    }
}
