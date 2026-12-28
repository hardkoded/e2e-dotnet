// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Reads the screen for a surface. Upstream's <c>ReadScreen</c>.</summary>
internal delegate Task<Screen> ReadScreen(EngineCall operation, InputBudget input);

/// <summary>What a surface's parts share. Upstream's <c>SurfaceHost</c>; <c>I</c> is the port's interface prefix.</summary>
internal interface ISurfaceHost
{
    MobileOptions Options { get; }

    SurfaceSettings Settings { get; }

    DriverLink Link { get; }

    ScreenRest Rest { get; }

    Task<Screen> ReadScreen(EngineCall operation, InputBudget input);

    Task<Screen> CheckKeyboard(EngineCall operation, InputBudget input);
}

/// <summary>The per-platform waits a screen takes to come to rest, and its poll cadence. Upstream's <c>RestTiming</c>.</summary>
internal sealed record RestTiming(
    double Control,
    double Launch,
    double InPlace,
    double AfterInPlace,
    double Still,
    double Screen,
    double Scroll,
    double Gesture,
    double Edge,
    double AfterChangeMs,
    double PollMs
);

/// <summary>How long a wait must hold still, and the earliest it may end. Upstream's <c>RestCondition</c>.</summary>
internal sealed record RestCondition(double QuietMs, double NotBefore);

/// <summary>
/// Upstream's <c>surface-rest.ts</c>: when the screen has settled after an action, and the waits that let a transition finish.
/// <see cref="FocusReadFor"/> is upstream's <c>focusRead</c>, renamed because a type has that name.
/// </summary>
internal sealed class ScreenRest
{
    /// <summary>Upstream's <c>SAME_SCREEN_READ_MS</c>.</summary>
    private const double SameScreenReadMs = 100;

    /// <summary>Upstream's <c>STEADY_MS</c>.</summary>
    private const double SteadyMs = 2_000;

    /// <summary>Upstream's <c>POLL_MS</c>.</summary>
    private const double DefaultPollMs = 100;

    /// <summary>Upstream's <c>STEADY_REST_MS</c>.</summary>
    private const double SteadyRestMs = 500;

    /// <summary>Upstream's <c>CAPTURE_REUSE_MS</c>.</summary>
    private const double CaptureReuseMs = 500;

    /// <summary>Upstream's <c>PRESENTING_POLL_MS</c>.</summary>
    private const double PresentingPollMs = 50;

    /// <summary>Upstream's <c>PUSH_MS</c>.</summary>
    private const double PushMs = 800;

    /// <summary>Upstream's <c>SETTLE_CAP_MS</c>.</summary>
    private const double SettleCapMs = 3_000;

    /// <summary>Upstream's <c>REST_TIMING</c>.</summary>
    private static readonly Dictionary<Platform, RestTiming> s_timing = new()
    {
        [Platform.Ios] = new RestTiming(
            Control: 150,
            Launch: 100,
            InPlace: 100,
            AfterInPlace: 0,
            Still: 300,
            Screen: 500,
            Scroll: 100,
            Gesture: 50,
            Edge: 100,
            AfterChangeMs: 650,
            PollMs: 100
        ),
        [Platform.Android] = new RestTiming(
            Control: 150,
            Launch: 100,
            InPlace: 100,
            AfterInPlace: 50,
            Still: 300,
            Screen: 150,
            Scroll: 100,
            Gesture: 50,
            Edge: 300,
            AfterChangeMs: 300,
            PollMs: 50
        ),
    };

    private readonly ReadScreen _readScreen;
    private readonly Platform _platform;
    private readonly RestTiming _timing;
    private readonly TimeProvider _time;
    private double _lastActionAt;
    private int _actions;
    private double _lastGestureAt;
    private int? _gestureAction;
    private Screen? _screenBeforeAction;
    private Screen? _latestScreen;
    private int? _screenReadAction;
    private UnchangedState? _unchangedScreen;
    private RestState? _rest;
    private double? _layoutChangedAt;
    private Stage? _stageBefore;
    private StageChange _replaced = StageChange.Unknown;
    private int? _launchAction;
    private double? _launchRestUntil;

    public ScreenRest(
        Platform platform,
        SurfaceSettings settings,
        DriverLink link,
        ReadScreen readScreen,
        TimeProvider? time = null
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(readScreen);
        _platform = platform;
        _timing = s_timing[platform];
        _time = time ?? TimeProvider.System;
        Settings = settings;
        Link = link;
        _readScreen = readScreen;
    }

    /// <summary>.NET-only: the clock the waits read, so a test can drive them.</summary>
    public TimeProvider Time => _time;

    public SurfaceSettings Settings { get; }

    public DriverLink Link { get; }

    public int Action => _actions;

    public Screen? Latest => _latestScreen;

    public Screen? Unchanged => _unchangedScreen?.Screen;

    public Screen? Reusable =>
        _unchangedScreen is { } latest && Now() - latest.At <= CaptureReuseMs ? latest.Screen : null;

    public bool WasReadSinceAction => _screenReadAction == _actions;

    public bool IsInTransition => Now() - _lastActionAt < Settings.TransitionMs;

    public bool ContinuesSwipe => _gestureAction == _actions;

    public double PollMs => Link.SeesFrames ? _timing.PollMs : DefaultPollMs;

    /// <summary>.NET-only: the clock's reading in milliseconds, upstream's <c>Date.now()</c>.</summary>
    public double Now() => _time.GetUtcNow().ToUnixTimeMilliseconds();

    public FocusRead FocusReadFor(double startedAt, int action) =>
        startedAt - _lastActionAt < Settings.TransitionMs && _rest?.Action != action
            ? FocusRead.Transition
            : FocusRead.Settled;

    public InputBudget InputBudget(string label, EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new InputBudget(
            label,
            operation.Timeout,
            (pending, kind) =>
            {
                if (kind != "read")
                {
                    _ = Link.Timed(kind, pending);
                    ForgetUnchanged();
                }

                _ = Link.Track(pending);
            },
            operation.Signal,
            operation.TimeoutSignal,
            _time
        );
    }

    public void ForgetUnchanged() => _unchangedScreen = null;

    public void NoteScreen(Screen screen, bool keyboardCheck)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (ChangesLayout(screen))
        {
            _layoutChangedAt = screen.Capture.StartedAt;
        }

        NoteStage(screen);
        _latestScreen = screen;
        if (!keyboardCheck)
        {
            _screenReadAction = screen.Capture.Action;
        }

        _unchangedScreen = new UnchangedState(screen, Now());
    }

    public void NoteGesture(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.Origin != OperationOrigin.Test)
        {
            return;
        }

        _lastGestureAt = Now();
        _gestureAction = _actions + 1;
    }

    public void ForgetGesture() => _lastGestureAt = 0;

    public void NoteOpened() => _launchRestUntil = _platform == Platform.Android ? double.PositiveInfinity : null;

    public void NoteRelaunch() => _launchAction = _actions;

    public void MarkAction(Screen? before)
    {
        _screenBeforeAction = before is not null && ReadsLastAction(before.Read) ? before : null;
        _stageBefore = _screenBeforeAction?.Read.Stage;
        _replaced = _stageBefore is null || _stageBefore.Changing ? StageChange.Unknown : StageChange.Nothing;
        _actions += 1;
        _lastActionAt = Now();
        _rest = null;
        _layoutChangedAt = null;
        _unchangedScreen = null;
        _launchRestUntil = null;
    }

    [SlopwatchSuppress("SW003", "As upstream: a failure that delivered nothing leaves the screen as it was")]
    public async Task<T> Changing<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var before = _latestScreen;
        _unchangedScreen = null;
        try
        {
            var result = await work().ConfigureAwait(false);
            MarkAction(before);
            return result;
        }
        catch (Exception cause)
        {
            if (Errors.DriverFailureOf(cause)?.Delivered != false)
            {
                MarkAction(before);
            }

            throw;
        }
    }

    private bool IsPresenting
    {
        get
        {
            var stage = _latestScreen?.Read.Stage;
            if (_replaced != StageChange.Screen || stage is null)
            {
                return false;
            }

            return stage.Changing || (stage.Presented && Now() < (_layoutChangedAt ?? 0) + _timing.AfterChangeMs);
        }
    }

    private bool ChangesLayout(Screen screen)
    {
        var known = _layoutChangedAt is null ? _screenBeforeAction : _latestScreen;
        if (known is null || known.Read.Layout != screen.Read.Layout)
        {
            return true;
        }

        return _platform == Platform.Android && known.Read.KeyboardVisible != screen.Read.KeyboardVisible;
    }

    public Screen? PushedAway(ScreenRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return
            !Link.SeesFrames
            || _replaced != StageChange.Screen
            || read.Stage?.Changing != true
            || Now() - _lastActionAt >= PushMs
            ? null
            : _screenBeforeAction;
    }

    private bool ReadsLastAction(ScreenRead read) =>
        read.Action == _actions && read.StartedAt - _lastActionAt >= SameScreenReadMs;

    public RestCondition AfterChange()
    {
        if (_launchAction == _actions)
        {
            return new RestCondition(_timing.Launch, 0);
        }

        if (_replaced != StageChange.Unknown)
        {
            var notBefore = IsPresenting ? Now() + PresentingPollMs : (_layoutChangedAt ?? 0) + _timing.AfterInPlace;
            return new RestCondition(_timing.InPlace, notBefore);
        }

        return new RestCondition(
            _timing.Control,
            _layoutChangedAt is null ? 0 : _layoutChangedAt.Value + _timing.AfterChangeMs
        );
    }

    public RestCondition BeforeScreenAction(LocatorAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action is LocatorAction.Swipe { Continuation: true })
        {
            return new RestCondition(_timing.Gesture, 0);
        }

        if (action is LocatorAction.Swipe && ContinuesSwipe)
        {
            return new RestCondition(_timing.Scroll, 0);
        }

        var latest = _latestScreen?.Read;
        if (_replaced != StageChange.Unknown && latest is not null && !IsPresenting && ReadsLastAction(latest))
        {
            return new RestCondition(_timing.Still, 0);
        }

        var changedBy = Math.Max(_layoutChangedAt ?? 0, _lastActionAt + SameScreenReadMs);
        return new RestCondition(_timing.Screen, changedBy + _timing.AfterChangeMs);
    }

    private double LateDialogWait(NodeBinding entry)
    {
        var dropsTouches = _platform == Platform.Ios && Link.SeesFrames && Settings.TransitionMs > 0;
        if (!dropsTouches || !entry.InDialog || _layoutChangedAt is null)
        {
            return 0;
        }

        var takesTouchesAt = _layoutChangedAt.Value + _timing.AfterChangeMs;
        return Now() < takesTouchesAt ? takesTouchesAt - _lastActionAt : 0;
    }

    private double TransitionWait(NodeBinding entry)
    {
        var transitionMs = Settings.TransitionMs;
        if (ReferenceEquals(_rest?.Read, entry.Read))
        {
            return 0;
        }

        if (!IsInTransition)
        {
            return LateDialogWait(entry);
        }

        var before = _screenBeforeAction;
        if (before is null)
        {
            return transitionMs;
        }

        if (!ReadsLastAction(entry.Read))
        {
            return Math.Min(SameScreenReadMs, transitionMs);
        }

        var unchanged =
            before.Read.Complete
            && entry.Read.Complete
            && before.Read.KeyboardVisible == entry.Read.KeyboardVisible
            && before.Read.Layout == entry.Read.Layout
            && Screens.SamePlace(entry, before.Index) is not null;
        return unchanged ? 0 : transitionMs;
    }

    public Task WaitOutTransition(
        EngineCall operation,
        InputBudget budget,
        double? interval = null,
        RestCondition? rest = null
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(budget);
        var span = interval ?? Settings.TransitionMs;
        return Timing.RaceAbortAsync(
            async () =>
            {
                var remaining = span - (Now() - _lastActionAt);
                if (remaining <= 0)
                {
                    return;
                }

                _unchangedScreen = null;
                var available = budget.RemainingMs;
                var waitMs = Math.Min(remaining, available);
                if (waitMs > 0)
                {
                    var endsAt = Now() + waitMs;
                    if (await Link.Timed("wait.transition", Wait()).ConfigureAwait(false))
                    {
                        return;
                    }

                    async Task<bool> Wait()
                    {
                        if (rest is not null && Link.SeesFrames && rest.NotBefore < endsAt)
                        {
                            var early = rest.NotBefore - Now();
                            if (early > 0)
                            {
                                await Support.Sleep(early, operation.Signal, _time).ConfigureAwait(false);
                            }

                            if (await CameToRest(rest.QuietMs, endsAt - Now(), budget).ConfigureAwait(false))
                            {
                                return true;
                            }
                        }

                        var left = endsAt - Now();
                        if (left > 0)
                        {
                            await Support.Sleep(left, operation.Signal, _time).ConfigureAwait(false);
                        }

                        return false;
                    }
                }

                if (available < remaining)
                {
                    throw new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        "transition could not finish within the action budget",
                        retryable: false
                    );
                }
            },
            operation.Signal,
            "transition wait",
            operation.TimeoutSignal
        );
    }

    private async Task<bool> CameToRest(double quietMs, double limitMs, InputBudget budget)
    {
        if (!Link.SeesFrames || limitMs <= quietMs)
        {
            return false;
        }

        var action = _actions;
        bool settled;
        try
        {
            var result = await budget
                .Read(call =>
                    Link.RequireDriver()
                        .Settle(
                            new SettleParams
                            {
                                QuietMs = Milliseconds(quietMs),
                                TimeoutMs = Milliseconds(Math.Floor(limitMs)),
                            },
                            call
                        )
                )
                .ConfigureAwait(false);
            settled = result.Settled;
        }
#pragma warning disable CA1031 // As upstream: a settle that fails is not a settled screen.
        catch (Exception)
#pragma warning restore CA1031
        {
            settled = false;
        }

        if (settled)
        {
            _rest = new RestState(action, Now() - quietMs);
        }

        return settled;
    }

    public Task<bool> CameToRestAtEdge(double limitMs, InputBudget budget) => CameToRest(_timing.Edge, limitMs, budget);

    [SlopwatchSuppress("SW003", "As upstream: a settle that fails leaves the screen as it is")]
    public async Task SettleScreen(InputBudget input, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(input);
        var quietMs = Settings.SettleQuietMs;
        var timeoutMs = Math.Floor(Math.Min(SettleCapMs, input.RemainingMs));
        if (quietMs is null || timeoutMs <= 0 || signal.IsCancellationRequested)
        {
            return;
        }

        var driver = Link.RequireDriver();
        try
        {
            await input
                .Read(call =>
                    driver.Settle(
                        new SettleParams { QuietMs = Milliseconds(quietMs.Value), TimeoutMs = Milliseconds(timeoutMs) },
                        call
                    )
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // As upstream: the screen keeps what it has when the settle fails.
        catch (Exception) { }
#pragma warning restore CA1031
    }

    public double SteadyUntil(bool filling)
    {
        if (_launchRestUntil is not null && !filling)
        {
            _launchRestUntil = Math.Min(_launchRestUntil.Value, Now() + SteadyMs);
        }

        var afterGesture = _lastGestureAt == 0 ? 0 : _lastGestureAt + SteadyMs;
        return Math.Max(afterGesture, filling ? 0 : _launchRestUntil ?? 0);
    }

    public async Task<NodeBinding> Settled(
        NodeBinding entry,
        EngineCall operation,
        InputBudget budget,
        bool input,
        bool read,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null,
        bool swipesOn = false
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        var current = entry;
        var fresh = !read;
        while (true)
        {
            var wait = TransitionWait(current);
            if (wait == 0 && fresh)
            {
                return current;
            }

            var rest = swipesOn ? new RestCondition(_timing.Scroll, 0) : AfterChange();
            await WaitOutTransition(operation, budget, wait, wait < Settings.TransitionMs ? null : rest)
                .ConfigureAwait(false);
            current = await Relocated(current, operation, budget, input, pick).ConfigureAwait(false);
            fresh = true;
        }
    }

    public async Task<NodeBinding> Steadied(
        NodeBinding entry,
        EngineCall operation,
        InputBudget budget,
        bool input,
        double deadline,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        var current = entry;
        if (ReferenceEquals(_rest?.Read, entry.Read))
        {
            return entry;
        }

        if (Link.SeesFrames && deadline > Now())
        {
            var limitMs = Math.Min(SteadyRestMs, deadline - Now());
            limitMs = Math.Min(limitMs, budget.RemainingMs);
            if (await Link.Timed("wait.stability", CameToRest(_timing.Control, limitMs, budget)).ConfigureAwait(false))
            {
                return await Relocated(entry, operation, budget, input, pick).ConfigureAwait(false);
            }
        }

        while (true)
        {
            var startsAt = Now() + PollMs;
            if (startsAt >= deadline)
            {
                return current;
            }

            if (startsAt + current.Read.DurationMs >= Now() + budget.RemainingMs)
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the action budget cannot fit the check that the screen stopped moving",
                    retryable: false
                );
            }

            await Link.Timed("wait.stability", Support.Sleep(PollMs, operation.Signal, _time)).ConfigureAwait(false);
            if (operation.Signal.IsCancellationRequested)
            {
                throw Errors.Cancelled("stability wait cancelled");
            }

            var next = await Relocated(current, operation, budget, input, pick).ConfigureAwait(false);
            var steady =
                current.Read.Complete
                && next.Read.Complete
                && next.Read.Layout == current.Read.Layout
                && Support.SameRect(Nodes.RectOf(current.Node), Nodes.RectOf(next.Node));
            current = next;
            if (steady)
            {
                return current;
            }
        }
    }

    public Task<NodeBinding> Relocated(
        NodeBinding entry,
        EngineCall operation,
        InputBudget budget,
        bool input = false,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Link.Timed("relocate", Relocate());

        async Task<NodeBinding> Relocate()
        {
            var rest = _rest;
            var before = _latestScreen?.Read.Stage;
            var screen = await _readScreen(operation, budget).ConfigureAwait(false);
            if (rest is not null && rest.Action == _actions && rest.Read is null)
            {
                NoteReadAtRest(rest, screen.Read, before);
            }

            var found = pick is not null ? pick(screen.Index) : Screens.Refind(entry, screen.Index);
            if (input && (!screen.Read.Complete || found is null || !Screens.SameInputPolicy(entry.Node, found.Node)))
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    $"input node {entry.Id} changed before mutation; observe and authorize it again",
                    retryable: true
                );
            }

            if (found is null)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    $"node {entry.Id} changed during transition; re-resolve",
                    retryable: true
                );
            }

            return Screens.BindNode(found, screen, entry.LocatedBy);
        }
    }

    private void NoteReadAtRest(RestState rest, ScreenRead read, Stage? before)
    {
        var changed = _layoutChangedAt == read.StartedAt;
        if (changed || IsPresenting)
        {
            _rest = null;
        }
        else
        {
            rest.Read = read;
        }

        if (changed && read.Stage?.Views is not null && read.Stage.Windows == before?.Windows)
        {
            _layoutChangedAt = rest.QuietSince;
        }
    }

    private void NoteStage(Screen screen)
    {
        if (_replaced == StageChange.Unknown)
        {
            return;
        }

        var change = Screens.StageChangeBetween(_stageBefore, screen.Read.Stage, screen.Viewport);
        if (change != StageChange.Nothing)
        {
            _replaced = change;
        }
    }

    private static uint Milliseconds(double value) => (uint)Math.Clamp(Math.Floor(value), 0, uint.MaxValue);

    private sealed record UnchangedState(Screen Screen, double At);

    private sealed class RestState(int action, double quietSince)
    {
        public int Action { get; } = action;

        public double QuietSince { get; } = quietSince;

        public ScreenRead? Read { get; set; }
    }
}
