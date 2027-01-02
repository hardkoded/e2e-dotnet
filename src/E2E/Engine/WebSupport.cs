// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>What the web engine's files share (upstream's <c>web/src/support.ts</c>, beside <see cref="WebErrors"/>).</summary>
internal static class WebSupport
{
    /// <summary>The longest filename <see cref="SanitizeFilename"/> keeps.</summary>
    private const int MaxFilenameLength = 64;

    /// <summary>
    /// The viewport the page shows now (upstream's <c>currentViewport</c>): the size Playwright emulates, or the window's own when it
    /// emulates none (a browser that runs with no viewport, such as a headed one, so Playwright reports no size).
    /// </summary>
    public static async Task<ViewportSize> CurrentViewportAsync(IPage page, OperationBudget budget)
    {
        // A zero side leaves that axis to the browser, so the window is asked.
        if (page.ViewportSize is { Width: > 0, Height: > 0 } emulated)
        {
            return new ViewportSize { Width = emulated.Width, Height = emulated.Height };
        }

        var size = await budget
            .WithinAsync(
                PageWorld.PageEvaluateAsync<System.Text.Json.JsonElement>(
                    page,
                    "() => ({ width: window.innerWidth, height: window.innerHeight })"
                )
            )
            .ConfigureAwait(false);
        return new ViewportSize
        {
            Width = size.GetProperty("width").GetInt32(),
            Height = size.GetProperty("height").GetInt32(),
        };
    }

    /// <summary>
    /// Stats a caller-supplied path (upstream's <c>statPath</c>). Returns the failure when the path is missing or a directory on it
    /// may not be searched (<c>EACCES</c>), and null when it exists; <paramref name="isFile"/> says whether it names a regular file.
    /// </summary>
    public static Exception? StatPath(string file, out bool isFile)
    {
        isFile = false;
        try
        {
            isFile = !File.GetAttributes(file).HasFlag(FileAttributes.Directory);
            return null;
        }
        catch (Exception cause)
            when (cause is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return cause;
        }
    }

    /// <summary>Constrains a caller-supplied artifact label to a safe filename (upstream's <c>sanitizeFilename</c>).</summary>
    public static string SanitizeFilename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var safe = string.Create(name.Length, name, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var c = source[i];
                span[i] = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-'
                    ? c
                    : '_';
            }
        });
        if (safe.Length > MaxFilenameLength)
        {
            safe = safe[..MaxFilenameLength];
        }

        return safe.Length == 0 ? "artifact" : safe;
    }

    /// <summary>
    /// Releases a handle without waiting and without failing: a page that is gone has nothing left to release (upstream's inline
    /// <c>void handle.dispose().catch(() =&gt; undefined)</c>). .NET-only helper; C# has no such one-line idiom.
    /// </summary>
    public static void DisposeQuietly(IAsyncDisposable handle)
    {
        _ = DisposeQuietlyAsync(handle);
    }

    /// <summary>Releases the handle a read yields once it settles, for a read the deadline abandoned. .NET-only, as <see cref="DisposeQuietly"/>.</summary>
    public static void DisposeWhenSettled<T>(Task<T> read)
        where T : IAsyncDisposable
    {
        _ = DisposeWhenSettledAsync(read);
    }

    /// <summary>Releases every handle a query yields once it settles, as <see cref="DisposeWhenSettled"/> does for one.</summary>
    public static void DisposeAllWhenSettled(Task<IReadOnlyList<IElementHandle>> query)
    {
        _ = query.ContinueWith(
            static done =>
            {
                if (done.IsCompletedSuccessfully)
                {
                    foreach (var handle in done.Result)
                    {
                        DisposeQuietly(handle);
                    }
                }
                else
                {
                    // The query failed: there is nothing to release, and its error was the caller's.
                    _ = done.Exception;
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>
    /// Releases the pin of a lookup that settles after the operation abandoned it, so the list is not held for good. .NET-only, as
    /// <see cref="DisposeWhenSettled"/>: the pin is the port's own (see <see cref="RefRegistry.LookupPinnedAsync"/>).
    /// </summary>
    public static void DisposePinWhenSettled(Task<(ActionTarget Target, IDisposable Pin)> lookup)
    {
        _ = lookup.ContinueWith(
            static done =>
            {
                if (done.IsCompletedSuccessfully)
                {
                    done.Result.Pin.Dispose();
                }
                else
                {
                    // The lookup failed: nothing is pinned, and its error was the caller's.
                    _ = done.Exception;
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    private static async Task DisposeQuietlyAsync(IAsyncDisposable handle)
    {
        try
        {
            await handle.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The page or connection is gone, and the handle with it.
        }
    }

    private static async Task DisposeWhenSettledAsync<T>(Task<T> read)
        where T : IAsyncDisposable
    {
        try
        {
            await DisposeQuietlyAsync(await read.ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The read failed: no handle arrived.
        }
    }
}

/// <summary>
/// The handle's handlers on paths nobody awaits (native dialogs, route handlers). A failure of one goes to <c>report</c> (the handle's
/// <c>error</c> event) as it happens, which core throws from the next step that enters the handle, or from the settle when none does;
/// <see cref="FlushAsync"/> waits for the handlers still running. Upstream's <c>BackgroundHandlers</c> (<c>web/src/support.ts</c>).
/// </summary>
internal sealed class BackgroundHandlers
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Task, string> _running = [];
    private readonly Action<Exception> _report;
    private bool _abandoned;

    /// <summary><paramref name="report"/> takes each failure. Default: nothing.</summary>
    public BackgroundHandlers(Action<Exception>? report = null)
    {
        _report = report ?? (static _ => { });
    }

    /// <summary>Reports one handler's failure. Dropped once <see cref="FlushAsync"/> gave up on a handler. Upstream's <c>fail</c>.</summary>
    public void Fail(Exception error)
    {
        lock (_gate)
        {
            if (_abandoned)
            {
                return;
            }
        }

        Send(error);
    }

    /// <summary>
    /// Tracks one unawaited <paramref name="kind"/> of path (a route or dialog handler) until it settles, so <see cref="FlushAsync"/> can wait
    /// for it. Its own failure is the caller's to report. Upstream's <c>track</c>.
    /// </summary>
    public void Track(string kind, Task work)
    {
        ArgumentNullException.ThrowIfNull(work);
        // The path leaves the set before the task a flush waits on completes, so a flush that saw it finish never reports it as outliving the budget.
        var tracked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _running[tracked.Task] = kind;
        }

        _ = work.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    _running.Remove(tracked.Task);
                }

                tracked.SetResult();
            },
            TaskScheduler.Default
        );
    }

    /// <summary>
    /// Waits, within <paramref name="timeout"/>, for every handler running when it was called. Core flushes only while no failure waits for the
    /// settle, so a handler that hangs never delays one. One that outlives the budget fails closed: a <c>CLEANUP_TIMEOUT</c> naming it is
    /// reported, and whatever it fails with afterwards is dropped here on purpose rather than landing on a verdict already reached. A handler
    /// that starts during the wait is left to the next flush. Never throws. Upstream's <c>flush</c>.
    /// </summary>
    public async Task FlushAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        Task[] waited;
        lock (_gate)
        {
            waited = _abandoned ? [] : [.. _running.Keys];
        }

        if (waited.Length == 0)
        {
            return;
        }

        try
        {
            await Task.WhenAll(waited).WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // The budget ended: whatever still runs is reported below.
        }

        string[] kinds;
        lock (_gate)
        {
            kinds =
            [
                .. waited
                    .Where(_running.ContainsKey)
                    .Select(path => _running[path])
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal),
            ];
            if (kinds.Length == 0)
            {
                return;
            }

            _running.Clear();
            _abandoned = true;
        }

        Send(
            new InfrastructureException(
                "CLEANUP_TIMEOUT",
                $"a {string.Join(" and ", kinds)} handler was still running when the cleanup budget ended; anything it throws now is dropped"
            )
        );
    }

    private void Send(Exception error)
    {
        try
        {
            _report(error);
        }
#pragma warning disable CA1031 // A listener that throws never fails the engine.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }
}

/// <summary>
/// What a node reference stands for: an <see cref="ActionTarget"/> or a <see cref="ListedTarget"/>. .NET-only base type: upstream types
/// <c>ActionTarget | ListedTarget</c> as a union, which C# has no syntax for.
/// </summary>
internal abstract record RefTarget;

/// <summary>What an action runs on (upstream's <c>ActionTarget</c>, <c>web/src/support.ts</c>).</summary>
internal abstract record ActionTarget : RefTarget;

/// <summary>
/// An action target that is a Playwright locator, resolved when the action runs (upstream's <c>{ kind: 'locator' }</c>): a single match keeps the
/// strict locator, so the action re-resolves it and a page that replaced the element in between loses no action.
/// </summary>
internal sealed record LocatorTarget(ILocator Locator, IFrame? Frame = null) : ActionTarget;

/// <summary>An action target that is already an element handle (upstream's <c>{ kind: 'element' }</c>).</summary>
internal sealed record ElementTarget(IElementHandle Element) : ActionTarget;

/// <summary>
/// The main frame's document requests of one navigation that have not failed, so the one that replaced it can be named (upstream's
/// <c>watchDocumentRequests</c> of <c>page.ts</c>).
/// </summary>
internal sealed class DocumentRequests : IDisposable
{
    private static readonly TimeSpan ReplacementProbe = TimeSpan.FromMilliseconds(500);

    private readonly List<IRequest> _requests = [];
    private readonly IPage _page;

    // The navigation's own request, followed through its redirects: never its own replacement.
    private IRequest? _own;

    public DocumentRequests(IPage page)
    {
        _page = page;
        page.Request += Sent;
        page.RequestFailed += Failed;
    }

    public void Dispose()
    {
        _page.Request -= Sent;
        _page.RequestFailed -= Failed;
    }

    private void Sent(object? sender, IRequest request)
    {
        // A redirect hop replaces the request it follows.
        if (!request.IsNavigationRequest || request.Frame != _page.MainFrame)
        {
            return;
        }

        lock (_requests)
        {
            if (request.RedirectedFrom is { } from)
            {
                if (ReferenceEquals(from, _own))
                {
                    _own = request;
                }

                var index = _requests.LastIndexOf(from);
                if (index >= 0)
                {
                    _requests[index] = request;
                }
            }
            else
            {
                _own ??= request;
                _requests.Add(request);
            }
        }
    }

    private void Failed(object? sender, IRequest request)
    {
        lock (_requests)
        {
            _requests.Remove(request);
        }
    }

    /// <summary>
    /// The URL of the navigation that replaced an aborted one, after a round trip to the page that lets the browser announce it (upstream's
    /// <c>replacementUrl</c>).
    /// </summary>
    public async Task<string?> ReplacementUrlAsync(OperationBudget budget)
    {
        var half = budget.Left / 2;
        var bound = half < ReplacementProbe ? half : ReplacementProbe;
        var waited = System.Diagnostics.Stopwatch.StartNew();
        var announced = _page.EvaluateAsync("0");
        // The probe is abandoned or answered: either way its failure says nothing.
        _ = announced.ContinueWith(
            probe => _ = probe.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        while (true)
        {
            // Playwright can deliver the replacement's request after the round trip, Firefox's most of all.
            if (announced.IsCompleted && Latest() is { } replacement)
            {
                return replacement;
            }

            if (waited.Elapsed >= bound)
            {
                return Latest();
            }

            await Task.Delay(10, budget.CancellationToken).ConfigureAwait(false);
        }
    }

    private string? Latest()
    {
        lock (_requests)
        {
            return _requests.Count > 0 && !ReferenceEquals(_requests[^1], _own) ? _requests[^1].Url : null;
        }
    }
}

/// <summary>
/// A navigation the browser failed, such as one to an address nothing listens at (upstream's <c>NavigationError</c> of <c>page.ts</c>). A
/// <see cref="PlaywrightException"/> with the same message, so the readers of Playwright's words see it as before.
/// </summary>
internal sealed class NavigationError(PlaywrightException cause, string url, OperationBudget budget)
    : PlaywrightException(cause.Message, cause)
{
    public string Url { get; } = url;

    /// <summary>Where the page's own navigation that aborted this one went, without its query and credentials, or null.</summary>
    public string? Replacement { get; set; }

    /// <summary>What is left of the navigation's timeout now.</summary>
    public TimeSpan Left => budget.Left;

    /// <summary>
    /// Awaits a navigation Playwright runs, raising its failure as a <see cref="NavigationError"/>. A closed target, a crash, a protocol
    /// failure and an address the browser cannot take are not the app's answer, so they stay as they are.
    /// </summary>
    public static async Task<T> RaiseAsync<T>(Func<Task<T>> navigation, IPage page, string url, OperationBudget budget)
    {
        using var documents = new DocumentRequests(page);
        try
        {
            return await RaiseAsync(navigation(), url, budget).ConfigureAwait(false);
        }
        catch (NavigationError cause) when (WebErrors.IsAborted(cause))
        {
            if (await documents.ReplacementUrlAsync(budget).ConfigureAwait(false) is { } replacement)
            {
                cause.Replacement = Internal.Urls.NavigationLabel(replacement);
            }

            throw;
        }
    }

    public static async Task<T> RaiseAsync<T>(Task<T> navigation, string url, OperationBudget budget)
    {
        try
        {
            return await navigation.ConfigureAwait(false);
        }
        catch (PlaywrightException cause) when (IsNavigationFailure(cause))
        {
            throw new NavigationError(cause, url, budget);
        }
    }

    // Each is Playwright's own wording, with spaces no URL in the message has: a URL such as /crash-reports must not match.
    private static bool IsNavigationFailure(PlaywrightException cause)
    {
        var text = WebErrors.Message(cause);
        return !WebErrors.IsTargetClosed(cause)
            && !text.Contains("page crashed", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("Protocol error (", StringComparison.Ordinal)
            && !text.Contains("Cannot navigate to invalid URL", StringComparison.Ordinal)
            // Firefox words an aborted navigation "NS_BINDING_ABORTED; maybe frame was detached?".
            && (WebErrors.IsAborted(cause) || !text.Contains("frame was detached", StringComparison.OrdinalIgnoreCase));
    }
}
