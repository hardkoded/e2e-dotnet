// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Desktop;

/// <summary>
/// One window of the running app. The same window is the same object for as long as it stays open. Its reads ask the OS, so each is a task.
/// Upstream's <c>DesktopWindow</c> (<c>desktop.ts</c>); each call is recorded as a <c>window.&lt;method&gt;</c> step.
/// </summary>
internal sealed class DesktopWindow
{
    private readonly Desktop _desktop;
    private readonly string _id;

    internal DesktopWindow(Desktop desktop, string id)
    {
        _desktop = desktop;
        _id = id;
    }

    /// <summary>The window's current title. Throws <c>ACTION_FAILED</c> when it has closed. Upstream's <c>title()</c>.</summary>
    public Task<string> TitleAsync(CancellationToken cancellationToken = default) =>
        _desktop.RunAsync("window.title", "", null, cancellationToken, async operation =>
        {
            var window = await _desktop.ReadAsync(_id, operation).ConfigureAwait(false);
            return window?.Title
                ?? throw new TestException(
                    "ACTION_FAILED",
                    "the window has closed; desktop.windows() lists the open ones"
                );
        });

    /// <summary>Whether this is the active window, the one the <c>desktop</c> fixture and the agent act on. A test's <c>screen</c> stays on the app's first window. Upstream's <c>isActive()</c>.</summary>
    public Task<bool> IsActiveAsync(CancellationToken cancellationToken = default) =>
        _desktop.RunAsync("window.isActive", "", null, cancellationToken, async operation =>
            (await _desktop.ReadAsync(_id, operation).ConfigureAwait(false))?.Active == true
        );

    /// <summary>Whether the window has closed. Upstream's <c>isClosed()</c>.</summary>
    public Task<bool> IsClosedAsync(CancellationToken cancellationToken = default) =>
        _desktop.RunAsync("window.isClosed", "", null, cancellationToken, async operation =>
            await _desktop.ReadAsync(_id, operation).ConfigureAwait(false) is null
        );

    /// <summary>
    /// Makes this the active window, whichever window has focus, until it closes or the app quits. Throws <c>ACTION_FAILED</c> when it has closed.
    /// Upstream's <c>activate()</c>.
    /// </summary>
    public Task ActivateAsync(CancellationToken cancellationToken = default) =>
        _desktop.RunAsync("window.activate", "", null, cancellationToken, async operation =>
        {
            await _desktop.Surface.ActivateWindowAsync(_id, operation).ConfigureAwait(false);
            return true;
        });

    /// <summary>
    /// Closes the window as its close button does. When it was the active window, <c>screen</c> reads the focused window again. Throws
    /// <c>ACTION_FAILED</c> when the window has no close button or stays open, as one that asks to save its changes does: its button was pressed.
    /// Upstream's <c>close()</c>.
    /// </summary>
    public Task CloseAsync(CancellationToken cancellationToken = default) =>
        _desktop.RunAsync("window.close", "", null, cancellationToken, async operation =>
        {
            await _desktop.Surface.CloseWindowAsync(_id, operation).ConfigureAwait(false);
            return true;
        });
}

/// <summary>
/// Which window <see cref="Desktop.WindowAsync"/> finds: the first whose title matches, a string exactly or a <see cref="System.Text.RegularExpressions.Regex"/>.
/// Upstream's <c>WindowMatcher</c>, whose <c>title: string | RegExp</c> is split in two here (.NET-only); set one.
/// </summary>
internal sealed record WindowMatcher
{
    /// <summary>The exact title.</summary>
    public string? Title { get; init; }

    /// <summary>A pattern the title matches.</summary>
    public System.Text.RegularExpressions.Regex? TitlePattern { get; init; }
}

/// <summary>The keyboard of the <c>desktop</c> fixture, for whatever has focus in the active window. Upstream's <c>Desktop.keyboard</c>.</summary>
public sealed class DesktopKeyboard
{
    private readonly Desktop _desktop;

    internal DesktopKeyboard(Desktop desktop) => _desktop = desktop;

    /// <summary>
    /// Presses one key, or a combo such as <c>ControlOrMeta+2</c>: for an app with no control that takes keyboard focus. Without
    /// <c>PhysicalInput</c> the active window must be the app's key window. Upstream's <c>keyboard.press</c>.
    /// </summary>
    public Task PressAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _desktop.RunAsync("context.keyboard.press", key, null, cancellationToken, async operation =>
        {
            await _desktop.Surface.PressKeyAsync(key, operation).ConfigureAwait(false);
            return true;
        });
    }

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's refusal of <c>keyboard.press</c> in <c>core/internal/keys.ts</c>.</summary>
    public Task PressAsync(Secret key, CancellationToken cancellationToken = default) => throw SecretRefused("press");

    /// <summary>Refused: a secret never reaches the keyboard. Upstream's refusal of <c>keyboard.type</c> in <c>core/internal/keys.ts</c>.</summary>
    public Task TypeAsync(Secret text, CancellationToken cancellationToken = default) => throw SecretRefused("type");

    /// <summary>Types text into the focused field, key by key. Upstream's <c>keyboard.type</c>.</summary>
    public Task TypeAsync(string text, CancellationToken cancellationToken = default)
    {
        if (text is null)
        {
            throw new ConfigurationException("INVALID_ARGUMENT", "context.keyboard.type() takes the text to type");
        }

        return _desktop.RunAsync(
            "context.keyboard.type",
            $"{text.Length} chars",
            null,
            cancellationToken,
            async operation =>
            {
                await _desktop.Surface.TypeTextAsync(text, false, operation).ConfigureAwait(false);
                return true;
            }
        );
    }

    private static ConfigurationException SecretRefused(string method) =>
        new("POLICY_DENIED", $"context.keyboard.{method} cannot take a secret: fill it into a field with locator.fill");
}

/// <summary>
/// The <c>desktop</c> fixture: what a test asks of the desktop itself rather than of a control on screen. Each call is recorded as a
/// <c>desktop.&lt;method&gt;</c> step bounded by the action timeout. Upstream's <c>Desktop</c> interface and <c>createDesktopFixture</c> in
/// <c>desktop.ts</c>; the port's fixture is a class, and each method reads the cancellation token of its own call, so a fixture follows a harness
/// from the test body into its teardown.
/// </summary>
internal sealed class Desktop
{
    /// <summary>How long before a step's end a wait for a window gives up, at most. Upstream's <c>WAIT_MARGIN_MS</c>.</summary>
    private const int WaitMarginMs = 250;

    private readonly Func<EngineFixtureContext?> _context;
    private readonly TimeSpan _actionTimeout;

    /// <summary>One handle per window id, which the window server gives to no other window while this one is open.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DesktopWindow> _handles = new(
        StringComparer.Ordinal
    );

    internal Desktop(DesktopSurface surface, Func<EngineFixtureContext?> context, TimeSpan actionTimeout)
    {
        Surface = surface;
        _context = context;
        _actionTimeout = actionTimeout;
        Keyboard = new DesktopKeyboard(this);
    }

    internal DesktopSurface Surface { get; }

    /// <summary>The OS the app runs on: <c>macos</c> or <c>windows</c>.</summary>
    public string Platform => Surface.Platform;

    /// <summary>The keyboard, for whatever has focus in the active window.</summary>
    public DesktopKeyboard Keyboard { get; }

    /// <summary>The app's open windows.</summary>
    public Task<IReadOnlyList<DesktopWindow>> WindowsAsync(CancellationToken cancellationToken = default) =>
        RunAsync("desktop.windows", "", null, cancellationToken, async operation =>
        {
            var windows = await Surface.WindowsAsync(operation.Fresh()).ConfigureAwait(false);
            return (IReadOnlyList<DesktopWindow>)[.. windows.Select(window => Handle(window.Id))];
        });

    /// <summary>
    /// Runs a trigger and waits for the window it opens, then returns that window once it is the active one. Throws <c>ACTION_FAILED</c> when no
    /// window opens within <paramref name="timeout"/>, or else the action timeout. Upstream's <c>waitForWindow</c>.
    /// </summary>
    public Task<DesktopWindow> WaitForWindowAsync(
        Func<Task> trigger,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (trigger is null)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "desktop.waitForWindow() takes the function that opens the window"
            );
        }

        return RunAsync("desktop.waitForWindow", "", timeout, cancellationToken, async operation =>
        {
            var waitMs = operation.BudgetMs;
            var before = (await Surface.WindowsAsync(operation.Fresh()).ConfigureAwait(false))
                .Select(window => window.Id)
                .ToHashSet(StringComparer.Ordinal);
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            // The trigger is test code: its error is reported as it is.
            await trigger().ConfigureAwait(false);
            var triggerMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var opened = await WaitForAsync(
                    // Not a dialog macOS put over the app, which `screen` never reads on its own either.
                    windows => windows.FirstOrDefault(window => window.Readable && !before.Contains(window.Id)),
                    operation,
                    waitMs - triggerMs,
                    _ => $"no window opened within {waitMs}ms; the trigger resolved after {triggerMs}ms"
                )
                .ConfigureAwait(false);
            await Surface.ActivateWindowAsync(opened.Id, operation.Fresh()).ConfigureAwait(false);
            return Handle(opened.Id);
        });
    }

    /// <summary>
    /// The first open window whose title matches, waiting for it to open up to <paramref name="timeout"/> or else the action timeout. It does not
    /// become active; call <see cref="DesktopWindow.ActivateAsync"/>. Upstream's <c>window</c>.
    /// </summary>
    public Task<DesktopWindow> WindowAsync(
        WindowMatcher which,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (which is null || (which.Title is null) == (which.TitlePattern is null))
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "desktop.window() takes { title }, a string or a Regex; desktop.windows() lists every window"
            );
        }

        var title = which.Title;
        var pattern = which.TitlePattern;
        bool Matches(OpenWindow window) => title is null ? pattern!.IsMatch(window.Title) : window.Title == title;
        return RunAsync("desktop.window", title ?? pattern!.ToString(), timeout, cancellationToken, async operation =>
        {
            var found = await WaitForAsync(
                    windows => windows.FirstOrDefault(Matches),
                    operation,
                    operation.BudgetMs,
                    windows =>
                        $"no window has the title {(title is null ? "/" + pattern + "/" : System.Text.Json.JsonSerializer.Serialize(title))}; open: "
                        + (
                            windows.Count == 0
                                ? "none"
                                : string.Join(
                                    ", ",
                                    windows.Select(window => System.Text.Json.JsonSerializer.Serialize(window.Title))
                                )
                        )
                )
                .ConfigureAwait(false);
            return Handle(found.Id);
        });
    }

    /// <summary>Quits the app. <c>app.open()</c> launches it again; every test ends with it quit.</summary>
    public Task CloseAppAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.closeApp", "", null, cancellationToken, async operation =>
        {
            await Surface.CloseAppAsync(operation).ConfigureAwait(false);
            return true;
        });

    internal async Task<OpenWindow?> ReadAsync(string id, DesktopOperation operation) =>
        (await Surface.WindowsAsync(operation).ConfigureAwait(false)).FirstOrDefault(window => window.Id == id);

    private DesktopWindow Handle(string id) => _handles.GetOrAdd(id, key => new DesktopWindow(this, key));

    /// <summary>
    /// Reads the open windows until <paramref name="pick"/> finds one, or <paramref name="waitMs"/> ends. Each read keeps the operation's own budget,
    /// so a wait with little time left still looks once. Upstream's <c>waitFor</c>.
    /// </summary>
    private async Task<OpenWindow> WaitForAsync(
        Func<IReadOnlyList<OpenWindow>, OpenWindow?> pick,
        DesktopOperation operation,
        long waitMs,
        Func<IReadOnlyList<OpenWindow>, string> timedOut
    )
    {
        IReadOnlyList<OpenWindow> windows = [];
        OpenWindow? found = null;
        var clock = TimeProvider.System;
        // A little before the step's own end, so the wait reports what it waited for rather than a bare timeout.
        var left = TimeSpan.FromMilliseconds(Math.Max(1, waitMs - Math.Min(WaitMarginMs, waitMs / 10)));
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = new Deadline(left, clock),
                    Clock = clock,
                    Token = operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        try
                        {
                            windows = await Surface.WindowsAsync(operation.Fresh()).ConfigureAwait(false);
                        }
                        catch (EngineException cause) when (cause.Retryable)
                        {
                            // An app busy opening its window does not answer its list in time: the next read may.
                            return false;
                        }

                        found = pick(windows);
                        return found is not null;
                    },
                    OnTimeout = _ => new TestException("ACTION_FAILED", timedOut(windows)),
                }
            )
            .ConfigureAwait(false);
        return found ?? throw new TestException("ACTION_FAILED", timedOut(windows));
    }

    /// <summary>Runs one fixture call as a recorded <c>resource</c> step of the attempt, or as it is for a session no test harness started.</summary>
    internal Task<T> RunAsync<T>(
        string api,
        string label,
        TimeSpan? timeout,
        CancellationToken cancellationToken,
        Func<DesktopOperation, Task<T>> body
    )
    {
        Time.CheckStepTimeout(timeout, api);
        var context = _context();
        var budget = timeout is { } own ? (own == TimeSpan.Zero ? Time.Unbounded : own) : (TimeSpan?)null;
        Task<T> Run()
        {
            var inherited = context?.Operation() ?? OperationContext.Test;
            var withBudget = budget is null ? inherited : inherited with { Timeout = budget };
            return body(DesktopOperation.Of(withBudget, _actionTimeout, cancellationToken));
        }

        return context is null
            ? Run()
            : context.RunOperationAsync(StepKind.Resource, api, label, Run, null, EngineStepBudget.None);
    }
}

/// <summary>
/// What a context on a <see cref="DesktopEngineAdapter"/> holds beside <c>Screen</c> and <c>App</c>: nothing of its own, since the app's members are flat on <see cref="DesktopContext"/>. Read it from
/// <c>context.Members&lt;DesktopFixtures&gt;()</c> after a typed <see cref="Launch.LaunchAsync{TFixtures}(IEngine{TFixtures}, LaunchOptions, CancellationToken)"/>. Upstream's
/// <c>DesktopFixtures</c> (<c>fixtures.ts</c>).
/// </summary>
public sealed class DesktopFixtures
{
    internal DesktopFixtures() { }
}
