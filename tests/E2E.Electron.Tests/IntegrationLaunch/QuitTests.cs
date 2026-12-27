// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('closing the app')</c> in upstream's <c>packages/electron/tests/integration/app-lifecycle.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class QuitTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    [Fact]
    public async Task Quits_the_app_through_its_own_quit_handlers_and_kills_one_that_refuses_to_go()
    {
        var polite = _launch.AppWith(
            $$"""app.on('will-quit', () => require('node:fs').writeFileSync(require('node:path').join(__dirname, 'quit-handled'), '1')); app.whenReady().then(() => { {{Loaded}}; });"""
        );
        await polite.LaunchAsync();
        await polite.App.QuitAsync(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        Assert.Empty(LaunchApp.ProcessesOf(polite.Directory));
        Assert.True(File.Exists(Path.Combine(polite.Directory, "quit-handled")));

        var stubborn = _launch.AppWith(
            $$"""app.on('before-quit', (event) => event.preventDefault()); app.whenReady().then(() => { {{Loaded}}; });"""
        );
        await stubborn.LaunchAsync();
        var started = DateTime.UtcNow;
        await stubborn.App.QuitAsync(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(300));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
        Assert.True(await LaunchApp.GoneAsync(stubborn.Directory));
    }

    [Fact]
    public async Task Recognizes_a_quit_veto_registered_after_launch()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Loaded}}; });""");
        await app.LaunchAsync();
        await app.App.EvaluateAsync(
            "({ app: main }) => { main.once('before-quit', (event) => event.preventDefault()); main.quit(); }",
            null
        );
        using var budget = new global::E2E.Electron.Budget(
            Operation(TimeSpan.FromSeconds(2), CancellationToken.None),
            "app.open"
        );
        await app.App.WaitForPendingExitAsync(budget);
        Assert.True(app.App.Running);
        var quitting = await app.App.EvaluateAsync("() => Reflect.get(globalThis, Symbol.for('e2e.quitting'))", null);
        Assert.Equal("false", JsonSerializer.Serialize(quitting));
    }

    [Fact]
    public async Task Notices_an_app_that_quits_on_its_own_and_says_how()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Loaded}}; });""");
        await app.LaunchAsync();
        await app.App.EvaluateAsync("({ app: main }) => void setTimeout(() => main.exit(4), 20)", null);
        // The engine reports the app gone once its process has ended, and on Windows a process that called `app.exit()`
        // takes its time to: half a second on a CI runner, and over a second on a busy one. The default second is under that.
        await PollValueAsync(() => app.App.Running, false, TimeSpan.FromSeconds(10));
        Assert.Empty(app.Windows.Open());
        Assert.Matches(@"quit on its own with exit code 4", app.App.NotRunning().Message);
    }

    [Fact]
    public async Task Closes_one_window_past_its_beforeunload_guard()
    {
        var app = _launch.AppWith(
            $$"""app.whenReady().then(() => { {{Loaded}}; new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Guarded</title><script>onbeforeunload = (event) => event.preventDefault()</script>'); });"""
        );
        await app.LaunchAsync();
        // Launch can finish when the first window loads, before the second installs its guard.
        await PollValueAsync(() => app.Windows.Open().Count(window => window.Page.HasLoaded), 2);
        var guarded = app
            .Windows.Open()
            .First(window => window.Page.Url().Contains("Guarded", StringComparison.Ordinal));
        // Chromium honours the guard only in a page its user has acted in; then an ordinary close is held back.
        await guarded.Page.Mouse.ClickAsync(10, 10);
        await app.App.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows().find((window) => window.getTitle() === 'Guarded')?.close()",
            null
        );
        await Task.Delay(300);
        Assert.False(guarded.Page.IsClosed());
        await app.App.CloseWindowAsync(guarded.Page);
        Assert.True(guarded.Page.IsClosed());
        Assert.Single(app.Windows.Open());
    }

    [Fact]
    public async Task Does_not_reload_past_a_beforeunload_guard_and_keeps_the_document()
    {
        var app = _launch.AppWith(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Guarded</title><script>onbeforeunload = (event) => event.preventDefault()</script>'));"
        );
        await app.LaunchAsync();
        await PollValueAsync(() => app.Windows.Open().Count, 1);
        var guarded = app.Windows.Open()[0];
        // Electron cancels the unload with no JavaScript dialog unless the app handles will-prevent-unload, so nothing accepts it.
        await guarded.Page.Mouse.ClickAsync(10, 10);
        await guarded.Page.EvaluateInPageAsync("() => { globalThis.marker = 1; }", null);
        var operation = new OperationContext(OperationOrigin.Test)
        {
            Signal = CancellationToken.None,
            Timeout = TimeSpan.FromSeconds(30),
            RunId = "run",
            AttemptId = "attempt",
        };
        using var budget = new E2E.Electron.Budget(operation, "window.reload");
        var reloaded = guarded
            .Page.ReloadAsync(budget, operation.Signal)
            .ContinueWith(task => task.IsCompletedSuccessfully ? "reloaded" : "closed", TaskScheduler.Default);
        var first = await Task.WhenAny(reloaded, Task.Delay(1500).ContinueWith(_ => "held", TaskScheduler.Default));
        Assert.Equal("held", await first);
        var marker = await guarded.Page.EvaluateInPageAsync("() => globalThis.marker ?? null", null);
        Assert.Equal(1, ((JsonElement)marker!).GetInt32());
    }
}
