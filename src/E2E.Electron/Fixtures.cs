// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// One item of the app's menu bar, as <see cref="ElectronMenu.ItemsAsync"/> reads it. Upstream's <c>ElectronMenuItem</c> in
/// <c>fixtures.ts</c>. A <see cref="Shortcut"/> or <see cref="Submenu"/> the item does not have is null, as upstream leaves the
/// property out.
/// </summary>
/// <param name="Label">The item's label.</param>
/// <param name="Enabled">Whether the item is enabled.</param>
/// <param name="Checked">Whether the item shows a mark: a checkbox or radio item that is checked, or, in the Window menu macOS adds, its own mark on a window. Electron updates the mark up to a second after a click changed it: poll for it with <c>Expect.Poll</c>.</param>
/// <param name="Shortcut">
/// Its accelerator as <c>screen.keyboard.press(shortcut, new ElectronPressOptions { Native = true })</c> presses it, in the <c>press</c> grammar such as
/// <c>Shift+Meta+D</c>; null for a key a native press cannot press: <c>+</c>, shifted punctuation such as <c>?</c>, a character
/// this Mac's keyboard layout has no unshifted key for, a shortcut that needs the Fn key, and one that quits, logs out, or
/// force-quits, such as <c>Meta+Q</c>.
/// </param>
/// <param name="Submenu">The items of its submenu; null for an item that runs something.</param>
public sealed record ElectronMenuItem(
    string Label,
    bool Enabled,
    bool Checked,
    string? Shortcut = null,
    IReadOnlyList<ElectronMenuItem>? Submenu = null
);

/// <summary>The options of an <c>expect(screen)</c> matcher of an Electron window: how long it polls. Upstream's inline <c>{ timeout }</c> option bag.</summary>
public record ElectronExpectOptions
{
    /// <summary>How long to poll, instead of the assertion timeout. Zero polls until the step's own end.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>The options of <c>toHaveURL</c>. Upstream's inline <c>{ ignoreCase, timeout }</c> option bag.</summary>
public sealed record ElectronUrlExpectOptions : ElectronExpectOptions
{
    /// <summary>Whether the comparison ignores case.</summary>
    public bool? IgnoreCase { get; init; }
}

/// <summary>
/// The window assertions of <c>expect(screen)</c> on an Electron target, read with
/// <c>Expect.Of&lt;IElectronExpectation&gt;(screen.Members&lt;ElectronScreenMembers&gt;())</c>, each polled until the assertion timeout or <c>Timeout</c>
/// on that screen's window. Upstream's <c>ElectronExpectation</c> in <c>fixtures.ts</c>; the C# name takes the interface prefix.
/// </summary>
public interface IElectronExpectation
{
    /// <summary>The same matchers, negated.</summary>
    IElectronExpectation Not { get; }

    /// <summary>The window's URL: a string is an absolute URL, compared as one; a regular expression is tested against it.</summary>
    Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null);

    /// <summary>The window's title, the document's or else the OS window's.</summary>
    Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null);

    /// <summary>The <c>class</c> attribute of the one node <paramref name="target"/> matches: a string is the whole class list, a regular expression is tested against it.</summary>
    Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null);
}

/// <summary>
/// The app of an Electron target, what <c>App.Members&lt;ElectronApp&gt;()</c> reads: the directory it keeps its data in, its menu bar, and code run
/// in its main process. Each async call is an <c>app.&lt;method&gt;</c> step. Upstream's <c>ElectronApp</c> (<c>fixtures.ts</c>), whose
/// <c>open</c> and <c>close</c> are the core app's, with <see cref="ElectronAppOpenOptions"/>.
/// </summary>
public sealed class ElectronApp
{
    private readonly Func<string> _userDataDir;
    private readonly Func<string, object?, CancellationToken, Task<object?>> _evaluate;

    internal ElectronApp(
        Func<string> userDataDir,
        ElectronMenu menu,
        Func<string, object?, CancellationToken, Task<object?>> evaluate
    )
    {
        _userDataDir = userDataDir;
        Menu = menu;
        _evaluate = evaluate;
    }

    /// <summary>
    /// The directory the app keeps its data in for this context, empty until the app writes to it. It exists before the app is launched, so a test
    /// can put data in it first, or pass it on with <see cref="ElectronAppOpenOptions.Env"/>. Upstream's <c>userDataDir</c>.
    /// </summary>
    public string UserDataDir => _userDataDir();

    /// <summary>The app's menu bar, on macOS.</summary>
    public ElectronMenu Menu { get; }

    /// <summary>
    /// Runs <paramref name="function"/> in the app's main process and returns what it returns, which must be serializable. <paramref name="function"/> is the
    /// source of a function expression, <c>(electron, arg) =&gt; ...</c>, taking the main process's <c>electron</c> module: it cannot close over the
    /// test's variables, so pass them as <paramref name="arg"/>. Code with the main process's full authority, as trusted as the test itself.
    /// Upstream's <c>evaluate</c>, whose function is sent as source text too; C# cannot print a function's source, so the source is the parameter
    /// (upstream's <c>ElectronMainModule</c> type has no C# counterpart).
    /// </summary>
    public Task<object?> EvaluateAsync(
        string function,
        object? arg = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(function);
        return _evaluate(function, arg, cancellationToken);
    }
}

/// <summary>
/// The app's menu bar, read and pressed through macOS accessibility with the menus closed, so nothing opens on screen and the
/// app can stay in the background. macOS only, with Accessibility permission. Upstream's <c>ElectronMenu</c> (<c>fixtures.ts</c>);
/// its <c>electron.ts</c> builds the handle.
/// </summary>
public sealed class ElectronMenu
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<ElectronMenuItem>>> _items;
    private readonly Func<IReadOnlyList<TextMatch>, TimeSpan?, CancellationToken, Task> _click;

    internal ElectronMenu(
        Func<CancellationToken, Task<IReadOnlyList<ElectronMenuItem>>> items,
        Func<IReadOnlyList<TextMatch>, TimeSpan?, CancellationToken, Task> click
    )
    {
        _items = items;
        _click = click;
    }

    /// <summary>
    /// Every item of the menu bar, with their submenus, from the menu named for the app on. Items macOS adds (in Edit and
    /// Window) are listed too. Hidden items, the system's Apple menu, and an item with no label (a separator, or one showing
    /// only an icon) are not. Upstream's <c>items()</c>.
    /// </summary>
    public Task<IReadOnlyList<ElectronMenuItem>> ItemsAsync(CancellationToken cancellationToken = default) =>
        _items(cancellationToken);

    /// <summary>
    /// Presses the item a path of labels names, one per level from the menu bar down: a string matches a label exactly, a
    /// <see cref="System.Text.RegularExpressions.Regex"/> is tested against it. Waits up to <paramref name="timeout"/>, or else
    /// the action timeout, for the item to be there and enabled, then runs it as choosing it from the open menu does. Fails with
    /// <c>ACTION_FAILED</c> when it never is, and with <c>INVALID_ARGUMENT</c> when a level matches more than one item. Upstream's
    /// <c>click(path, { timeout })</c>, whose options bag is <paramref name="timeout"/>.
    /// </summary>
    public Task ClickAsync(
        IReadOnlyList<TextMatch> path,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _click(path, timeout, cancellationToken);
}

/// <summary>
/// What an Electron target adds to its <c>context</c>, read with <c>context.Members&lt;ElectronContextMembers&gt;()</c>: the dialogs and downloads the
/// windows of one context share. Each call is a <c>context.&lt;method&gt;</c> step. Upstream's <c>ElectronContextMembers</c> (<c>fixtures.ts</c>);
/// upstream copies these onto <c>context</c>, which a C# object cannot take at run time.
/// </summary>
public sealed class ElectronContextMembers
{
    private readonly Func<Func<Task>, TimeSpan?, CancellationToken, Task<ElectronDownload>> _waitForDownload;
    private readonly Func<DialogHandler, CancellationToken, Task<Func<Task>>> _onDialog;

    internal ElectronContextMembers(
        Func<Func<Task>, TimeSpan?, CancellationToken, Task<ElectronDownload>> waitForDownload,
        Func<DialogHandler, CancellationToken, Task<Func<Task>>> onDialog
    )
    {
        _waitForDownload = waitForDownload;
        _onDialog = onDialog;
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits for the download it starts to finish, up to <paramref name="timeout"/> or else the action
    /// timeout. It returns the app's own file, which the test reads and may delete; the report keeps a copy of its own as a <c>download</c> artifact. Upstream's <c>waitForDownload</c>.
    /// </summary>
    public Task<ElectronDownload> WaitForDownloadAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _waitForDownload(trigger, timeout, cancellationToken);

    /// <summary>
    /// Answers the <c>alert</c> and <c>confirm</c> dialogs the app opens from now on: <see cref="DialogHandler.Accept"/>,
    /// <see cref="DialogHandler.Dismiss"/>, or a function that must call <c>AcceptAsync</c> or <c>DismissAsync</c>. The newest handler wins.
    /// Returns what removes it. A dialog no handler takes is dismissed and fails the test's next step. Upstream's <c>onDialog</c>.
    /// </summary>
    public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default) =>
        _onDialog(handler, cancellationToken);
}

/// <summary>
/// What <c>context.Metadata</c> names about the app an Electron context runs: the versions the app's last launch reported, else the
/// installed binary's. Upstream's <c>ElectronMetadata</c> (<c>electron/fixtures.ts</c>).
/// </summary>
public sealed class ElectronMetadata
{
    private readonly Func<IReadOnlyDictionary<string, string>> _info;

    internal ElectronMetadata(Func<IReadOnlyDictionary<string, string>> info) => _info = info;

    /// <summary>The Electron version, such as <c>39.2.0</c>; <see langword="null"/> when it is not known yet.</summary>
    public string? Version => Fact("electron");

    /// <summary>The Chromium version the app runs; <see langword="null"/> before the app first launched.</summary>
    public string? Chromium => Fact("chromium");

    private string? Fact(string name) => _info().TryGetValue(name, out var value) && value.Length > 0 ? value : null;
}

/// <summary>What <c>screen.Keyboard.PressAsync</c> takes on an Electron window. Upstream's <c>ElectronPressOptions</c> (<c>fixtures.ts</c>).</summary>
public sealed class ElectronPressOptions : ActionOptions
{
    /// <summary>
    /// Sends the key through the operating system to the window, as a keyboard does, so the app's menu takes its accelerators and
    /// <c>before-input-event</c> sees the key. macOS only, with Accessibility permission. The window must be shown and be the app's key window.
    /// With the app in the background, only the menu takes the key.
    /// </summary>
    public bool Native { get; init; }
}

/// <summary>What <c>screen.Keyboard.TypeAsync</c> takes on an Electron window. Upstream's <c>ElectronTypeOptions</c> (<c>fixtures.ts</c>).</summary>
public sealed class ElectronTypeOptions : ActionOptions
{
    /// <summary>The wait between keys. Default: none.</summary>
    public TimeSpan? Delay { get; init; }
}

/// <summary>
/// What <c>App.OpenAsync(options)</c> takes on an Electron target: arguments and variables of the test's own over the target's for one launch. A
/// running app refuses them without <c>Restart</c>. The next launch uses the target's defaults. Upstream's <c>ElectronAppOpenOptions</c>.
/// </summary>
public record ElectronAppOpenOptions : AppOpenOptions
{
    /// <summary>Arguments after the target's <c>app.launchArguments</c>: the app's own switches and Chromium's.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Variables over the engine's <c>env</c>. Never <c>ELECTRON_RUN_AS_NODE</c> or <c>NODE_OPTIONS</c>.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; init; }

    /// <summary>The directory the app's process starts in, over the engine's <c>cwd</c>: absolute, or relative to the project root.</summary>
    public string? Cwd { get; init; }
}
