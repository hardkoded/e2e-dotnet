// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('dialogs')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class DialogsTests : IAsyncDisposable
{
    private const string Loaded = LaunchApp.Loaded;
    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    private const string Asking =
        "new BrowserWindow({ show: false }).loadURL('data:text/html,<title>Asking</title><script>setTimeout(() => { alert(\"Heads up\"); document.title = String(confirm(\"Sure?\")); }, 50)</script>')";

    [Fact]
    public async Task Dismisses_a_dialog_nothing_answers_and_holds_it_as_the_failure_of_the_next_step()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Asking}}; });""");
        await app.LaunchAsync();
        await PollAsync(() => app.Windows.Require().Page.TitleAsync(), "false");
        var taken = app.Dialogs.Take();
        Assert.Equal("INVALID_STATE", Assert.IsAssignableFrom<E2EException>(taken).Code);
        Assert.Matches(@"^unhandled alert dialog: Heads up; answer it with electron\.onDialog", taken!.Message);
        // Once: the step after the one it failed goes on.
        Assert.Null(app.Dialogs.Take());
    }

    [Fact]
    public async Task Answers_every_dialog_as_the_newest_handler_says_until_it_is_removed()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Asking}}; });""");
        app.Dialogs.Add(DialogHandler.Dismiss);
        var seen = new List<string>();
        var off = app.Dialogs.Add(
            (Func<Dialog, Task>)(
                async dialog =>
                {
                    seen.Add($"{dialog.Type.ToString().ToLowerInvariant()}: {dialog.Message}");
                    await dialog.AcceptAsync();
                }
            )
        );
        await app.LaunchAsync();
        await PollAsync(() => app.Windows.Require().Page.TitleAsync(), "true");
        Assert.Equal(["alert: Heads up", "confirm: Sure?"], seen);
        Assert.Null(app.Dialogs.Take());
        off();
        await EvaluateRawAsync(
            app.Windows.Require(),
            new { expression = "document.title = String(confirm(\"Again?\"))" }
        );
        Assert.Equal("false", await app.Windows.Require().Page.TitleAsync());
        Assert.Null(app.Dialogs.Take());
    }

    [Fact]
    public async Task Dismisses_a_dialog_its_handler_leaves_open_or_throws_on_and_fails_the_next_step()
    {
        var app = _launch.AppWith($$"""app.whenReady().then(() => { {{Asking}}; });""");
        var off = app.Dialogs.Add((Func<Dialog, Task>)(_ => Task.CompletedTask));
        await app.LaunchAsync();
        await PollAsync(() => app.Windows.Require().Page.TitleAsync(), "false");
        var left = app.Dialogs.Take();
        Assert.Equal("INVALID_STATE", Assert.IsAssignableFrom<E2EException>(left).Code);
        Assert.Matches(@"returned without calling accept or dismiss for alert dialog: Heads up", left!.Message);
        off();
        app.Dialogs.Add((Func<Dialog, Task>)(_ => throw new InvalidOperationException("boom")));
        await EvaluateRawAsync(
            app.Windows.Require(),
            new { expression = "document.title = String(confirm(\"Again?\"))" }
        );
        Assert.Equal("false", await app.Windows.Require().Page.TitleAsync());
        var thrown = app.Dialogs.Take();
        Assert.Equal("ENGINE_FAILURE", Assert.IsAssignableFrom<E2EException>(thrown).Code);
        Assert.Equal("dialog handler failed: boom", thrown!.Message);
    }
}
