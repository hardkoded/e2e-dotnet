// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;

namespace E2E.WinApp;

public sealed partial class WindowSession
{
    /// <summary>The first window the app showed, which <see cref="OperationContext.FirstScreen"/> names; null once it closed.</summary>
    private long? _first;

    /// <summary>When each open window was first listed, as a rank, so the screens keep the order the windows opened in.</summary>
    private readonly Dictionary<long, int> _ranks = [];

    private int _rank;

    /// <summary>
    /// <c>screens.list</c>: the app's visible top-level windows, the first one first and the rest in the order they were first
    /// listed. The id of a screen is its window handle. A window the app shows as a popup (a menu, a flyout) is one while it is open.
    /// </summary>
    public Task<IReadOnlyList<EngineScreen>> ScreensAsync(OperationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ScreensAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<EngineScreen>> ScreensAsync(CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(cancellationToken).ConfigureAwait(false);
        SeeWindows(windows);
        var active = ActiveWindowOf(windows);
        var first = _first;
        return
        [
            .. windows
                .OrderBy(window => window.Handle == first ? 0 : 1)
                .ThenBy(window => _ranks.TryGetValue(window.Handle, out var rank) ? rank : int.MaxValue)
                .Select(window => new EngineScreen(
                    Id(window.Handle),
                    window.Title ?? "",
                    window.Handle == active,
                    window.Handle == first
                )
                {
                    Location = WinAppSupport.ScreenLocation(_app?.Name, window.Title),
                }),
        ];
    }

    /// <summary><c>screens.activate</c>: reads and acts in the window from now on, rather than the app's main one, until it closes.</summary>
    public async Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        var windows = await WindowsAsync(cancellationToken).ConfigureAwait(false);
        SeeWindows(windows);
        var window = ScreenWindow(id, windows);
        _activeWindow = window.Handle;
        _mainWindow = window.Handle;
        await CommandAsync(
                "screens.activate",
                (driver, token) => driver.ForegroundAsync(window.Handle, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        await SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c>screens.close</c>: closes the window as its close button does. One that already closed is a closed screen.</summary>
    public async Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        var windows = await WindowsAsync(cancellationToken).ConfigureAwait(false);
        SeeWindows(windows);
        var window = ScreenWindow(id, windows);
        await CommandAsync(
                "screens.close",
                (driver, token) => driver.CloseWindowAsync(window.Handle, token),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (_activeWindow == window.Handle)
        {
            _activeWindow = null;
        }

        await SettleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The window a screen names; a window that closed is <c>ACTION_FAILED</c>, never another window in its place.</summary>
    private WindowInfo ScreenWindow(string screen, IReadOnlyList<WindowInfo> windows)
    {
        var handle =
            screen == OperationContext.FirstScreen ? _first
            : long.TryParse(screen, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed
            : null;
        return (handle is { } id ? windows.FirstOrDefault(window => window.Handle == id) : null)
            ?? throw new EngineException(
                EngineErrorCodes.NotActionable,
                $"{(screen == OperationContext.FirstScreen ? "the first screen, the one `screen` stays on," : "the screen")} has closed; context.screens() lists the open ones",
                retryable: false
            );
    }

    /// <summary>The window a key with no screen goes to: the active one, as a fresh listing reads it, else the main one. .NET-only: upstream's <c>press</c> takes the window its caller names.</summary>
    internal async Task<long> ActiveWindowAsync(CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(cancellationToken).ConfigureAwait(false);
        SeeWindows(windows);
        return ActiveWindowOf(windows) ?? MainWindow;
    }

    /// <summary>The window a key goes to: the one a screen names, else the main one.</summary>
    private async Task<long> KeyWindowAsync(string? screen, CancellationToken cancellationToken)
    {
        if (screen is null)
        {
            return MainWindow;
        }

        var windows = await WindowsAsync(cancellationToken).ConfigureAwait(false);
        SeeWindows(windows);
        return ScreenWindow(screen, windows).Handle;
    }

    /// <summary>Takes in one listing: forgets the windows that closed, ranks the new ones, and keeps the first window.</summary>
    private void SeeWindows(IReadOnlyList<WindowInfo> windows)
    {
        var open = windows.Select(window => window.Handle).ToHashSet();
        foreach (var handle in _ranks.Keys.Where(handle => !open.Contains(handle)).ToList())
        {
            _ranks.Remove(handle);
        }

        foreach (
            var window in windows.Where(window => !_ranks.ContainsKey(window.Handle)).OrderBy(window => window.Handle)
        )
        {
            _ranks[window.Handle] = ++_rank;
        }

        if (_first is { } first && !open.Contains(first))
        {
            // The first window closed: it names no window, and the next one the app opens is not the first either.
            _first = null;
        }

        if (_activeWindow is { } active && !open.Contains(active))
        {
            _activeWindow = null;
        }
    }

    /// <summary>The window a call with no screen goes to: the one a test activated while it is open, else the app's main one.</summary>
    private long? ActiveWindowOf(IReadOnlyList<WindowInfo> windows) =>
        windows.FirstOrDefault(window => window.Handle == _activeWindow)?.Handle
        ?? windows.FirstOrDefault(window => window.Handle == _app?.MainWindow)?.Handle
        ?? Largest(windows)?.Handle;

    /// <summary>A launch, an attach, or the end of the app: no window of the last one is known.</summary>
    private void ForgetScreens()
    {
        _activeWindow = null;
        _first = null;
        _ranks.Clear();
    }

    private static string Id(long handle) => handle.ToString(CultureInfo.InvariantCulture);
}
