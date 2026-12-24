// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Electron.Tests.Touch;
using E2E.Engine;
using Core = E2E;

namespace E2E.Electron.Tests.ClosingWindow;

/// <summary>
/// Ported from <c>describe('a window closed by its own input on Electron')</c> in upstream's
/// <c>packages/electron/tests/integration/closing-window.test.ts</c>: clicks, checks, and key presses that close their own window, on a real app
/// through the public launch. Upstream's <c>beforeAll</c> prepares the engine once and each test launches from it; the port launches each
/// context itself, from the same app directory.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AWindowClosedByItsOwnInputOnElectronTests : IAsyncLifetime
{
    private const string Opener = """
        <title>Opener</title><button onclick="window.open('popup.html')">Open</button>
        """;

    // Quit keeps its window busy after it asks the app to quit, so the input is still on its way when the app closes the
    // window.
    private const string Popup = """
        <style>body { margin: 0 } button { display: block; border: 0; width: 200px; height: 60px }</style>
        <button onclick="window.close()">CloseOnClick</button>
        <button onmousedown="window.close()">CloseOnMouseDown</button>
        <input type="checkbox" aria-label="CloseOnChange" onchange="window.close()">
        <input type="checkbox" aria-label="RefuseThenClose" onclick="event.preventDefault(); setTimeout(() => window.close(), 300)">
        <input type="checkbox" aria-label="RefuseAndClose" onclick="event.preventDefault(); window.close()">
        <input type="checkbox" aria-label="RevertLater" onclick="window.addEventListener('change', () => { this.checked = !this.checked; window.close(); })">
        <input type="checkbox" aria-label="CheckedCloseOnChange" checked onchange="window.close()">
        <input type="checkbox" aria-label="CloseOnPress" onmousedown="window.close()">
        <div role="checkbox" aria-checked="false" aria-label="CustomCloseOnClick" tabindex="0" onclick="this.setAttribute('aria-checked', 'true'); window.close()">Custom</div>
        <input type="checkbox" aria-label="NavigateOnChange" onchange="location.href = 'opener.html'">
        <input type="checkbox" aria-label="UndoAndClose" onchange="this.checked = false; window.close()">
        <input id="behind" type="checkbox"><label for="behind" onclick="event.preventDefault(); behind.click(); behind.checked = false; window.close()">AcceptBehind</label>
        <div role="checkbox" aria-checked="false" aria-label="SaveAndLeave" tabindex="0" onclick="this.setAttribute('aria-checked', 'true'); this.remove()">Leave</div>
        <input type="checkbox" aria-label="CloseInClickHandler" onclick="window.close()">
        <input aria-label="CloseOnFocus" onfocus="window.close()">
        <div id="shadow"></div>
        <label><input type="checkbox" onchange="window.close()">LabelCloseOnChange</label>
        <input type="radio" aria-label="RadioCloseOnChange" onchange="window.close()">
        <input type="checkbox" aria-label="UndoOnWindow">
        <button onmousedown="quit()" onkeydown="quit()">Quit</button>
        <script>
        addEventListener('keydown', (event) => (event.key === 'Shift' || event.key === 'Escape') && window.close());
        document.getElementById('shadow').attachShadow({ mode: 'open' }).innerHTML = '<input type="checkbox" aria-label="ShadowCloseOnChange" onchange="window.close()">';
        addEventListener('change', (event) => {
          if (event.target.getAttribute('aria-label') !== 'UndoOnWindow') return;
          event.target.checked = false;
          window.close();
        });
        function quit() {
          document.title = 'Quit';
          const end = Date.now() + 1000;
          while (Date.now() < end);
        }
        document.title = 'Popup';
        </script>
        """;

    private const string Main = """
        const { app, BrowserWindow } = require('electron');
        app.on('window-all-closed', () => undefined);
        app.on('web-contents-created', (_event, contents) => contents.on('page-title-updated', (_event, title) => title === 'Quit' && app.quit()));
        app.whenReady().then(() => new BrowserWindow({ show: false, width: 500, height: 400 }).loadFile('opener.html'));
        """;

    private string _directory = "";

    public Task InitializeAsync()
    {
        _directory = Path.Combine(Path.GetTempPath(), "e2e-electron-closing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "main.js"), Main);
        File.WriteAllText(Path.Combine(_directory, "opener.html"), Opener);
        File.WriteAllText(Path.Combine(_directory, "popup.html"), Popup);
        File.WriteAllText(
            Path.Combine(_directory, "package.json"),
            JsonSerializer.Serialize(new { name = "closing-test", main = "main.js" })
        );
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        LaunchApp.RemoveDirectory(_directory);
        return Task.CompletedTask;
    }

    /// <summary>A context on the app, opened as <c>launch(host)</c> and <c>session.app.open()</c> are upstream.</summary>
    private async Task<Core.WindowContext> LaunchAsync()
    {
        var engine = new ElectronEngineAdapter(new ElectronOptions { ExecutablePath = ElectronBinary.Binary() });
        var context = await Core
            .Launch.LaunchAsync<ElectronFixtures>(
                engine,
                new Core.LaunchOptions
                {
                    App = new Core.LaunchApp { AppPath = "." },
                    Cwd = _directory,
                }
            )
            .ConfigureAwait(false);
        try
        {
            await context.App.OpenAsync().ConfigureAwait(false);
            return Assert.IsAssignableFrom<Core.WindowContext>(context);
        }
        catch
        {
            await context.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<WindowScreen> OpenPopupAsync(Core.WindowContext session)
    {
        await session.Screen.GetByRole("button", "Open").ClickAsync();
        return await session.WaitForScreenAsync(new ScreenMatcher { Title = "Popup" });
    }

    private static Task<int> OpenScreensAsync(Core.WindowContext session) =>
        session.ScreensAsync().ContinueWith(listed => listed.Result.Count, TaskScheduler.Default);

    private static async Task PollOneScreenAsync(Core.WindowContext session, string name) =>
        Assert.Equal(
            1,
            await TouchIntegration.PollAsync(() => OpenScreensAsync(session), count => count == 1, because: name)
        );

    /// <summary>
    /// Opens the popup once per input, runs the input on it, and waits until only the opener is left. An input that closes its window can be done
    /// before the window's close reaches the engine, so the popup can still be listed. Upstream's <c>closeWith</c>.
    /// </summary>
    private async Task CloseWithAsync(params (string Name, Func<WindowScreen, Task> Input)[] inputs)
    {
        await using var session = await LaunchAsync();
        foreach (var (name, input) in inputs)
        {
            var popup = await OpenPopupAsync(session);
            await input(popup);
            await PollOneScreenAsync(session, name);
        }
    }

    [Fact]
    public async Task Treats_a_click_or_a_key_press_that_closes_its_own_window_as_done()
    {
        await CloseWithAsync(
            ("click()", popup => popup.GetByRole("button", "CloseOnClick").ClickAsync()),
            ("click() on mousedown", popup => popup.GetByRole("button", "CloseOnMouseDown").ClickAsync()),
            ("dblclick()", popup => popup.GetByRole("button", "CloseOnClick").DblClickAsync()),
            ("click() with Shift", popup =>
                popup
                    .GetByRole("button", "CloseOnClick")
                    .ClickAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] })
            ),
            ("press('Enter')", popup => popup.GetByRole("button", "CloseOnClick").PressAsync("Enter")),
            ("press('Shift+Enter')", popup => popup.GetByRole("button", "CloseOnClick").PressAsync("Shift+Enter")),
            ("keyboard.press('Escape')", popup => popup.Keyboard.PressAsync("Escape")),
            ("keyboard.press('Shift+Enter')", popup => popup.Keyboard.PressAsync("Shift+Enter")),
            ("tapAt() on mousedown", async popup =>
            {
                // waitForScreen can return before the popup commits its page, and a tap at a point waits for nothing.
                await TouchIntegration.PollAsync(
                    () => popup.GetByRole("button", "CloseOnMouseDown").CountAsync(),
                    count => count == 1
                );
                await popup.TapAtAsync(new ScreenPoint(100, 90));
            })
        );
    }

    [Fact]
    public async Task Treats_a_check_or_an_uncheck_whose_change_closes_its_own_window_as_done()
    {
        await CloseWithAsync(
            ("check()", popup => popup.GetByRole("checkbox", "CloseOnChange").CheckAsync()),
            ("uncheck()", popup => popup.GetByRole("checkbox", "CheckedCloseOnChange").UncheckAsync()),
            ("check() closing in its click handler", popup =>
                popup.GetByRole("checkbox", "CloseInClickHandler").CheckAsync()
            ),
            ("check() in a shadow root", popup => popup.GetByRole("checkbox", "ShadowCloseOnChange").CheckAsync()),
            ("check() on its label", popup => popup.GetByText("LabelCloseOnChange").CheckAsync()),
            ("check() on a radio", popup => popup.GetByRole("radio", "RadioCloseOnChange").CheckAsync())
        );
    }

    [Fact]
    public async Task Fails_a_check_whose_box_refuses_the_click_whose_app_undoes_the_change_or_that_is_no_native_box_as_its_window_closes()
    {
        await using var session = await LaunchAsync();
        (string Name, Func<WindowScreen, Task> Check)[] checks =
        [
            ("RefuseAndClose", popup => popup.GetByRole("checkbox", "RefuseAndClose").CheckAsync()),
            ("RefuseThenClose", popup => popup.GetByRole("checkbox", "RefuseThenClose").CheckAsync()),
            ("UndoAndClose", popup => popup.GetByRole("checkbox", "UndoAndClose").CheckAsync()),
            ("UndoOnWindow", popup => popup.GetByRole("checkbox", "UndoOnWindow").CheckAsync()),
            ("RevertLater", popup => popup.GetByRole("checkbox", "RevertLater").CheckAsync()),
            ("CloseOnPress", popup => popup.GetByRole("checkbox", "CloseOnPress").CheckAsync()),
            ("AcceptBehind", popup => popup.GetByText("AcceptBehind").CheckAsync()),
            ("CustomCloseOnClick", popup => popup.GetByRole("checkbox", "CustomCloseOnClick").CheckAsync()),
        ];
        foreach (var (name, check) in checks)
        {
            var popup = await OpenPopupAsync(session);
            var error = await Assert.ThrowsAnyAsync<E2EException>(() => check(popup));
            Assert.True(error.Code == "ACTION_FAILED", $"{name}: {error.Code}: {error.Message}");
            await PollOneScreenAsync(session, name);
        }
    }

    [Fact]
    public async Task Checks_a_custom_box_that_removes_itself_as_its_app_saves_it_with_no_error_in_the_app()
    {
        await using var session = await LaunchAsync();
        var popup = await OpenPopupAsync(session);
        await popup.GetByRole("checkbox", "SaveAndLeave").CheckAsync();
        Assert.Equal(0, await popup.GetByRole("checkbox", "SaveAndLeave").CountAsync());
        Assert.Empty(await session.App.Errors.SnapshotAsync());
    }

    [Fact]
    public async Task Checks_a_box_whose_change_navigates_its_window_without_waiting_for_the_window_to_close()
    {
        await using var session = await LaunchAsync();
        var popup = await OpenPopupAsync(session);
        await popup
            .GetByRole("checkbox", "NavigateOnChange")
            .CheckAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(500) });
        await TouchIntegration.PollAsync(() => popup.GetByRole("button", "Open").CountAsync(), count => count == 1);
    }

    [Fact]
    public async Task Fails_a_key_press_on_a_window_that_the_input_before_it_closed()
    {
        await using var session = await LaunchAsync();
        var popup = await session.WaitForScreenAsync(() => session.Screen.GetByRole("button", "Open").ClickAsync());
        await popup.GetByRole("button", "CloseOnClick").ClickAsync();
        // Before the engine hears the window closed, the press finds it closing; after, it finds the screen gone.
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => popup.Keyboard.PressAsync("a"));
        Assert.True(
            (
                error.Code == "APP_NOT_OPEN"
                && error.Message.Contains("the window closed before the input was sent", StringComparison.Ordinal)
            )
                || (
                    error.Code == "ACTION_FAILED"
                    && error.Message.Contains("the screen has closed", StringComparison.Ordinal)
                ),
            $"{error.Code}: {error.Message}"
        );
    }

    [Fact]
    public async Task Fails_a_key_press_whose_element_closes_its_window_as_it_takes_focus_before_the_key_is_sent()
    {
        await using var session = await LaunchAsync();
        var popup = await OpenPopupAsync(session);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            popup.GetByRole("textbox", "CloseOnFocus").PressAsync("a")
        );
        Assert.Equal("ACTION_FAILED", error.Code);
    }

    [Fact]
    public async Task Fails_a_click_or_a_key_press_whose_app_quits_under_it()
    {
        (string Name, Func<WindowScreen, Task> Input)[] inputs =
        [
            ("click()", popup => popup.GetByRole("button", "Quit").ClickAsync()),
            ("press('Enter')", popup => popup.GetByRole("button", "Quit").PressAsync("Enter")),
        ];
        foreach (var (name, input) in inputs)
        {
            await using var session = await LaunchAsync();
            var popup = await OpenPopupAsync(session);
            var error = await Assert.ThrowsAnyAsync<E2EException>(() => input(popup));
            Assert.True(error.Code == "ACTION_FAILED", $"{name}: {error.Code}: {error.Message}");
        }
    }
}
