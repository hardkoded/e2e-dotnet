// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>surface-node-action.ts</c>.</summary>
internal static class SurfaceNodeAction
{
    public static EngineException RefuseFill(NodeBinding binding, string kind)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return Support.Unsupported(
            $"only editable fields take {kind}; node {binding.Id} is {binding.Node.Role ?? "unknown"}"
        );
    }

    public static EngineException CoverMoved(NodeBinding entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new EngineException(
            EngineErrorCodes.NodeStale,
            $"node {entry.Id} changed while the action waited for its cover to go; re-resolve",
            retryable: true
        );
    }
}

/// <summary>Upstream's <c>NodeAction</c>.</summary>
internal sealed partial class NodeAction
{
    /// <summary>Upstream's <c>IOS_DIGIT_DELAY_MS</c>.</summary>
    private const double IosDigitDelayMs = 80;

    /// <summary>Upstream's <c>COVER_READ_MAX_AGE_MS</c>.</summary>
    private const double CoverReadMaxAgeMs = 1_000;

    /// <summary>Upstream's <c>DRAG_HOLD_MS</c>.</summary>
    private const double DragHoldMs = 600;

    /// <summary>Upstream's <c>DRAG_MS</c>.</summary>
    private const double DragMs = 500;

    /// <summary>Upstream's <c>DRAG_REST_MS</c>.</summary>
    private const double DragRestMs = 100;

    private readonly ISurfaceHost _host;
    private readonly SurfaceScroll _scroll;
    private readonly Func<NodeRef, NodeBinding> _resolveRef;
    private readonly NodeBinding _entry;
    private readonly LocatorAction _action;
    private readonly EngineCall _operation;
    private readonly InputBudget _input;
    private readonly IOpenMobileDriver _driver;
    private readonly bool _deterministic;
    private readonly bool _filling;
    private readonly string _label;
    private readonly string _kind;
    private Screen? _before;
    private CoveredRefusal? _covered;
    private double _tryStartedAt;
    private double _steadyUntil;

    public NodeAction(
        ISurfaceHost host,
        SurfaceScroll scroll,
        Func<NodeRef, NodeBinding> resolveRef,
        NodeBinding entry,
        LocatorAction action,
        EngineCall operation,
        InputBudget input
    )
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(scroll);
        ArgumentNullException.ThrowIfNull(resolveRef);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(input);
        _host = host;
        _scroll = scroll;
        _resolveRef = resolveRef;
        _entry = entry;
        _action = action;
        _operation = operation;
        _input = input;
        _driver = host.Link.RequireDriver();
        _deterministic = operation.Origin == OperationOrigin.Test;
        _filling = action is LocatorAction.Fill or LocatorAction.Clear;
        _kind = EngineActionKinds.Of(action);
        _label = $"perform {_kind}";
        _before = host.Rest.Latest;
    }

    private double Now() => _host.Rest.Now();

    public async Task PerformAsync()
    {
        if (_kind is "check" or "uncheck" && !IsOutdated && _entry.Node.States?.Checked == (_kind == "check"))
        {
            return;
        }

        await _host.Link.Track(UntilUncovered()).ConfigureAwait(false);
        if (_kind is "check" or "uncheck" || !_input.HasSent)
        {
            return;
        }

        var settles = !_deterministic && _kind != "hover" && _kind != "scrollTo" && _kind != "scrollIntoView";
        if (settles)
        {
            await Timing
                .RaceAbortAsync(
                    () => _host.Rest.SettleScreen(_input, _operation.Signal),
                    _operation.Signal,
                    _label,
                    _operation.TimeoutSignal
                )
                .ConfigureAwait(false);
        }

        _host.Rest.MarkAction(_before);
    }

    private bool IsOutdated => _entry.Read.Action != _host.Rest.Action;

    private async Task UntilUncovered()
    {
        while (true)
        {
            _tryStartedAt = Now();
            try
            {
                await Timing
                    .RaceAbortAsync(
                        () => _host.Link.Track(Attempt()),
                        _operation.Signal,
                        _label,
                        _operation.TimeoutSignal
                    )
                    .ConfigureAwait(false);
                return;
            }
            catch (Exception cause)
            {
                _covered = RetryAfter(cause);
            }

            await Support.Sleep(_host.Rest.PollMs, _operation.Signal, _host.Rest.Time).ConfigureAwait(false);
        }
    }

    private CoveredRefusal RetryAfter(Exception cause)
    {
        var rest = _host.Rest;
        var where = _host.Link.Where;
        var locatedBy = _entry.LocatedBy;
        var covered = _covered;
        if (
            covered is not null
            && !_input.HasSent
            && cause is EngineException { Code: EngineErrorCodes.OperationTimeout }
        )
        {
            throw covered.Cause;
        }

        var refusal =
            covered is not null && !_input.HasSent && Errors.IsUnreadableScreen(cause) ? covered.Cause : cause;
        if (locatedBy is not null && WaitsForCover(refusal))
        {
            return new CoveredRefusal(refusal, locatedBy);
        }

        if (_input.HasSent)
        {
            if (_action is LocatorAction.Swipe or LocatorAction.ScrollIntoView)
            {
                rest.NoteGesture(_operation);
            }

            rest.MarkAction(_before);
        }

        if (covered is null || !_input.HasSent)
        {
            throw Errors.StaleOr(refusal, _label, where);
        }

        throw Errors.AfterCover(
            Errors.StaleOr(_input.Settle(refusal), _label, where),
            Errors.StaleOr(covered.Cause, _label, where)
        );
    }

    private bool WaitsForCover(Exception cause) =>
        _deterministic
        && Errors.IsCoveredRefusal(cause)
        && !_input.HasSent
        && _input.RemainingMs > _host.Rest.PollMs + (Now() - _tryStartedAt);

    private async Task<object?> Attempt()
    {
        var target = _covered is null
            ? await Aimed().ConfigureAwait(false)
            : await Retargeted(_covered.LocatedBy).ConfigureAwait(false);
        _before = _host.Rest.Latest;
        return await Send(target).ConfigureAwait(false);
    }

    private async Task<object?> Send(NodeBinding target)
    {
        switch (_action)
        {
            case LocatorAction.Tap:
                return await Tap(target, true).ConfigureAwait(false);
            case LocatorAction.Focus:
                return await Focus(target).ConfigureAwait(false);
            case LocatorAction.DoubleTap:
                return await MultiTap(target, 2).ConfigureAwait(false);
            case LocatorAction.MultiTap multiTap:
                return await MultiTap(target, (uint)multiTap.Count).ConfigureAwait(false);
            case LocatorAction.LongPress longPress:
                return await LongPress(target, longPress.Duration?.TotalMilliseconds ?? Actions.DefaultLongPressMs)
                    .ConfigureAwait(false);
            case LocatorAction.Hover:
                var hoverAim = target.Aim
                    ?? throw Support.NotActionable($"node {target.Id} has no bounds to hover over");
                return await _input.Send(call => _driver.Hover(hoverAim.Point, call)).ConfigureAwait(false);
            case LocatorAction.Fill fill:
                if (target.OneLine && (fill.Value.Contains('\r') || fill.Value.Contains('\n')))
                {
                    throw Support.Unsupported(
                        $"agent-device cannot fill a line break into single-line field node {target.Id}: the device would press Return, which moves focus or submits the form. Remove the line break, and press Enter on the field to submit."
                    );
                }

                return await Fill(target, fill.Value, fill.Sensitive).ConfigureAwait(false);
            case LocatorAction.Clear:
                return await Fill(target, "", false).ConfigureAwait(false);
            case LocatorAction.Check:
                await Check(target, true).ConfigureAwait(false);
                return null;
            case LocatorAction.Uncheck:
                await Check(target, false).ConfigureAwait(false);
                return null;
            case LocatorAction.Press press:
                return await SurfacePress
                    .PressKey(
                        new KeyTarget
                        {
                            Host = _host,
                            Scroll = _scroll,
                            Entry = target,
                            Operation = _operation,
                            Input = _input,
                            Reach = () => Reach(target),
                        },
                        press.Key
                    )
                    .ConfigureAwait(false);
            case LocatorAction.Swipe swipe:
                await _scroll.SwipeNode(target, swipe, _input, _operation.Signal).ConfigureAwait(false);
                _host.Rest.NoteGesture(_operation);
                return null;
            case LocatorAction.ScrollIntoView:
                await _scroll.Centre(target, _operation, _input).ConfigureAwait(false);
                return null;
            case LocatorAction.ScrollTo scrollTo:
                await _scroll
                    .ToEdge(target, scrollTo.Edge, _operation, _input, _deterministic && _host.Rest.IsInTransition)
                    .ConfigureAwait(false);
                return null;
            case LocatorAction.DragTo dragTo:
                return await Drag(target, dragTo.Target).ConfigureAwait(false);
            default:
                throw Support.Unsupported($"a device surface cannot perform \"{_kind}\"");
        }
    }

    private async Task<object?> Tap(NodeBinding target, bool control = false)
    {
        var aim = await Reach(target, control).ConfigureAwait(false);
        return await _input
            .Send(call => _driver.Tap(new TapParams { Point = aim.Point, Target = aim.Target }, call))
            .ConfigureAwait(false);
    }

    private async Task<object?> Focus(NodeBinding target)
    {
        if (target.Node.Role != "textbox")
        {
            throw Support.Unsupported(
                $"only editable fields take focus; node {target.Id} is {target.Node.Role ?? "unknown"}"
            );
        }

        if (_deterministic && FieldFocus(target) == FieldFocusState.Confirmed)
        {
            return null;
        }

        return await Tap(target).ConfigureAwait(false);
    }

    private async Task<object?> MultiTap(NodeBinding target, uint count)
    {
        var aim = await Reach(target).ConfigureAwait(false);
        return await _input
            .Send(call =>
                _driver.MultiTap(
                    new MultiTapParams
                    {
                        Point = aim.Point,
                        Count = count,
                        Target = aim.Target,
                    },
                    call
                )
            )
            .ConfigureAwait(false);
    }

    private async Task<object?> LongPress(NodeBinding target, double durationMs)
    {
        var aim = await Reach(target).ConfigureAwait(false);
        return await _input
            .Send(
                call =>
                    _driver.LongPress(
                        new LongPressParams
                        {
                            Point = aim.Point,
                            DurationMs = (uint)durationMs,
                            Target = aim.Target,
                        },
                        call
                    ),
                durationMs
            )
            .ConfigureAwait(false);
    }

    private async Task<object?> Fill(NodeBinding target, string text, bool marked)
    {
        var sensitive = target.Node.States?.Secure == true || marked;
        var paced = _host.Options.Platform == Platform.Ios && !sensitive && DigitRun().IsMatch(text);
        var aim = await Reach(target).ConfigureAwait(false);
        var parameters = new FillParams
        {
            Point = aim.Point,
            Target = target.HidesText ? aim.Target with { Secure = true } : aim.Target,
            Text = text,
            Sensitive = sensitive,
            KeyDelayMs = paced ? (uint)IosDigitDelayMs : null,
        };
        return await _input
            .Send(call => _driver.Fill(parameters, call), paced ? (text.Length - 1) * IosDigitDelayMs : 0)
            .ConfigureAwait(false);
    }

    private async Task Check(NodeBinding target, bool wanted)
    {
        var checkedState = target.Node.States?.Checked;
        if (checkedState is null)
        {
            throw Support.Unsupported($"the device does not say whether node {target.Id} is checked; tap it instead");
        }

        if (checkedState == wanted)
        {
            return;
        }

        if (!wanted && target.Node.Role == "radio")
        {
            throw Support.NotActionable("uncheck cannot clear a radio button; select another radio in its group");
        }

        var aim = await Reach(target, true).ConfigureAwait(false);
        var pressed = _host.Rest.Latest;
        await _input
            .Send(call => _driver.Tap(new TapParams { Point = aim.Point, Target = aim.Target }, call))
            .ConfigureAwait(false);
        if (!_deterministic)
        {
            await _host.Rest.SettleScreen(_input, _operation.Signal).ConfigureAwait(false);
        }

        _host.Rest.MarkAction(_before);
        await SurfaceChecked
            .ConfirmChecked(_host.ReadScreen, target, wanted, pressed, _operation, _input, _host.Rest.Time)
            .ConfigureAwait(false);
    }

    private async Task<object?> Drag(NodeBinding target, NodeRef toRef)
    {
        var from = await Reach(Current(target)).ConfigureAwait(false);
        var to = DropTarget(toRef).Aim;
        if (to is null)
        {
            throw Support.NotActionable($"node {toRef.Id} has no bounds to drop on");
        }

        return await _input
            .Send(
                call =>
                    _driver.Drag(
                        new DragParams
                        {
                            From = from.Point,
                            To = to.Point,
                            Target = from.Target,
                            HoldMs = (uint)DragHoldMs,
                            DurationMs = (uint)DragMs,
                        },
                        call
                    ),
                DragHoldMs + DragMs + DragRestMs
            )
            .ConfigureAwait(false);
    }

    private async Task<NodeBinding> Aimed()
    {
        var reads = _filling || _kind == "swipe" || (_kind is "check" or "uncheck" && IsOutdated);
        var target = _action is LocatorAction.DragTo ? Current(_entry) : _entry;
        if (_deterministic && _kind == "focus" && FieldFocus(target) == FieldFocusState.Pending)
        {
            await _host
                .Rest.WaitOutTransition(_operation, _input, null, _host.Rest.AfterChange())
                .ConfigureAwait(false);
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"recheck focus on node {target.Id} after the transition",
                retryable: true
            );
        }

        var swipesOn = _action is LocatorAction.Swipe && _host.Rest.ContinuesSwipe;
        if (_deterministic)
        {
            target = await _host
                .Rest.Settled(target, _operation, _input, _filling, reads, null, swipesOn)
                .ConfigureAwait(false);
        }
        else if (reads)
        {
            target = await _host.Rest.Relocated(target, _operation, _input, _filling).ConfigureAwait(false);
        }

        RequireField(target);
        if (_deterministic)
        {
            _steadyUntil = _host.Rest.SteadyUntil(_filling);
            target = await Steadied(target).ConfigureAwait(false);
            RequireField(target);
            _host.Rest.ForgetGesture();
        }

        _tryStartedAt = Now() - target.Read.DurationMs;
        return target;
    }

    private async Task<NodeBinding> Retargeted(LocatorExpression locatedBy)
    {
        ProjectedNode Pick(IReadOnlyList<ProjectedNode> index) => OnlyMatch(locatedBy, _entry, index, _kind == "press");
        var target = await _host.Rest.Relocated(_entry, _operation, _input, _filling, Pick).ConfigureAwait(false);
        var waitingFrom = Now();
        try
        {
            var settled = await _host
                .Rest.Settled(target, _operation, _input, _filling, false, Pick)
                .ConfigureAwait(false);
            target = await Steadied(settled, Pick).ConfigureAwait(false);
        }
        finally
        {
            _tryStartedAt += Now() - waitingFrom;
        }

        RequireField(target);
        return target;
    }

    private async Task<NodeBinding> Steadied(
        NodeBinding target,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    )
    {
        if (_steadyUntil <= Now())
        {
            return target;
        }

        var steadied = await _host
            .Rest.Steadied(target, _operation, _input, _filling, _steadyUntil, pick)
            .ConfigureAwait(false);
        return await _host.Rest.Settled(steadied, _operation, _input, _filling, false, pick).ConfigureAwait(false);
    }

    private void RequireField(NodeBinding target)
    {
        if (_filling && !target.TakesText)
        {
            throw SurfaceNodeAction.RefuseFill(target, _kind);
        }
    }

    private async Task<Reached> Reach(NodeBinding target, bool control = false)
    {
        var reread = _covered is null && !(_deterministic && _entry.LocatedBy is not null);
        var aim = await Reachable(target, control, reread).ConfigureAwait(false);
        _before = _host.Rest.Latest;
        return new Reached(aim.Point, aim.Target);
    }

    private async Task<Aim> Reachable(NodeBinding entry, bool control, bool reread)
    {
        var menuGesture = _kind is "doubleTap" or "multiTap" or "longPress";

        Aim AimAt(NodeBinding binding)
        {
            var aim =
                control || (menuGesture && binding.ControlAim?.Target.Parent is not null)
                    ? binding.ControlAim
                    : binding.Aim;
            return aim
                ?? throw Support.NotActionable(
                    $"node {entry.Id} has no bounds on the screen to act on; nothing was sent"
                );
        }

        var found = entry;
        var aim = AimAt(found);
        var aged = _operation.Origin == OperationOrigin.Agent && Now() - entry.Read.StartedAt > CoverReadMaxAgeMs;
        if (reread && (aim.Blocked is not null || aged))
        {
            try
            {
                found = await _host.Rest.Relocated(entry, _operation, _input, _filling).ConfigureAwait(false);
                aim = AimAt(found);
            }
            catch (Exception cause)
            {
                var gone = cause is EngineException { Code: EngineErrorCodes.NodeStale };
                if (!gone || _filling || aim.Blocked is not null)
                {
                    throw;
                }
            }
        }

        if (aim.Blocked == Blocked.ScrolledAway)
        {
            throw Support.NotActionable($"node {entry.Id} is off screen; scroll it into view first. Nothing was sent.");
        }

        if (aim.Blocked == Blocked.OffScreen)
        {
            throw Errors.Covered(
                $"node {entry.Id} is off screen, and nothing it is in scrolls it into view. Nothing was sent."
            );
        }

        if (
            aim.Blocked == Blocked.UnderTheKeyboard
            && _filling
            && _host.Options.Platform == Platform.Android
            && found.Node.States?.Focused == true
        )
        {
            return aim;
        }

        if (aim.Blocked == Blocked.UnderTheKeyboard)
        {
            throw Errors.Covered(Support.UnderKeyboard($"node {entry.Id}"));
        }

        if (aim.Blocked == Blocked.Covered)
        {
            throw Errors.Covered(
                $"node {entry.Id} is covered where a tap would land, or scrolled out of view. Nothing was sent."
            );
        }

        return aim;
    }

    private FieldFocusState? FieldFocus(NodeBinding field)
    {
        var screen = _host.Rest.Unchanged;
        var (role, states) = (field.Node.Role, field.Node.States);
        if (screen?.Capture.FocusRead is null || !screen.Read.Complete || field.Aim is null || role != "textbox")
        {
            return null;
        }

        if (states?.Disabled == true || states?.Hidden == true || states?.Secure == true || states?.Readonly == true)
        {
            return null;
        }

        if (!screen.Index.Any(entry => entry.Id == field.Id))
        {
            return null;
        }

        if (screen.Index.Any(entry => entry.Id != field.Id && entry.Node.States?.Focused == true))
        {
            return null;
        }

        if (screen.Capture.FocusRead == FocusRead.Transition)
        {
            return FieldFocusState.Pending;
        }

        return states?.Focused == true ? FieldFocusState.Confirmed : null;
    }

    private NodeBinding Current(NodeBinding entry)
    {
        var latest = _host.Rest.Latest;
        if (latest is null || ReferenceEquals(entry.Read, latest.Read))
        {
            return entry;
        }

        var found = Screens.SamePlace(entry, latest.Index);
        if (found is null)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"node {entry.Id} changed since it was located; re-resolve",
                retryable: true
            );
        }

        return Screens.BindNode(found, latest, entry.LocatedBy);
    }

    private NodeBinding DropTarget(NodeRef toRef)
    {
        var entry = _resolveRef(toRef);
        if (_covered is null)
        {
            return Current(entry);
        }

        var latest = _host.Rest.Latest;
        if (latest is null || entry.LocatedBy is null)
        {
            throw SurfaceNodeAction.CoverMoved(entry);
        }

        return Screens.BindNode(OnlyMatch(entry.LocatedBy, entry, latest.Index, false), latest, entry.LocatedBy);
    }

    private ProjectedNode OnlyMatch(
        LocatorExpression locatedBy,
        NodeBinding original,
        IReadOnlyList<ProjectedNode> index,
        bool keyed
    )
    {
        var matches = Locate.ResolveExpression(locatedBy, index, _host.Options.Platform);
        var found = matches.Count > 0 ? matches[0] : null;
        if (matches.Count != 1 || found is null)
        {
            throw SurfaceNodeAction.CoverMoved(original);
        }

        if (keyed && !Keyboard.TypesIntoNode(found.Node, Nodes.MayTakeText(found.Node)))
        {
            throw Support.NotActionable(
                $"node {original.Id} stopped taking keys while it waited for its cover to go, so the key would reach whichever field has focus; nothing was sent"
            );
        }

        if (found.Node.Role != original.Node.Role)
        {
            throw SurfaceNodeAction.CoverMoved(original);
        }

        return found;
    }

    [GeneratedRegex(@"^[0-9]{2,}\z")]
    private static partial Regex DigitRun();

    private enum FieldFocusState
    {
        Pending,
        Confirmed,
    }

    private sealed record CoveredRefusal(Exception Cause, LocatorExpression LocatedBy);
}
