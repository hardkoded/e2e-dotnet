// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Desktop.DesktopWindows;
using static E2E.Desktop.NodeChecks;

namespace E2E.Desktop;

internal sealed partial class DesktopSurface
{
    /// <summary>How many node bindings stay usable; the oldest go first.</summary>
    private const int MaxBindings = 4096;

    /// <summary>Codes a read fails with while the app has no window to read: not launched yet, still opening, or just closed.</summary>
    private static readonly HashSet<string> NoWindowCodes = ["APP_NOT_FOUND", "WINDOW_NOT_FOUND"];

    /// <summary>How much sooner than the call's cut-off the driver stops a read, so a read cut short still answers with what it read.</summary>
    private const int ReadAnswerMarginMs = 200;

    /// <summary>
    /// Projects a snapshot of one window, its node identities scoped to that window. An identity of that window a complete snapshot no longer has
    /// is retired: a control that went, or now has a look-alike sibling, never passes its id on to another. A snapshot cut short retires only the
    /// identities it saw a look-alike take. A snapshot that left out items of a long list out of view retires as a complete one does: it cannot tell
    /// an item that went from one out of view, and an item's id kept for a later read could pass on to a new item named the same. Another window's identities stay, so its controls keep their ids when it is read again.
    /// </summary>
    private ProjectedScreen ProjectWindow(RawSnapshot raw, bool minimized, bool interactive, bool offscreenItems)
    {
        // An interactive read prunes the tree, a whole one does not: each keeps its own identities, so one never retires the other's ids.
        var scope = $"{raw.Window?.Id ?? ""}|{(interactive ? "i" : "w")}|";
        var used = new HashSet<string>(StringComparer.Ordinal);
        var shared = new HashSet<string>(StringComparer.Ordinal);
        var screen = DesktopNodes.ProjectSnapshot(
            raw,
            identity =>
            {
                if (identity is null)
                {
                    return IdFor(null);
                }

                var scoped = $"{scope}{identity}";
                used.Add(scoped);
                return IdFor(scoped);
            },
            new ProjectionOptions
            {
                Minimized = minimized,
                Interactive = interactive,
                OffscreenItems = offscreenItems,
                OnLookAlike = identity => shared.Add($"{scope}{identity}"),
                PriorIdOf = identity => _ids.GetValueOrDefault($"{scope}{identity}"),
            }
        );
        // A read that ran out of time saw only part of the window: what it did not reach may still be there, so only an identity it saw a twin take retires.
        var partial = raw.Complete == false || raw.Truncated == true;
        foreach (var identity in _ids.Keys.ToList())
        {
            if (
                identity.StartsWith(scope, StringComparison.Ordinal)
                && !used.Contains(identity)
                && (!partial || shared.Contains(identity))
            )
            {
                _ids.Remove(identity);
            }
        }

        return screen;
    }

    // --- reading the screen ---

    /// <summary>
    /// One snapshot of a window of the app the engine launched, projected: the window <paramref name="windowId"/> names, else the one the test made active
    /// (and no other while it is open), else the focused one, the visible ones, and the rest, in that order, the first one accessibility can read.
    /// <paramref name="forMask"/> is a read that only places secure fields: it reads every node even with <c>snapshot: 'interactive'</c>, which leaves
    /// out a secure node with no action of its own, and hands out no ids, so the ids of the screen the harness holds stay as they are.
    /// <paramref name="whole"/> reads every node too, with ids, for a locator: a label left out of an interactive read would match nothing, and a
    /// negative assertion on it pass. Only a locator's read lists the items of a long list that are out of view (<paramref name="offscreenItems"/>, which
    /// defaults to <paramref name="whole"/>), after the rest of the window: an observation leaves them out, so what the window shows (its toolbar,
    /// column headers, search field, and the rows on screen) fits the node budget however long the list is. Null, an empty screen, before <c>app.open()</c> and while the running app has no window; a copy of the app the
    /// engine did not launch is never read. A read that fails is no empty screen, which would let a negative assertion pass: an app that quit is
    /// <c>INVALID_STATE</c>, a locked screen is <c>ENGINE_FAILURE</c>, and windows none of which could be read are a retryable
    /// <c>NODE_STALE</c>, so a locator reads again until its deadline.
    /// </summary>
    private async Task<ProjectedScreen?> CaptureAsync(
        DesktopOperation operation,
        string? windowId = null,
        bool forMask = false,
        bool whole = false,
        bool? offscreenItems = null
    ) =>
        Readable(
            await ReadWindowsAsync(operation, windowId, forMask, whole, offscreenItems ?? whole).ConfigureAwait(false)
        );

    /// <summary>The screen of a read, as <c>CaptureAsync</c> answers; throws the retryable <c>NODE_STALE</c> of a read that found windows and could read none. Upstream's <c>readable</c>.</summary>
    private ProjectedScreen? Readable(WindowsRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (read.Screen is not null)
        {
            return read.Screen;
        }

        // Only a dialog macOS put over the app is open: no screen of the app's own, and no empty one either.
        if (read.Candidates == 0 && read.Windows.Any(window => window.System == true))
        {
            throw new EngineException(
                "NODE_STALE",
                $"only a system dialog is over {_appProcess.AppName ?? "the app"}; reading again (activate() on its window from desktop.windows() reads the dialog itself)",
                retryable: true,
                Unreadable
            );
        }

        if (read.Candidates == 0)
        {
            return null;
        }

        // A locked screen still lists the app's windows, none of them readable: say so rather than that each closed.
        UnlessLocked();
        throw new EngineException(
            "NODE_STALE",
            $"no window of {_appProcess.AppName ?? "the app"} could be read through accessibility, or each closed while it was read",
            retryable: true,
            Unreadable
        );
    }

    /// <summary>One read for <c>CaptureAsync</c>: the app's windows, and the first of those asked for that accessibility can read. Upstream's <c>readWindows</c>.</summary>
    private async Task<WindowsRead> ReadWindowsAsync(
        DesktopOperation operation,
        string? windowId = null,
        bool forMask = false,
        bool whole = false,
        bool? offscreenItems = null
    )
    {
        var windows = await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false);
        var where = windowId is null ? Named(operation.Screen, windows) : CallWindow.Window(windowId);
        // The first window while the app has none is whichever opens next: no window the test made active stands in for it.
        var target = where switch
        {
            CallWindow.ActiveWindow => ActiveChoice(windows),
            CallWindow.NamedWindow named => named.Id,
            _ => null,
        };

        if (windows.Count == 0 && _appProcess.Pid is not null)
        {
            UnlessLocked();
        }

        // A window the list no longer has is closed: its identities go, so windows opened and closed one after another do not pile them up.
        var open = new HashSet<string>(windows.Select(window => window.Id), StringComparer.Ordinal);
        foreach (var identity in _ids.Keys.ToList())
        {
            if (!open.Contains(identity[..Math.Max(identity.IndexOf('|', StringComparison.Ordinal), 0)]))
            {
                _ids.Remove(identity);
            }
        }

        _points.Keep(open);
        var candidates = target is null ? ByPreference(windows) : [.. windows.Where(window => window.Id == target)];
        var read = new WindowsRead(windows, candidates.Count, []) { Where = where };
        var failures = new List<DriverFailure>();
        var pid = _appProcess.Pid;
        foreach (var window in candidates)
        {
            if (pid is null || window.Accessible == false)
            {
                continue;
            }

            var interactive = Options.InteractiveOnly && !forMask && !whole;
            // A mask needs only what is drawn, and an item out of view is not.
            var offscreen = (offscreenItems ?? whole) && !forMask;
            try
            {
                var raw = await ReadAsync(
                        (driver, timeoutMs) =>
                            driver.SnapshotAsync(
                                new SnapshotRequest(
                                    pid.Value,
                                    window.Id,
                                    Options.MaxDepth,
                                    interactive,
                                    offscreen,
                                    timeoutMs
                                )
                            ),
                        new DriverCall
                        {
                            Label = "snapshot",
                            Input = false,
                            Signal = operation.Signal,
                            TimeoutMs = operation.TimeoutMs,
                        }
                    )
                    .ConfigureAwait(false);
                if (!forMask)
                {
                    var projected = ProjectWindow(raw, window.Minimized == true, interactive, offscreen);
                    var sheet = SheetKey(window);
                    return read with
                    {
                        Failures = failures,
                        Screen = sheet is null ? projected : projected with { Sheet = sheet },
                    };
                }

                var scratch = 0;
                return read with
                {
                    Failures = failures,
                    Screen = DesktopNodes.ProjectSnapshot(raw, _ =>
                        "mask" + (++scratch).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    ),
                };
            }
            catch (DriverFailure cause) when (NoWindowCodes.Contains(cause.Code))
            {
                // A panel accessibility cannot read, or a window that just closed: try the next one.
                failures.Add(cause);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                throw DesktopDriverCalls.Translate(cause, "snapshot", false);
            }
        }

        return read with
        {
            Failures = failures,
        };
    }

    /// <summary>Throws <see cref="DesktopWindows.LockedScreen"/> while the screen is locked. Upstream's <c>unlessLocked</c>.</summary>
    private void UnlessLocked()
    {
        if (RequireDriver().ScreenLocked() == true)
        {
            throw DesktopWindows.LockedScreen(_appProcess.AppName);
        }
    }

    /// <summary>Throws <c>INVALID_STATE</c> unless the process the engine launched still runs.</summary>
    private async Task RequireRunningAsync()
    {
        if (_appProcess.Pid is not { } pid || await _appProcess.RunningAsync(pid).ConfigureAwait(false))
        {
            return;
        }

        throw new EngineException(
            "INVALID_STATE",
            $"{_appProcess.AppName ?? "the app"} quit (process {pid}); open it again with app.open()",
            retryable: false,
            Quit
        );
    }

    /// <summary>
    /// The windows of the process the engine launched; none before <c>app.open()</c>. What an app that quit, and a listing that failed, come to is
    /// <paramref name="listing"/>'s to say (<see cref="WindowListing"/>). Upstream's <c>ownWindows</c>.
    /// </summary>
    private async Task<IReadOnlyList<RawWindow>> OwnWindowsAsync(
        DesktopOperation operation,
        WindowListing listing = WindowListing.Lenient
    )
    {
        if (_appProcess.Pid is not { } pid)
        {
            return [];
        }

        // An id another process took over since the app quit names none of its windows.
        if (!await _appProcess.RunningAsync(pid).ConfigureAwait(false))
        {
            if (listing == WindowListing.AppMustRun)
            {
                await RequireRunningAsync().ConfigureAwait(false);
            }

            return [];
        }

        try
        {
            var windows = await ReadAsync(
                    (driver, _) => driver.ListWindowsAsync(pid),
                    new DriverCall
                    {
                        Label = "list windows",
                        Input = false,
                        Signal = operation.Signal,
                        TimeoutMs = operation.TimeoutMs,
                    }
                )
                .ConfigureAwait(false);
            IReadOnlyList<RawWindow> own = [.. windows.Where(window => window.Pid is null || window.Pid == pid)];
            _openWindows.See(own);
            return own;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            if (cause is not DriverFailure failure || !NoWindowCodes.Contains(failure.Code))
            {
                throw DesktopDriverCalls.Translate(cause, "list windows", false);
            }

            switch (listing)
            {
                case WindowListing.Lenient:
                    return [];
                case WindowListing.AppMustRun:
                    await RequireRunningAsync().ConfigureAwait(false);
                    break;
                case WindowListing.WhileRunning:
                    if (!await _appProcess.RunningAsync(pid).ConfigureAwait(false))
                    {
                        return [];
                    }

                    break;
            }

            // The process still runs, so the list failed, not the app: no empty screen, which would let a negative assertion pass.
            throw new EngineException(
                "NODE_STALE",
                $"the windows of {_appProcess.AppName ?? "the app"} could not be listed while it runs; reading again",
                retryable: true,
                cause
            );
        }
    }

    /// <summary>The window of the launched process a command reads or acts in. Upstream's <c>ownWindow</c>.</summary>
    private async Task<RawWindow?> OwnWindowAsync(DesktopOperation operation) =>
        ActiveWindow(await OwnWindowsAsync(operation).ConfigureAwait(false));

    /// <summary>Upstream's <c>observe</c>.</summary>
    public async Task<Observation> ObserveAsync(DesktopOperation context, ObserveOptions? options)
    {
        var operation = context.WithDeadline();
        var read = await ReadWindowsAsync(operation).ConfigureAwait(false);
        var screen = Readable(read);
        if (screen is null)
        {
            return new Observation
            {
                Route = "",
                Roots = [new SemanticNode(new NodeRef(DesktopNodes.RootId, ""), Role: "window")],
                Viewport = new TraceViewport(0, 0),
            };
        }

        Remember(screen);
        var withheld = false;
        (EngineScreenshot Pixels, int Masked)? pixels = null;
        if (options?.Pixels == true)
        {
            try
            {
                pixels = await PixelsForAsync(screen, operation).ConfigureAwait(false);
            }
            catch (EngineException cause) when (cause.Code is "OPERATION_TIMEOUT" or "CANCELLED")
            {
                // Out of time or cancelled is no screenshot at all, and the observation with it.
                throw;
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                // A capture that failed (no Screen Recording permission) is no screenshot, as on the mobile engine, not masking that could not be proven.
                withheld = ReferenceEquals(cause.InnerException, Unmasked);
            }
        }

        _points.Taken(read.Where!, PointIn(screen));
        // Pixels withheld for their secure fields still report the regions masked, none, so the harness reads masking it could not prove
        // (MASKING_UNPROVEN), not a missing screenshot.
        var snapshot = SnapshotOf(screen);
        return new Observation
        {
            Route = snapshot.Route,
            Location = snapshot.Location,
            Roots = snapshot.Roots,
            Viewport = snapshot.Viewport,
            Truncated = snapshot.Truncated,
            Pixels = pixels?.Pixels,
            MaskedRegionCount = pixels is null ? (withheld ? 0 : null) : null,
        };
    }

    private Observation SnapshotOf(ProjectedScreen screen)
    {
        var location = LocationOf(screen.Title);
        return new Observation
        {
            Route = location ?? "",
            Location = location,
            Roots = [Bounded(screen.Root)],
            Viewport = new TraceViewport((int)Math.Round(screen.ViewportWidth), (int)Math.Round(screen.ViewportHeight)),
            Truncated = screen.Truncated,
        };
    }

    /// <summary>Where a window is, as <see cref="EngineSnapshot.Location"/> says it: the app and the window's title. Upstream's <c>locationOf</c>.</summary>
    private string? LocationOf(string? title)
    {
        var app = _appProcess.AppName;
        return app is null ? title
            : title is null ? app
            : $"{app} › {title}";
    }

    /// <summary>Upstream's <c>locate</c>.</summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, DesktopOperation context)
    {
        ArgumentNullException.ThrowIfNull(expression);
        // A field's placeholder names it when it has no label, so a placeholder query would read the same text twice; it is refused, as before.
        if (QueryKinds(expression).Contains("placeholder"))
        {
            throw Unsupported(
                "macOS names a field with no label by its placeholder, so find it with getByRole('textbox', name) or getByLabel(name)"
            );
        }

        // An app the engine has not launched, or closed, has nothing to find, ever: say so rather than let a locator wait
        // out its timeout, or a negative assertion pass on an empty screen. An app that runs with no window still reads empty.
        if (_appProcess.Pid is null)
        {
            throw InvalidState("the app is not running; open it with app.open()");
        }

        var operation = context.WithDeadline();
        // A locator reads the whole window whatever `snapshot` says, as on the mobile engine: the interactive read leaves out static text.
        var read = await ReadWindowsAsync(operation, null, forMask: false, whole: true).ConfigureAwait(false);
        var screen = Readable(read);
        if (screen is null)
        {
            return [];
        }

        if (_attempt?.Screen is { } sink)
        {
            try
            {
                sink(SnapshotOf(screen));
            }
            catch (Exception)
            {
                // The trace is evidence; a sink that throws never fails the step.
            }
        }

        // A read the deadline stopped is the locator's time running out: it answers as the timeout it is, so the wait ends on what its last whole
        // read found (core never takes a cut read for an answer).
        if (screen.TimedOut)
        {
            throw new EngineException(
                "OPERATION_TIMEOUT",
                "the window could not be read whole before the deadline",
                retryable: false
            );
        }

        // A read cut short (by a stall, or at the depth limit) can leave out a match: no match would not prove a control absent, and one would not
        // prove it the only one. The locator reads again until its deadline.
        if (screen.Truncated)
        {
            throw new EngineException(
                "NODE_STALE",
                $"the window was read only in part (the app did not answer for part of it, it is deeper than the {Options.MaxDepth} levels a snapshot reads, which desktop({{ maxDepth }}) raises, or it holds more than the {MaxSnapshotNodes} elements it reads), so the matches cannot be counted",
                retryable: true
            );
        }

        var matches = ExpressionResolution.ResolveExpression(expression, [screen.Root]);
        // A read that left out items of a long list out of view holds everything the window shows, but an item left out is one more hidden node: only
        // an expression that never matches one is answered from it. Any other reads again.
        if (screen.Elided && !NodeChecks.WholeInReadWithItemsOutOfView(expression, screen.Root))
        {
            throw new EngineException(
                "NODE_STALE",
                $"the window holds a list too long to read whole (more than the {MaxSnapshotNodes} elements a snapshot reads), and the locator can match items of it out of view, so its matches cannot be counted; find the item with getByRole, narrow the list with the app's search field, a filter, or a sort, or scroll it into view",
                retryable: true
            );
        }

        _points.Taken(read.Where!, PointIn(screen));
        Remember(matches.Select(match => screen.Bindings.GetValueOrDefault(match.Ref.Id)).OfType<NodeBinding>());
        return [.. matches];
    }

    /// <summary>Every query kind an expression uses, in it and in the expressions it is built from. Upstream's <c>queryKinds</c>.</summary>
    private static HashSet<string> QueryKinds(LocatorExpression expression, HashSet<string>? kinds = null)
    {
        kinds ??= new HashSet<string>(StringComparer.Ordinal);
        switch (expression.Kind)
        {
            case "filter":
                QueryKinds(expression.Source!, kinds);
                if (expression.Has is { } has)
                {
                    QueryKinds(has, kinds);
                }

                if (expression.HasNot is { } hasNot)
                {
                    QueryKinds(hasNot, kinds);
                }

                break;
            case "index":
                QueryKinds(expression.Source!, kinds);
                break;
            case "union":
                QueryKinds(expression.Left!, kinds);
                QueryKinds(expression.Right!, kinds);
                break;
            case "custom":
                if (expression.Source is { } wrapped)
                {
                    QueryKinds(wrapped, kinds);
                }

                if (expression.Parent is { } selectorScope)
                {
                    QueryKinds(selectorScope, kinds);
                }

                break;
            default:
                // A query: its own kind, and the scope it searches in (`Parent`).
                kinds.Add(expression.Kind);
                if (expression.Parent is { } scope)
                {
                    QueryKinds(scope, kinds);
                }

                break;
        }

        return kinds;
    }

    // --- helpers ---

    /// <summary>The binding of a node, which must be in the window the call names, else in the one a test made active. Upstream's <c>binding</c>.</summary>
    private NodeBinding Binding(string id, CallWindow where)
    {
        if (!_bindings.TryGetValue(id, out var binding))
        {
            throw new EngineException("NODE_STALE", $"node {id} is not on the screen", retryable: true);
        }

        if (
            where is CallWindow.PendingFirstWindow
            || (where is CallWindow.NamedWindow named && binding.WindowId != named.Id)
        )
        {
            throw new EngineException(
                "NODE_STALE",
                $"node {id} is in another window than the one the call names",
                retryable: true
            );
        }

        // A node read before a test made another window active is not on the screen in use: the harness locates it again there.
        if (where is CallWindow.ActiveWindow && _chosenWindow is not null && binding.WindowId != _chosenWindow)
        {
            throw new EngineException(
                "NODE_STALE",
                $"node {id} is in another window than the active one",
                retryable: true
            );
        }

        return binding;
    }

    private void Remember(ProjectedScreen screen) => Remember(screen.BindingOrder.Select(id => screen.Bindings[id]));

    /// <summary>
    /// Keeps the newest binding of each node: an id names the same control in every snapshot, and the newest snapshot's ref is the one to act on. A
    /// control that has since gone keeps its last ref, which the driver refuses as stale.
    /// </summary>
    private void Remember(IEnumerable<NodeBinding> bindings)
    {
        var fresh = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            if (_bindings.Remove(binding.Id))
            {
                _bindingOrder.Remove(binding.Id);
            }

            _bindings[binding.Id] = binding;
            _bindingOrder.Add(binding.Id);
            fresh.Add(binding.Id);
        }

        // The oldest go first, but never one just read: a screen larger than the cap keeps every node.
        foreach (var oldest in _bindingOrder.ToList())
        {
            if (_bindings.Count <= MaxBindings)
            {
                break;
            }

            if (!fresh.Contains(oldest))
            {
                _bindings.Remove(oldest);
                _bindingOrder.Remove(oldest);
            }
        }
    }
}
