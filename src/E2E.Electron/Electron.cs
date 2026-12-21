// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Electron.Cdp;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// One window of the running app: a <c>BrowserWindow</c>, a <c>WebContentsView</c>, or a <c>&lt;webview&gt;</c> guest. The same window is the same
/// object for as long as the app runs. Each call is recorded as an <c>electron.window.&lt;method&gt;</c> step. Upstream's <c>ElectronWindow</c>
/// (<c>fixtures.ts</c>); its <c>electron.ts</c> builds the handle.
/// </summary>
internal sealed class ElectronWindow
{
    private readonly Electron _electron;
    private readonly AppWindow _window;

    internal ElectronWindow(Electron electron, AppWindow window)
    {
        _electron = electron;
        _window = window;
    }

    /// <summary>The document's current title, or the OS window's when the document has none. Upstream's <c>title()</c>.</summary>
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("window.title", "", null, ElectronDefault.Action, cancellationToken, operation =>
            _electron.Surface.WindowTitleAsync(_window, operation)
        );

    /// <summary>The page's current URL. Upstream's <c>url()</c>.</summary>
    public Task<string> UrlAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("window.url", "", null, ElectronDefault.Action, cancellationToken, _ =>
            Task.FromResult(_window.Page.Url())
        );

    /// <summary>Whether this is the active window, the one the <c>electron</c> fixture and the agent act on. A test's <c>screen</c> stays on the first window. Upstream's <c>isActive()</c>.</summary>
    public bool IsActive => _electron.Surface.IsActiveWindow(_window);

    /// <summary>Whether the window has closed. Upstream's <c>isClosed()</c>.</summary>
    public bool IsClosed => _window.Page.IsClosed();

    /// <summary>
    /// Runs <paramref name="function"/> in the window's page, with the app's own globals, and returns what it returns, which must be JSON.
    /// <paramref name="function"/> is the source of a function expression, <c>(arg) =&gt; ...</c>: it cannot close over the test's variables, so
    /// pass them as <paramref name="arg"/>. Upstream's <c>evaluate(fn, arg)</c>, whose <c>fn</c> is sent as source text too; C# cannot print a
    /// function's source, so the source is the parameter.
    /// </summary>
    public Task<object?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(function);
        return _electron.RunAsync("window.evaluate", "", null, ElectronDefault.Action, cancellationToken, operation =>
        {
            if (FixtureArguments.HoldsSecret(arg))
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    "window.evaluate cannot take a secret as its argument: fill it into a field with locator.fill"
                );
            }

            return _electron.Surface.EvaluateInWindowAsync(_window, function, arg, operation);
        });
    }

    /// <summary>Reloads the window's document and completes once it has loaded again. Upstream's <c>reload()</c>.</summary>
    public Task ReloadAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("window.reload", "", null, ElectronDefault.Action, cancellationToken, async operation =>
        {
            await _electron.Surface.ReloadWindowAsync(_window, operation).ConfigureAwait(false);
            return true;
        });

    /// <summary>Makes this the active window. Throws <c>ACTION_FAILED</c> when it has closed. Upstream's <c>activate()</c>.</summary>
    public Task ActivateAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("window.activate", "", null, ElectronDefault.Action, cancellationToken, async operation =>
        {
            await _electron.Surface.ActivateWindowAsync(_window, operation).ConfigureAwait(false);
            return true;
        });

    /// <summary>
    /// Closes the window, past any <c>beforeunload</c> guard. When it was the active window, the window that opened it is active again, else the
    /// one active before it. Upstream's <c>close()</c>.
    /// </summary>
    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("window.close", "", null, ElectronDefault.Action, cancellationToken, async operation =>
        {
            await _electron.Surface.CloseWindowAsync(_window, operation).ConfigureAwait(false);
            return true;
        });
}

/// <summary>Keyboard input to the active window, for whatever holds focus there. Upstream's <c>ElectronKeyboard</c>.</summary>
public sealed class ElectronKeyboard
{
    private readonly Electron _electron;

    internal ElectronKeyboard(Electron electron) => _electron = electron;

    /// <summary>
    /// Presses one key, with its modifiers: <c>Escape</c>, <c>ControlOrMeta+A</c>, <c>Shift+Tab</c>. With
    /// <paramref name="native"/>, the key goes through macOS to the active window's OS window, as a keyboard's would, so the
    /// app's menu takes its accelerators and <c>before-input-event</c> sees it; macOS only, with Accessibility permission, and
    /// the window must be shown. Upstream's <c>press(key, { native })</c>, whose option bag is this parameter, as
    /// <see cref="TypeAsync(string, TimeSpan?, CancellationToken)"/> takes <c>delay</c>.
    /// </summary>
    public Task PressAsync(string key, bool native = false, CancellationToken cancellationToken = default)
    {
        var name = PlainText(key, "press");
        return _electron.RunAsync(
            "keyboard.press",
            native ? $"{name} (native)" : name,
            null,
            ElectronDefault.Action,
            cancellationToken,
            async operation =>
            {
                if (native)
                {
                    await _electron.Surface.PressNativeKeyAsync(name, operation).ConfigureAwait(false);
                }
                else
                {
                    await _electron.Surface.PressKeyAsync(name, operation).ConfigureAwait(false);
                }

                return true;
            }
        );
    }

    /// <summary>Holds one key until <see cref="UpAsync(string, CancellationToken)"/>; a held modifier applies to the keys and mouse events after it. Upstream's <c>down</c>.</summary>
    public Task DownAsync(string key, CancellationToken cancellationToken = default) =>
        HoldAsync("down", key, cancellationToken);

    /// <summary>Releases a held key. Upstream's <c>up</c>.</summary>
    public Task UpAsync(string key, CancellationToken cancellationToken = default) =>
        HoldAsync("up", key, cancellationToken);

    /// <summary>
    /// Types plain text key by key, <paramref name="delay"/> apart; a positive delay runs on the test timeout instead of the action timeout.
    /// Upstream's <c>type</c>.
    /// </summary>
    public Task TypeAsync(string text, TimeSpan? delay = null, CancellationToken cancellationToken = default)
    {
        var pause = delay ?? TimeSpan.Zero;
        if (pause < TimeSpan.Zero)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.keyboard.type({ delay }) takes a number of milliseconds"
            );
        }

        var typed = PlainText(text, "type");
        var length = typed.EnumerateRunes().Count();
        // A delay per character can outlast the action timeout: paced typing gets the test's, as upstream's `paced` decides.
        var paced = pause > TimeSpan.Zero;
        return _electron.RunAsync(
            "keyboard.type",
            $"{length} chars",
            null,
            paced ? ElectronDefault.Test : ElectronDefault.Action,
            cancellationToken,
            async operation =>
            {
                await _electron
                    .Surface.InputAsync(
                        "keyboard.type",
                        (window, budget) => Actions.TypeKeysAsync(window, typed, pause, budget),
                        operation
                    )
                    .ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true,
            budget: paced ? EngineStepBudget.Test : EngineStepBudget.Action
        );
    }

    /// <summary>Inserts text as an input method's commit would: input events and no key events. Upstream's <c>insertText</c>.</summary>
    public Task InsertTextAsync(string text, CancellationToken cancellationToken = default)
    {
        var inserted = PlainText(text, "insertText");
        return _electron.RunAsync(
            "keyboard.insertText",
            $"{inserted.EnumerateRunes().Count()} chars",
            null,
            ElectronDefault.Action,
            cancellationToken,
            async operation =>
            {
                await _electron
                    .Surface.InputAsync(
                        "keyboard.insertText",
                        (window, budget) => budget.SendAsync(() => window.Page.Keyboard.InsertTextAsync(inserted)),
                        operation
                    )
                    .ConfigureAwait(false);
                return true;
            }
        );
    }

    /// <summary>Refused: a secret never reaches the keyboard. Fill it into a field with <c>locator.FillAsync</c>. Upstream's <c>plainText</c> refusal of <c>press</c>.</summary>
    public Task PressAsync(Secret key, bool native = false, CancellationToken cancellationToken = default) =>
        throw SecretRefused("press");

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's <c>plainText</c> refusal of <c>down</c>.</summary>
    public Task DownAsync(Secret key, CancellationToken cancellationToken = default) => throw SecretRefused("down");

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's <c>plainText</c> refusal of <c>up</c>.</summary>
    public Task UpAsync(Secret key, CancellationToken cancellationToken = default) => throw SecretRefused("up");

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's <c>plainText</c> refusal of <c>type</c>.</summary>
    public Task TypeAsync(Secret text, TimeSpan? delay = null, CancellationToken cancellationToken = default) =>
        throw SecretRefused("type");

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's <c>plainText</c> refusal of <c>insertText</c>.</summary>
    public Task InsertTextAsync(Secret text, CancellationToken cancellationToken = default) =>
        throw SecretRefused("insertText");

    private static ConfigurationException SecretRefused(string method) =>
        new("POLICY_DENIED", $"context.keyboard.{method} cannot take a secret: fill it into a field with locator.fill");

    private Task HoldAsync(string direction, string key, CancellationToken cancellationToken)
    {
        var name = PlainText(key, direction);
        if (!Input.HasKey(name))
        {
            throw ElectronErrors.Unsupported(
                $"the keyboard has no key {System.Text.Json.JsonSerializer.Serialize(name)}: name a key such as \"Shift\" or \"Enter\", or a character of a US keyboard"
            );
        }

        return _electron.RunAsync(
            $"keyboard.{direction}",
            name,
            null,
            ElectronDefault.Action,
            cancellationToken,
            async operation =>
            {
                await _electron
                    .Surface.InputAsync(
                        $"keyboard.{direction}",
                        (window, budget) =>
                            budget.SendAsync(() =>
                                direction == "down"
                                    ? window.Page.Keyboard.DownAsync(name)
                                    : window.Page.Keyboard.UpAsync(name)
                            ),
                        operation
                    )
                    .ConfigureAwait(false);
                return true;
            }
        );
    }

    private static string PlainText(string? value, string method) =>
        value ?? throw new TestException("INVALID_ARGUMENT", $"context.keyboard.{method} takes a string");
}

/// <summary>Pointer input to the active window, in viewport CSS pixels. Upstream's <c>ElectronMouse</c>.</summary>
public sealed class ElectronMouse
{
    private readonly Electron _electron;

    internal ElectronMouse(Electron electron) => _electron = electron;

    /// <summary>Moves the pointer to a point of the viewport. Upstream's <c>move</c>.</summary>
    public Task MoveAsync(double x, double y, CancellationToken cancellationToken = default)
    {
        Numbers("move(x, y)", x, y);
        return RunAsync("mouse.move", cancellationToken, (window, budget) =>
            budget.SendAsync(() => window.Page.Mouse.MoveAsync(x, y))
        );
    }

    /// <summary>Presses a button where the pointer is; the left one by default. Upstream's <c>down</c>.</summary>
    public Task DownAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
    {
        var pressed = Button(button);
        return RunAsync("mouse.down", cancellationToken, (window, budget) =>
            budget.SendAsync(() => window.Page.Mouse.DownAsync(pressed))
        );
    }

    /// <summary>Releases a button where the pointer is; the left one by default. Upstream's <c>up</c>.</summary>
    public Task UpAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
    {
        var released = Button(button);
        return RunAsync("mouse.up", cancellationToken, (window, budget) =>
            budget.SendAsync(() => window.Page.Mouse.UpAsync(released))
        );
    }

    /// <summary>Scrolls by a wheel turn where the pointer is. Upstream's <c>wheel</c>.</summary>
    public Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default)
    {
        Numbers("wheel(deltaX, deltaY)", deltaX, deltaY);
        return RunAsync("mouse.wheel", cancellationToken, (window, budget) =>
            Actions.SendWheelAsync(budget, window, deltaX, deltaY)
        );
    }

    private Task RunAsync(string label, CancellationToken cancellationToken, Func<AppWindow, Budget, Task> send) =>
        _electron.RunAsync(label, "", null, ElectronDefault.Action, cancellationToken, async operation =>
        {
            await _electron.Surface.InputAsync(label, send, operation).ConfigureAwait(false);
            return true;
        });

    private static MouseButton Button(MouseButton button) =>
        Enum.IsDefined(button)
            ? button
            : throw new TestException(
                "INVALID_ARGUMENT",
                "context.mouse takes { button: 'left' | 'right' | 'middle' }"
            );

    private static void Numbers(string call, params double[] values)
    {
        if (values.Any(value => !double.IsFinite(value)))
        {
            throw new TestException("INVALID_ARGUMENT", $"context.mouse.{call} takes two numbers");
        }
    }
}

/// <summary>
/// The app's menu bar, read and pressed through macOS accessibility with the menus closed, so nothing opens on screen and the
/// app can stay in the background. macOS only, with Accessibility permission. Upstream's <c>ElectronMenu</c> (<c>fixtures.ts</c>);
/// its <c>electron.ts</c> builds the handle.
/// </summary>
public sealed class ElectronMenu
{
    private readonly Electron _electron;

    internal ElectronMenu(Electron electron) => _electron = electron;

    /// <summary>
    /// Every item of the menu bar, with their submenus, from the menu named for the app on. Items macOS adds (in Edit and
    /// Window) are listed too. Hidden items, the system's Apple menu, and an item with no label (a separator, or one showing
    /// only an icon) are not. Upstream's <c>items()</c>.
    /// </summary>
    public Task<IReadOnlyList<ElectronMenuItem>> ItemsAsync(CancellationToken cancellationToken = default) =>
        _electron.RunAsync("menu.items", "", null, ElectronDefault.Action, cancellationToken, operation =>
            _electron.Surface.MenuItemsAsync(operation)
        );

    /// <summary>
    /// Presses the item a path of labels names, one per level from the menu bar down: a string matches a label exactly, a
    /// <see cref="System.Text.RegularExpressions.Regex"/> is tested against it. Waits up to <paramref name="timeout"/>, or else
    /// the action timeout, for the item to be there and enabled, then runs it as choosing it from the open menu does. Fails with
    /// <c>ACTION_FAILED</c> when it never is, and with <c>INVALID_ARGUMENT</c> when a level matches more than one item. Upstream's
    /// <c>click(path, { timeout })</c>, whose options bag is <paramref name="timeout"/>, as <c>WaitForWindowAsync</c> takes its own.
    /// </summary>
    public Task ClickAsync(
        IReadOnlyList<TextMatch> path,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (path is null || path.Count == 0 || path.Any(level => level is null))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.menu.click() takes the item's path from the menu bar down, a string or a RegExp per level: ['File', 'Save']"
            );
        }

        var label = string.Join(" > ", path.Select(Menu.PatternText));
        return _electron.RunAsync(
            "menu.click",
            label,
            timeout,
            ElectronDefault.Action,
            cancellationToken,
            async operation =>
            {
                await _electron.Surface.ClickMenuAsync(path, operation).ConfigureAwait(false);
                return true;
            }
        );
    }
}

/// <summary>Which timeout a fixture call falls back to when its own and the harness's are unset. Upstream's fixture operations pick the action, the assertion, or the test timeout.</summary>
internal enum ElectronDefault
{
    /// <summary>The action timeout.</summary>
    Action,

    /// <summary>The assertion timeout.</summary>
    Assertion,

    /// <summary>The test timeout.</summary>
    Test,
}

/// <summary>
/// The <c>electron</c> fixture: what a test asks of the Electron app itself rather than of a control in a window. Each call is recorded as an
/// <c>electron.&lt;method&gt;</c> step bounded by the action timeout. Upstream's <c>Electron</c> interface (<c>fixtures.ts</c>) and
/// <c>createElectronFixture</c> (<c>electron.ts</c>); the port's fixture is a class, and each method reads the cancellation token of its own call,
/// so a fixture follows a harness from the test body into its teardown.
/// </summary>
internal sealed class Electron
{
    private readonly Func<EngineFixtureContext?> _context;

    /// <summary>One handle per window, so the same window is the same object for as long as the app runs.</summary>
    private readonly ConditionalWeakTable<AppWindow, ElectronWindow> _handles = new();

    internal Electron(ElectronSurface surface, Func<EngineFixtureContext?> context, TimeSpan actionTimeout)
    {
        Surface = surface;
        _context = context;
        ActionTimeout = actionTimeout;
        Keyboard = new ElectronKeyboard(this);
        Mouse = new ElectronMouse(this);
        Menu = new ElectronMenu(this);
        Expect = new RecordedExpectation(this, false);
    }

    /// <summary>The poll of <c>expect(electron)</c> and <c>waitForURL</c>, under <paramref name="signal"/>. Upstream's <c>WindowConditions</c> over the fixture's context.</summary>
    internal WindowConditions Conditions(CancellationToken signal) =>
        new(Surface, E2EDefaults.AssertionTimeout, signal, timeout =>
            Operation(Context?.Operation() ?? OperationContext.Test, timeout, ElectronDefault.Assertion, signal)
        );

    internal ElectronSurface Surface { get; }

    /// <summary>Runs one matcher of <c>expect(electron)</c> as a recorded assertion step. Upstream's <c>EXPECTATION_OPERATIONS</c>, each of kind <c>assertion</c> with its own deadline.</summary>
    internal Task RunAssertionAsync(string api, string label, Func<Task> body) =>
        Context is { } context
            ? context.RunOperationAsync(
                StepKind.Assertion,
                api,
                label,
                async () =>
                {
                    await body().ConfigureAwait(false);
                    return true;
                },
                null,
                EngineStepBudget.None
            )
            : body();

    internal TimeSpan ActionTimeout { get; }

    internal EngineFixtureContext? Context => _context();

    /// <summary>
    /// The matchers of <c>expect(electron)</c>: the active window's URL, title, and one node's class, each polled until the assertion timeout.
    /// Upstream's <c>expect(electron)</c>; the port has no <c>expect</c> to extend, so the matchers are a member of the fixture.
    /// </summary>
    public IElectronExpectation Expect { get; }

    /// <summary>
    /// The directory the app keeps its data in for this test, empty until the app writes to it. It exists before the app is launched, so a test
    /// can put data in it first, or pass it on with <see cref="LaunchAsync"/>'s <c>Env</c>. Upstream's <c>userDataDir</c>.
    /// </summary>
    public string UserDataDir => Surface.DataDirectory();

    /// <summary>Keyboard input to the active window.</summary>
    public ElectronKeyboard Keyboard { get; }

    /// <summary>Pointer input to the active window.</summary>
    public ElectronMouse Mouse { get; }

    /// <summary>The app's menu bar, on macOS.</summary>
    public ElectronMenu Menu { get; }

    /// <summary>
    /// Launches the app fresh, as <c>app.open()</c> does, with arguments and variables of this test's own added to the target's. They stay for
    /// the rest of the test: <c>app.open()</c> and <c>app.restart()</c> launch with them too. Another launch replaces
    /// them; it does not add to them. Upstream's <c>launch</c>.
    /// </summary>
    public Task LaunchAsync(ElectronLaunchOptions? options = null, CancellationToken cancellationToken = default) =>
        RunAsync("launch", "", options?.Timeout, ElectronDefault.Test, cancellationToken, async operation =>
        {
            var checkedOptions = ElectronOptionsResolver.CheckLaunchOptions(
                options?.LaunchArguments,
                options?.Env,
                options?.Cwd,
                Surface.Root
            );
            await Surface
                .LaunchWithAsync(
                    new LaunchExtra(checkedOptions.Args, checkedOptions.Env, checkedOptions.Cwd),
                    operation
                )
                .ConfigureAwait(false);
            return true;
        });

    /// <summary>The active window, the one the <c>electron</c> fixture, <c>expect</c>, and the agent act on. Throws <c>INVALID_STATE</c> when the app has no open window. Upstream's <c>activeWindow()</c>.</summary>
    public ElectronWindow ActiveWindow() => Handle(Surface.ShownWindow());

    /// <summary>
    /// Waits for the active window's URL to match: a string is an absolute URL, never a glob or a path; a <see cref="System.Text.RegularExpressions.Regex"/>
    /// is tested against it. Throws <c>ASSERTION_FAILED</c> after <paramref name="timeout"/>, or else the assertion timeout. Upstream's <c>waitForURL</c>.
    /// </summary>
    public Task WaitForUrlAsync(
        TextMatch url,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "waitForURL",
            url.ToString(),
            timeout,
            ElectronDefault.Assertion,
            cancellationToken,
            async operation =>
            {
                await Conditions(operation.Signal).WaitForUrlAsync(url, timeout).ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true,
            verifies: true
        );

    /// <summary>
    /// Runs <paramref name="fn"/> in the app's main process and returns what it returns, which must be serializable. <paramref name="fn"/> is the
    /// source of a function expression, <c>(electron, arg) =&gt; ...</c>, taking the main process's <c>electron</c> module: it cannot close over the
    /// test's variables, so pass them as <paramref name="arg"/>. Code with the main process's full authority, as trusted as the test itself.
    /// Upstream's <c>evaluate</c>, whose function is sent as source text too; C# cannot print a function's source, so the source is the parameter
    /// (upstream's <c>ElectronMainModule</c> type has no C# counterpart).
    /// </summary>
    public Task<object?> EvaluateAsync(string fn, object? arg = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fn);
        return RunAsync("evaluate", "", null, ElectronDefault.Action, cancellationToken, operation =>
        {
            // A secret handle would reach the main process as its name and purpose, never its value: refused, as every JSON sink refuses one.
            if (FixtureArguments.HoldsSecret(arg))
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    "context.evaluate cannot take a secret as its argument: resolve the value in the test and pass a string, or keep it out of the main process"
                );
            }

            return Surface.EvaluateAsync(fn, arg, operation);
        });
    }

    /// <summary>
    /// The app's open windows, in the order the engine registered them: each once it has a renderer, after it started loading its first page.
    /// This is not strictly load-start order: two windows that start loading at about the same time can come in either order. Upstream's <c>windows()</c>.
    /// </summary>
    public IReadOnlyList<ElectronWindow> Windows() => [.. Surface.OpenWindows().Select(Handle)];

    /// <summary>
    /// Runs a trigger and waits for the window it opens, then returns that window once it is the active one. Throws <c>ACTION_FAILED</c> when no
    /// window opens within <paramref name="timeout"/>, or else the action timeout. Upstream's <c>waitForWindow</c>.
    /// </summary>
    public Task<ElectronWindow> WaitForWindowAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (trigger is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "electron.waitForWindow() takes the function that opens the window"
            );
        }

        return RunAsync("waitForWindow", "", timeout, ElectronDefault.Action, cancellationToken, async operation =>
            Handle(await Surface.WaitForWindowAsync(trigger, operation).ConfigureAwait(false))
        );
    }

    /// <summary>
    /// The first open window whose title or URL matches, waiting for it to open up to <paramref name="timeout"/> or else the action timeout: for
    /// a window the app opens on its own. It does not become active; call <see cref="ElectronWindow.ActivateAsync"/>. Upstream's <c>window</c>.
    /// </summary>
    public Task<ElectronWindow> WindowAsync(
        WindowMatcher which,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (which is null || (which.Title is null && which.Url is null))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "electron.window() takes { title } or { url }; electron.windows() lists every window"
            );
        }

        var label = System.Text.Json.JsonSerializer.Serialize(
            new { title = which.Title?.ToString(), url = which.Url?.ToString() }
        );
        return RunAsync("window", label, timeout, ElectronDefault.Action, cancellationToken, async operation =>
            Handle(await Surface.FindWindowAsync(which, operation).ConfigureAwait(false))
        );
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits for the download it starts to finish, up to <paramref name="timeout"/> or else the action
    /// timeout. It returns the app's own file, which the test reads and may delete; the report keeps a copy of its own as a <c>download</c> artifact. Upstream's <c>waitForDownload</c>.
    /// </summary>
    public Task<ElectronDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (trigger is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.waitForDownload() takes the function that starts the download"
            );
        }

        return RunAsync("waitForDownload", "", timeout, ElectronDefault.Action, cancellationToken, async operation =>
        {
            var file = await Surface.WaitForDownloadAsync(trigger, operation).ConfigureAwait(false);
            return new ElectronDownload(file.Path, file.Path, file.SuggestedFilename);
        });
    }

    /// <summary>
    /// Answers the <c>alert</c> and <c>confirm</c> dialogs the app opens from now on: <see cref="DialogHandler.Accept"/>,
    /// <see cref="DialogHandler.Dismiss"/>, or a function that must call <c>AcceptAsync</c> or <c>DismissAsync</c>. The newest handler wins.
    /// Returns what removes it. A dialog no handler takes is dismissed and fails the test's next step. Upstream's <c>onDialog</c>.
    /// </summary>
    public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default)
    {
        if (handler is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "context.onDialog() takes 'accept', 'dismiss', or a function that answers the dialog"
            );
        }

        return RunAsync("onDialog", "", null, ElectronDefault.Action, cancellationToken, _ =>
        {
            var off = Surface.OnDialog(handler);
            return Task.FromResult<Func<Task>>(() =>
            {
                off();
                return Task.CompletedTask;
            });
        });
    }

    /// <summary>
    /// A locator for a CSS selector in the active window, for an element no role, label, text, or test id names. It matches in the
    /// window's document and in each open shadow root, one root at a time, and never enters a frame. Upstream's <c>locator</c>.
    /// </summary>
    public Locator Locator(string selector)
    {
        return FixtureArguments.SelectorLocator(_context(), selector, "electron.locator()");
    }

    internal ElectronWindow Handle(AppWindow window) => _handles.GetValue(window, key => new ElectronWindow(this, key));

    /// <summary>
    /// Runs one fixture call as a recorded <c>resource</c> step of the attempt, or as it is for a session no test harness started.
    /// <paramref name="ownsTimeout"/> is for a call that sets the budget of its own (upstream's <c>timeout: false</c> operations).
    /// <paramref name="verifies"/> is upstream's <c>verifies: true</c>: a pass verifies the previous <c>agent.act</c>.
    /// </summary>
    internal Task<T> RunAsync<T>(
        string api,
        string label,
        TimeSpan? timeout,
        ElectronDefault fallback,
        CancellationToken cancellationToken,
        Func<OperationContext, Task<T>> body,
        bool ownsTimeout = false,
        bool verifies = false,
        EngineStepBudget? budget = null
    )
    {
        // What only the deprecated alias keeps stays `electron.<method>`; the members flat on the context are `context.<method>`; a window's own are `window.<method>`.
        var name =
            api.StartsWith("window.", StringComparison.Ordinal) ? api
            : api is "waitForWindow" or "window" ? $"electron.{api}"
            : $"context.{api}";
        Time.CheckStepTimeout(timeout, name);
        var context = _context();
        async Task<T> Run()
        {
            var inherited = context?.Operation() ?? OperationContext.Test;
            // The harness's signal and the caller's both end the call; the linked source lives as long as the call does.
            using var linked =
                inherited.Signal.CanBeCanceled
                && cancellationToken.CanBeCanceled
                && inherited.Signal != cancellationToken
                    ? CancellationTokenSource.CreateLinkedTokenSource(inherited.Signal, cancellationToken)
                    : null;
            return await body(Operation(inherited, timeout, fallback, cancellationToken, ownsTimeout, linked))
                .ConfigureAwait(false);
        }

        if (context is null)
        {
            return Run();
        }

        var stepBudget = budget ?? EngineStepBudget.None;
        Declared?.Invoke(name, stepBudget);
        return context.RunOperationAsync(StepKind.Resource, name, label, Run, verifies, stepBudget);
    }

    /// <summary>.NET-only: told each fixture step's name and declared budget as it runs, for a test to assert on (upstream's test wraps the step factory).</summary>
    internal Action<string, EngineStepBudget>? Declared { get; init; }

    /// <summary>The operation of one fixture call: the call's own timeout (0 is none), else the harness's, else the fallback of the call.</summary>
    internal OperationContext Operation(
        OperationContext inherited,
        TimeSpan? timeout,
        ElectronDefault fallback,
        CancellationToken cancellationToken,
        bool ownsTimeout = false,
        CancellationTokenSource? linked = null
    )
    {
        var signal = linked?.Token
            ?? (
                inherited.Signal.CanBeCanceled && !cancellationToken.CanBeCanceled
                    ? inherited.Signal
                    : cancellationToken
            );
        var defaulted = fallback switch
        {
            ElectronDefault.Assertion => E2EDefaults.AssertionTimeout,
            ElectronDefault.Test => TestBudget(),
            _ => ActionTimeout,
        };
        // A call that owns its timeout (a wait, a launch) takes the harness's only for the action default, as upstream's `context.operation()` does.
        var inheritedTimeout = ownsTimeout || fallback != ElectronDefault.Action ? null : inherited.Timeout;
        var budget = timeout is { } own ? (own == TimeSpan.Zero ? Time.Unbounded : own) : inheritedTimeout ?? defaulted;
        return inherited with { Timeout = budget, Signal = signal };
    }

    /// <summary>
    /// The test budget a call falls back to when it declares <c>'test'</c>: the time left in the test, or the action timeout in a session with no
    /// deadline, as upstream's <c>resolvedBudget</c> reads it. Without a harness, the default test timeout.
    /// </summary>
    private TimeSpan TestBudget()
    {
        if (Context?.Root.Engine is not { } engine)
        {
            return E2EDefaults.TestTimeout;
        }

        return engine.BudgetDeadline is { } deadline
            ? engine.OperationWithin(deadline).Timeout ?? engine.ActionTimeout
            : engine.ActionTimeout;
    }
}

/// <summary>
/// <c>expect(electron)</c> with each matcher recorded as an <c>expect.&lt;matcher&gt;</c> assertion step. Upstream declares these in
/// <c>EXPECTATION_OPERATIONS</c> and the harness wraps <c>conditions.expectation()</c>; the port's fixture wraps it itself.
/// </summary>
internal sealed class RecordedExpectation(Electron electron, bool negated) : IElectronExpectation
{
    public IElectronExpectation Not => new RecordedExpectation(electron, !negated);

    public Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null) =>
        Run("toHaveURL", expected, expectation => expectation.ToHaveUrlAsync(expected, options));

    public Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null) =>
        Run("toHaveTitle", expected, expectation => expectation.ToHaveTitleAsync(expected, options));

    public Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null) =>
        Run("toHaveClass", expected, expectation => expectation.ToHaveClassAsync(target, expected, options));

    private Task Run(string matcher, TextMatch expected, Func<IElectronExpectation, Task> call)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return electron.RunAssertionAsync($"expect.{(negated ? "not." : "")}{matcher}", expected.ToString(), () =>
            call(
                electron.Conditions(electron.Context?.Operation().Signal ?? CancellationToken.None).Expectation(negated)
            )
        );
    }
}
