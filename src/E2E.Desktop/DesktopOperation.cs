// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// The operation with one deadline: <see cref="TimeoutMs"/> reads what is left of the budget the call started with, so every call an action
/// makes (a press that focuses first, a type that clears first) shares one budget instead of each getting the whole of it. .NET-only: upstream
/// passes an <c>OperationContext</c> whose <c>signal</c> and <c>timeoutMs</c> this carries, and <c>withDeadline</c> in <c>surface.ts</c> makes the
/// getter; the port's <see cref="OperationContext"/> holds a <see cref="TimeSpan"/> and the token comes as an argument.
/// </summary>
public sealed class DesktopOperation
{
    private readonly long _deadline;

    /// <summary>An operation whose budget of <paramref name="timeoutMs"/> counts from now.</summary>
    public DesktopOperation(
        OperationOrigin origin,
        int timeoutMs,
        CancellationToken signal,
        string? screen = null,
        CancellationToken timeoutSignal = default
    )
    {
        Origin = origin;
        Signal = signal;
        TimeoutSignal = timeoutSignal;
        Screen = screen;
        BudgetMs = Math.Max(timeoutMs, 0);
        _deadline = Stopwatch.GetTimestamp() + (long)(Math.Max(timeoutMs, 0) * (Stopwatch.Frequency / 1000.0));
    }

    /// <summary>Who acts: the agent settles after an action, a test's own step does not. Upstream's <c>origin</c>.</summary>
    public OperationOrigin Origin { get; }

    /// <summary>The window the call reads or acts on: an id a listing gave, or <see cref="OperationContext.FirstScreen"/>. Null, the call goes to the active window. Upstream's <c>screen</c>.</summary>
    public string? Screen { get; }

    /// <summary>The caller's cancellation. Upstream's <c>signal</c>.</summary>
    public CancellationToken Signal { get; }

    /// <summary>
    /// .NET-only: <see cref="OperationContext.TimeoutSignal"/>, cancelled when <see cref="Signal"/> ended because the call's budget ran out
    /// (upstream tells it by the abort reason of <c>signal</c>). Default: never.
    /// </summary>
    public CancellationToken TimeoutSignal { get; }

    /// <summary>The budget the operation started with, in milliseconds. Upstream's <c>timeoutMs</c>, which does not count down.</summary>
    public int BudgetMs { get; }

    /// <summary>This operation with its whole budget again, counted from now: what a read of a wait gets, as upstream's constant <c>timeoutMs</c> does. .NET-only.</summary>
    public DesktopOperation Fresh() => new(Origin, BudgetMs, Signal, Screen, TimeoutSignal);

    /// <summary>What is left of the budget, in milliseconds, never below zero.</summary>
    public int TimeoutMs
    {
        get
        {
            var left = (_deadline - Stopwatch.GetTimestamp()) * 1000.0 / Stopwatch.Frequency;
            return left <= 0 ? 0 : (int)Math.Min(Math.Ceiling(left), int.MaxValue);
        }
    }

    /// <summary>This operation with the budget it has left starting now. Upstream's <c>withDeadline</c>.</summary>
    public DesktopOperation WithDeadline() => new(Origin, TimeoutMs, Signal, Screen, TimeoutSignal);

    /// <summary>This operation naming no window: the whole app's, as a launch is. Upstream's <c>const { screen: _named, ...appWide } = context</c>.</summary>
    public DesktopOperation WithoutScreen() => new(Origin, TimeoutMs, Signal, null, TimeoutSignal);

    /// <summary>The operation of a session call: the budget, its origin, and the caller's token.</summary>
    internal static DesktopOperation Of(OperationContext context, TimeSpan fallback, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(context);
        var budget = context.Timeout ?? fallback;
        var token = context.Signal.CanBeCanceled && !signal.CanBeCanceled ? context.Signal : signal;
        return new DesktopOperation(
            context.Origin,
            (int)Math.Min(budget.TotalMilliseconds, int.MaxValue),
            token,
            context.Screen,
            // The timeout signal belongs to the call's own signal, not to a token the caller passed in its place.
            token == context.Signal
                ? context.TimeoutSignal
                : default
        );
    }
}
