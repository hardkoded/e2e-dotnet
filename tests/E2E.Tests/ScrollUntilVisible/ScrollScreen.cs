// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.ScrollUntilVisible;

/// <summary>One swipe a fake engine took: where it was addressed, which way, how far, and whether it continued a search.</summary>
internal sealed record Swipe(
    string Ref,
    ScrollDirection Direction,
    double Distance,
    TimeSpan Duration,
    bool Continuation = false
);

/// <summary>How a fake swipe is refused, as upstream's <c>scrollScreen</c> script simulates.</summary>
public enum ScrollRefuse
{
    /// <summary><c>OPERATION_TIMEOUT</c> before any drag when drags don't fit the budget.</summary>
    Unsent,

    /// <summary><c>ACTION_MAY_HAVE_COMMITTED</c> after the first drag goes out.</summary>
    Part,

    /// <summary><c>NOT_ACTIONABLE</c> on every swipe, like a desktop window with nothing to scroll.</summary>
    Always,

    /// <summary><c>ACTION_MAY_HAVE_COMMITTED</c> on every swipe for a reason other than the time left.</summary>
    Committed,
}

/// <summary>How <c>scrollIntoView</c> fails in a fake engine.</summary>
internal enum IntoViewFailure
{
    Timeout,
    Budget,
    Stale,
    Gone,
    Cancelled,
    Cut,
    Committed,
    Moving,
    Hidden,
    Hang,
    HiddenHang,
    Aborted,
}

/// <summary>What a screen shows before any swipe, then after each; the last entry stays.</summary>
internal sealed class ScrollScript
{
    public required IReadOnlyList<IReadOnlyList<SemanticNode>> Screens { get; init; }

    /// <summary>Whether the engine takes a swipe; default true.</summary>
    public bool Swipeable { get; init; } = true;

    /// <summary>Every swipe hangs for the operation's budget, then fails as an engine reporting a timeout does.</summary>
    public bool Hang { get; init; }

    /// <summary>Every swipe hangs this long on the engine's own clock, then fails as an engine reporting a timeout does.</summary>
    public TimeSpan? HangFor { get; init; }

    /// <summary>Simulates swipe refusals.</summary>
    public ScrollRefuse? Refuse { get; init; }

    /// <summary>When true, the engine declares <c>scrollIntoView</c>; default false.</summary>
    public bool BringsIntoView { get; init; }

    /// <summary>How <c>scrollIntoView</c> fails.</summary>
    public IntoViewFailure? IntoViewFails { get; init; }

    /// <summary>When true, the read after a failed <c>scrollIntoView</c> times out at once, as a read that hung does.</summary>
    public bool ReadTimesOutAfterIntoView { get; init; }

    /// <summary>The attempt's controller, which <see cref="IntoViewFailure.Aborted"/> aborts.</summary>
    public CancellationTokenSource? Abort { get; init; }

    /// <summary>The attempt's deadline; default 10 seconds.</summary>
    public TimeSpan? AttemptMs { get; init; }

    /// <summary>How long a swipe takes to resolve; default 16 ms.</summary>
    public TimeSpan? SwipeMs { get; init; }

    /// <summary>The action timeout of the locator engine; default 1 second.</summary>
    public TimeSpan ActionTimeout { get; init; } = TimeSpan.FromSeconds(1);
}

/// <summary>
/// A screen over a fake engine that pages through <see cref="ScrollScript.Screens"/> one swipe at a time and logs every swipe, as
/// upstream's <c>scrollScreen</c> builds one. The observable root is <c>root</c>, the node a viewport swipe addresses.
/// </summary>
internal sealed class ScrollScreen
{
    public static readonly SemanticNode Target = new SemanticNode(
        new NodeRef("target", ""),
        Role: "button",
        Name: "Accept",
        Text: "Accept"
    );

    public static readonly SemanticNode HiddenTarget = new SemanticNode(
        new NodeRef("target", ""),
        Role: "button",
        Name: "Accept",
        Text: "Accept",
        States: new SemanticNodeStates(Hidden: true)
    );

    /// <summary>The scroll container every screen shows, with whatever it has scrolled to as its children.</summary>
    public static SemanticNode Feed(params SemanticNode[] children) =>
        new SemanticNode(new NodeRef("feed", ""), Role: "list", Name: "Feed", Children: children);

    private static readonly NodeRef RootRef = new("root", "");
    private static readonly TimeSpan SwipeTime = TimeSpan.FromMilliseconds(16);

    private readonly List<Swipe> _swipes = [];
    private readonly List<string> _broughtIntoView = [];
    private readonly List<string> _located = [];
    private bool _gone;
    private bool _hidden;
    private bool _intoViewFailed;

    public ScrollScreen(ScrollScript script)
    {
        Steps = new StepRecorder("attempt");
        var staleOnce = script.IntoViewFails == IntoViewFailure.Stale;

        IReadOnlyList<SemanticNode> Current()
        {
            lock (_swipes)
            {
                return
                [
                    .. script
                        .Screens[Math.Min(_swipes.Count, script.Screens.Count - 1)]
                        .Where(node => !_gone || node.Ref.Id != Target.Ref.Id)
                        .Select(node => _hidden && node.Ref.Id == Target.Ref.Id ? HiddenTarget : node),
                ];
            }
        }

        Observation Observe() =>
            new()
            {
                Route = "/",
                Roots = [new SemanticNode(RootRef, Role: "root", Children: [.. Current()])],
                Viewport = new TraceViewport(390, 844),
            };

        static EngineException TooShort(string code, string text) =>
            new(
                code,
                text,
                retryable: false,
                inner: new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the drags take longer than the time left",
                    retryable: false
                )
            );

        async Task SwipeAsync(
            string reference,
            LocatorAction.Swipe swipe,
            OperationContext operation,
            CancellationToken token
        )
        {
            if (script.Refuse == ScrollRefuse.Always)
            {
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "the window has nothing that scrolls",
                    retryable: false
                );
            }

            if (script.Refuse == ScrollRefuse.Committed)
            {
                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    "the window closed while the input was sent",
                    retryable: false
                );
            }

            if (script.Hang || script.HangFor is not null)
            {
                var budget = script.HangFor
                    ?? (operation.Timeout ?? throw new InvalidOperationException("the swipe had no budget"));
                await Task.Delay(budget, CancellationToken.None);
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "swipe exceeded " + (long)budget.TotalMilliseconds + " ms",
                    retryable: false
                );
            }

            if (
                script.Refuse is { } refuse
                && Math.Ceiling(swipe.Distance / ScrollStep.Distance) * swipe.Duration.TotalMilliseconds
                    >= (operation.Timeout ?? script.ActionTimeout).TotalMilliseconds
            )
            {
                throw refuse == ScrollRefuse.Unsent
                    ? TooShort(EngineErrorCodes.OperationTimeout, "nothing was sent")
                    : TooShort(EngineErrorCodes.ActionMayHaveCommitted, "the swipe sent part of its input");
            }

            // A swipe resolves once the scroll it caused is on screen, a frame or more later.
            await Task.Delay(script.SwipeMs ?? SwipeTime, CancellationToken.None);
            lock (_swipes)
            {
                _swipes.Add(new Swipe(reference, swipe.Direction, swipe.Distance, swipe.Duration, swipe.Continuation));
            }
        }

        async Task PerformAsync(
            SemanticNode node,
            LocatorAction action,
            OperationContext operation,
            CancellationToken token
        )
        {
            if (action is LocatorAction.ScrollIntoView)
            {
                var budget = operation.Timeout ?? throw new InvalidOperationException("scrollIntoView had no budget");
                _intoViewFailed = script.IntoViewFails is not null;
                switch (script.IntoViewFails)
                {
                    case IntoViewFailure.Timeout:
                        throw new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the drag takes 800 ms, but only 300 ms are left",
                            retryable: false
                        );
                    case IntoViewFailure.Budget:
                        throw TooShort(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            "the first drag went out, and the next one no longer fits"
                        );
                    case IntoViewFailure.Cancelled:
                        throw new EngineException(
                            EngineErrorCodes.Cancelled,
                            "scrollIntoView cancelled",
                            retryable: false
                        );
                    case IntoViewFailure.Cut:
                        await Task.Delay(budget, CancellationToken.None);
                        throw TooShort(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            "the drag never answered; its input may have been dispatched"
                        );
                    case IntoViewFailure.Committed:
                        throw new EngineException(
                            EngineErrorCodes.ActionMayHaveCommitted,
                            "the window closed while the input was sent",
                            retryable: false
                        );
                    case IntoViewFailure.Moving:
                        throw new EngineException(
                            EngineErrorCodes.NotActionable,
                            "the element cannot be scrolled into view: it is still moving",
                            retryable: false
                        );
                    case IntoViewFailure.Hidden:
                        _hidden = true;
                        throw new EngineException(
                            EngineErrorCodes.NotActionable,
                            "the element cannot be scrolled into view: it is still moving",
                            retryable: false
                        );
                    case IntoViewFailure.Aborted:
                        script.Abort?.Cancel();
                        throw new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the scroll was cut short",
                            retryable: false
                        );
                    case IntoViewFailure.Hang:
                    case IntoViewFailure.HiddenHang:
                        _hidden = script.IntoViewFails == IntoViewFailure.HiddenHang;
                        await Task.Delay(budget, CancellationToken.None);
                        throw new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the element was still moving when the time ran out",
                            retryable: false
                        );
                    case IntoViewFailure.Gone:
                        _gone = true;
                        throw new EngineException(
                            EngineErrorCodes.NodeStale,
                            "the node left the screen",
                            retryable: true
                        );
                }

                if (staleOnce)
                {
                    staleOnce = false;
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "the node changed since it was read",
                        retryable: true
                    );
                }

                _broughtIntoView.Add(node.Ref.Id);
                return;
            }

            if (action is not LocatorAction.Swipe swipe)
            {
                throw new InvalidOperationException("unexpected " + action);
            }

            await SwipeAsync(node.Ref.Id, swipe, operation, token);
        }

        var engine = new E2E.LocatorEngine(
            new LocatorEngineOptions
            {
                Observe = _ => Task.FromResult(Observe()),
                Locate = (expression, timeout, cancellationToken) =>
                {
                    if (script.ReadTimesOutAfterIntoView && _intoViewFailed)
                    {
                        throw new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the read did not answer",
                            retryable: false
                        );
                    }

                    var found = LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden);
                    _located.AddRange(found.Select(node => node.Ref.Id));
                    return Task.FromResult(found);
                },
                Perform = (node, action, operation, token) => PerformAsync(node, action, operation, token),
                Swipe = (swipe, operation, token) =>
                    script.Swipeable
                        ? SwipeAsync("root", swipe, operation, token)
                        : throw new EngineException(
                            EngineErrorCodes.NotActionable,
                            "the engine declares no swipe action",
                            retryable: false
                        ),
                Cancellation = () => script.Abort?.Token ?? CancellationToken.None,
                ActionTimeout = script.ActionTimeout,
                AssertionTimeout = script.ActionTimeout,
            }
        );
        if (script.AttemptMs is { } attempt)
        {
            engine.BudgetDeadline = new Deadline(attempt, TimeProvider.System);
        }

        engine.ActionKinds =
            script.Swipeable && script.BringsIntoView ? ["swipe", "scrollIntoView"]
            : script.Swipeable ? ["swipe"]
            : [];
        Screen = new Screen(
            engine,
            () => { },
            softFailures: null,
            swipe: script.Swipeable ? (swipe, operation, token) => SwipeAsync("root", swipe, operation, token) : null
        )
        {
            Steps = Steps,
        };
    }

    public Screen Screen { get; }

    public StepRecorder Steps { get; }

    public IReadOnlyList<Swipe> Swipes
    {
        get
        {
            lock (_swipes)
            {
                return [.. _swipes];
            }
        }
    }

    public IReadOnlyList<string> BroughtIntoView => _broughtIntoView;

    public IReadOnlyList<string> Located => _located;
}
