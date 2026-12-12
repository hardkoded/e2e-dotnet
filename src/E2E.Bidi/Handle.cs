// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using E2E.Bidi.Install;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using WebDriverBiDi.BrowsingContext;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi;

/// <summary>
/// The session handle of a bidi engine: the contract's hooks over one <see cref="BidiSurface"/>, so the surface's own methods and state stay
/// the engine's. It also holds the worker the surfaces open on, and routes what a surface reports to the attempt's sinks. Upstream's
/// <c>sessionHandle</c> in <c>handle.ts</c>, which builds a plain object of the contract's members over the surface that
/// <c>worker.open()</c> hands core; the port's legacy engine contract (<see cref="EngineSpec"/>) has one set of hooks per engine and an
/// attempt that starts and ends, so this class is that handle's holder, and <see cref="BidiEngine.Create"/> assigns its members to the spec.
/// .NET-only name and shape.
/// </summary>
internal sealed class BidiHandle(ResolvedBidiOptions options)
{
    /// <summary>The actions the handle honors beyond the locator kinds. Upstream's <c>actions.kinds</c>.</summary>
    internal static readonly string[] ActionKinds = [.. EngineActionKinds.Locator, "blur", "multiTap", "scrollTo"];

    private readonly Lock _gate = new();
    private readonly ConcurrentQueue<Exception> _failures = new();
    private BidiWorker? _worker;
    private BidiSurface? _surface;
    private EngineAttemptContext? _attempt;
    private int _artifacts;

    /// <summary>The surface of the attempt that runs. Upstream's <c>surface</c>.</summary>
    internal BidiSurface Surface =>
        _surface ?? throw BidiErrors.InvalidState("no attempt is running: the browser opens with the test");

    /// <summary>The worker the surfaces open on.</summary>
    internal BidiWorker Worker => _worker ?? throw BidiErrors.InvalidState("the browser is not running");

    /// <summary>Resolves a URL a test wrote against the app's. Upstream's <c>resolveUrl</c>.</summary>
    internal string ResolveUrl(string url) => PageMembers.UrlResolver(Worker.App)(url);

    /// <summary>Downloads the pinned build when <c>executablePath</c> names none. Upstream's <c>prepare</c>.</summary>
    internal async Task<EnginePrepareResult?> PrepareAsync(EnginePrepareInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        // The pinned build the run takes (Chromium's headless shell unless it is headed), unless `executablePath` names one.
        if (options.ExecutablePath is null)
        {
            await BrowserInstall
                .EnsureBrowserAsync(options.Browser, info.Headed, new InstallOptions(info.Env, info.Log), info.Signal)
                .ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Launches the worker's browser. Upstream's <c>start</c>.</summary>
    internal async Task InitAsync(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        using var timeout = new CancellationTokenSource(E2EDefaults.LaunchTimeout * 4);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(info.Signal, timeout.Token);
        var worker = await BidiWorker
            .StartAsync(
                options,
                new EngineStartOptions<object?>
                {
                    App = info.App,
                    ProjectRoot = info.ProjectRoot,
                    Headed = info.Headed,
                    Signal = linked.Token,
                    OnNotice = info.Log,
                }
            )
            .ConfigureAwait(false);
        lock (_gate)
        {
            _worker = worker;
        }
    }

    /// <summary>Opens the attempt's handle: a user context of its own with its first tab. Upstream's <c>worker.open</c>.</summary>
    internal async Task StartAttemptAsync(EngineAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The legacy contract's hooks name no attempt, so one handle serves one: a second would take the first's calls.
        if (_surface is not null)
        {
            throw BidiErrors.Unsupported(
                "this bidi() handle already serves an attempt: a second context (context.create()) needs a handle of its own, which the harness starts through EngineSpec.Sibling once engines are handles (#3284)"
            );
        }

        _attempt = context;
        _artifacts = 0;
        _failures.Clear();
        var surface = await Worker
            .OpenSurfaceAsync(new SurfaceOpenOptions(context.Signal, Route, context.Screen is not null))
            .ConfigureAwait(false);
        _surface = surface;
        try
        {
            context.Environment(surface.Info());
        }
#pragma warning disable CA1031 // The sink is a reader; it never fails the attempt.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }

    /// <summary>Waits for the dialog handlers still running, then fails the attempt with what a dialog left that no step took. Upstream's <c>flush</c>.</summary>
    internal async Task SettleAttemptAsync(EngineCleanupContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_surface is not { } surface)
        {
            return;
        }

        await surface
            .FlushAsync(OperationContext.Test with { Timeout = context.Timeout, Signal = context.Signal })
            .ConfigureAwait(false);
        if (_failures.TryDequeue(out var failure))
        {
            throw failure;
        }
    }

    /// <summary>Removes the attempt's user context with its tabs. Upstream's handle <c>dispose</c>.</summary>
    internal async Task EndAttemptAsync(EngineCleanupContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var surface = _surface;
        _surface = null;
        _attempt = null;
        if (surface is not null)
        {
            await surface
                .DisposeAsync(new EngineDisposeOptions { Signal = context.Signal, Timeout = context.Timeout })
                .ConfigureAwait(false);
        }
    }

    /// <summary>Ends the attempt that is still open, then closes the browser. Upstream's <c>worker.dispose</c>.</summary>
    internal async Task DisposeAsync(EngineDisposeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            await EndAttemptAsync(new EngineCleanupContext(context.Signal, context.CleanupTimeout))
                .ConfigureAwait(false);
        }
        finally
        {
            var worker = _worker;
            _worker = null;
            if (worker is not null)
            {
                await worker
                    .DisposeAsync(
                        new EngineDisposeOptions { Signal = context.Signal, Timeout = context.CleanupTimeout }
                    )
                    .ConfigureAwait(false);
            }
        }
    }

    /// <summary>Routes what the surface reports to the attempt's sinks, none of which may fail what reported.</summary>
    private void Route(EngineEvent engineEvent)
    {
        var attempt = _attempt;
        if (attempt is null)
        {
            return;
        }

        try
        {
            switch (engineEvent)
            {
                case EngineEvent.ConsoleLine console:
                    attempt.AppLog(
                        new AppLogEntry(
                            E2E.AppLogSource.Console,
                            console.Level switch
                            {
                                "error" => AppLogLevel.Error,
                                "warning" => AppLogLevel.Warning,
                                _ => AppLogLevel.Info,
                            },
                            console.Text
                        )
                    );
                    break;
                case EngineEvent.PageError error:
                    attempt.AppLog(new AppLogEntry(E2E.AppLogSource.Error, AppLogLevel.Error, error.Text));
                    break;
                case EngineEvent.NetworkFailure network:
                    attempt.AppLog(
                        new AppLogEntry(
                            E2E.AppLogSource.Network,
                            AppLogLevel.Error,
                            network.Error is null
                                ? $"{network.Method} {network.Url} {network.Status?.ToString(CultureInfo.InvariantCulture)}"
                                : $"{network.Method} {network.Url} failed: {network.Error}",
                            new AppLogRequest(network.Method, network.Url, network.Status, network.Error)
                        )
                    );
                    break;
                case EngineEvent.SystemLine system:
                    attempt.AppLog(
                        new AppLogEntry(
                            E2E.AppLogSource.System,
                            system.Level == "error" ? AppLogLevel.Error : AppLogLevel.Info,
                            system.Text
                        )
                    );
                    break;
                case EngineEvent.Navigation navigation:
                    attempt.Navigation(navigation.Line);
                    break;
                case EngineEvent.Snapshot snapshot:
                    attempt.Screen?.Invoke(snapshot.Screen);
                    break;
                case EngineEvent.Failure failure:
                    _failures.Enqueue(failure.Cause);
                    break;
            }
        }
#pragma warning disable CA1031 // A sink that throws never fails the attempt.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Dropped.
        }
    }

    // --- the contract's hooks, over the surface ---

    internal Task<EngineSnapshot> ObserveAsync(OperationContext call, ObserveOptions? options) =>
        Surface.ObserveAsync(options, call);

    internal Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, OperationContext call) =>
        Surface.LocateAsync(expression, call);

    internal Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext call) =>
        Surface.PerformAsync(reference, action, call);

    internal Task PerformAtAsync(Point point, PointerAction action, OperationContext call) =>
        Surface.PerformAtAsync(point, action, call);

    internal Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(
        NodeRef reference,
        IReadOnlyList<string> properties,
        OperationContext call
    ) => Surface.ReadStyleAsync(reference, properties, call);

    internal Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef reference, OperationContext call) =>
        Surface.MeasureViewportIntersectionAsync(reference, call);

    /// <summary>Resolved here, so every caller (<c>app.open</c>, the agent's <c>navigate</c>) meets the scheme rule <c>goto</c> does. Upstream's <c>navigate</c>.</summary>
    internal Task NavigateAsync(string url, OperationContext call) =>
        Surface.NavigateAsync(ResolveUrl(url), ReadinessState.Complete, call, "navigation");

    internal Task TypeAsync(string text, bool replace, OperationContext call) =>
        Surface.TypeTextAsync(text, replace, call);

    internal Task PressAsync(string key, OperationContext call) => Surface.PressKeyAsync(key, call);

    /// <summary>The tab the agent shows by position, in the order the tabs opened. Upstream's agent switches by screen id; the port's legacy contract by index.</summary>
    internal Task SwitchTabAsync(int index, OperationContext call)
    {
        var tabs = Surface.OpenTabs();
        return index < 0 || index >= tabs.Count
            ? throw new TestException(
                "ACTION_FAILED",
                $"there is no tab {index.ToString(CultureInfo.InvariantCulture)}"
            )
            : Surface.ShowTabAsync(tabs[index], call);
    }

    /// <summary>Closes the tab at a position, as <see cref="SwitchTabAsync"/> counts them; never the last open one.</summary>
    internal Task CloseTabAsync(int index, OperationContext call)
    {
        var tabs = Surface.OpenTabs();
        if (index < 0 || index >= tabs.Count)
        {
            throw new TestException("ACTION_FAILED", $"there is no tab {index.ToString(CultureInfo.InvariantCulture)}");
        }

        return tabs.Count == 1
            ? throw new TestException("ACTION_FAILED", "the last open tab cannot be closed")
            : Surface.CloseOneAsync(tabs[index], call);
    }

    /// <summary>The screenshot of the call's tab, written under the attempt's artifacts. Upstream's <c>artifacts.screenshot</c>, which hands core a Blob.</summary>
    internal async Task<string> ScreenshotAsync(string? label, OperationContext call, EngineScreenshotOptions? region)
    {
        var attempt = _attempt ?? throw BidiErrors.InvalidState("a screenshot is taken inside a test");
        var png = await Surface.ScreenshotAsync(region, call).ConfigureAwait(false);
        var name = ScreenshotName(Interlocked.Increment(ref _artifacts), label);
        var relative = $"screenshots/{name}";
        var absolute = Path.Combine(attempt.ArtifactsDir, "screenshots", name);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);

        // Written through a unique temporary name, then moved, so a failed write leaves no partial PNG at the final path.
        var temporary = $"{absolute}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, png, call.Signal).ConfigureAwait(false);
            File.Move(temporary, absolute, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        return relative;
    }

    /// <summary>A screenshot's file name: its number in the attempt and a label that cannot turn into a path (letters, digits, dashes).</summary>
    private static string ScreenshotName(int counter, string? label)
    {
        var safe = "";
        if (label is not null)
        {
            safe = System.Text.RegularExpressions.Regex.Replace(
                label,
                "[^A-Za-z0-9._-]+",
                "-",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2)
            );
            safe = System.Text.RegularExpressions.Regex.Replace(
                safe,
                "^[-.]+|[-.]+$",
                "",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2)
            );
            safe = safe.Length > 60 ? safe[..60] : safe;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{counter:D3}") + (safe == "" ? "" : $"-{safe}") + ".png";
    }

    /// <summary>The browser's name and version, as the context's metadata reads them.</summary>
    internal (BrowserName Name, string Version) Identity()
    {
        var (name, version) = Surface.Identity();
        return (name == "firefox" ? BrowserName.Firefox : BrowserName.Chromium, version);
    }
}
