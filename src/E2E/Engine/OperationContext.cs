// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Who acts: a test's own deterministic step, or the agent acting on a screen it observed. A deterministic step verifies its outcome with
/// <c>expect</c>, so an engine may act as soon as the target holds still. An agent reads the screen right after acting, so an engine may wait
/// for the transition to end first. .NET-only: upstream's <c>origin</c> is the string union <c>'test' | 'agent'</c>.
/// </summary>
public enum OperationOrigin
{
    /// <summary>A test's own step.</summary>
    Test,

    /// <summary>The agent.</summary>
    Agent,
}

/// <summary>
/// What an engine call carries about the call itself. Upstream's <c>OperationContext</c>. <c>origin</c>, <c>runId</c> and <c>attemptId</c> are
/// members here: upstream's <c>signal</c> is the <see cref="CancellationToken"/> every engine call takes, and <c>timeoutMs</c> is <see cref="Timeout"/> (or the per-call
/// timeout of a read, such as <see cref="IEngineSession.ObserveAsync(TimeSpan, CancellationToken)"/>).
/// </summary>
/// <param name="Origin">Who asked. Upstream's <c>origin</c>.</param>
public sealed record OperationContext(OperationOrigin Origin)
{
    /// <summary>
    /// The caller's cancellation for the call. Upstream's <c>signal</c>: the SPI adapter (<c>createEngineSession</c>) reads it, and the port's engine calls
    /// take it as their <see cref="CancellationToken"/> argument. Default: never cancelled.
    /// </summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// .NET-only: the token that cancels when the call's budget ran out, as opposed to the caller stopping it. Upstream tells the two by the
    /// abort reason of <c>signal</c> (<c>isTimeoutReason</c>); a <see cref="CancellationToken"/> carries no reason. The owner of the budget
    /// links <see cref="Signal"/> to it, so <see cref="Signal"/> cancels as well. An engine reads a cancelled <see cref="Signal"/> as
    /// <c>OPERATION_TIMEOUT</c> when this one is cancelled too, and as <c>CANCELLED</c> otherwise. Default: never cancelled.
    /// </summary>
    public CancellationToken TimeoutSignal { get; init; }

    /// <summary>
    /// The run id. Upstream's <c>runId</c>. The runtime fills it in before the call reaches the engine; <see cref="Test"/> and <see cref="Agent"/>
    /// carry none (.NET-only: they are shared values, and the properties are <c>init</c> with an empty default so a context built before they existed
    /// still compiles).
    /// </summary>
    public string RunId { get; init; } = "";

    /// <summary>The attempt id: the one <see cref="EngineStartOptions.AttemptId"/> named at start. Upstream's <c>attemptId</c>. Filled in like <see cref="RunId"/>.</summary>
    public string AttemptId { get; init; } = "";

    /// <summary>
    /// The time the engine has for the call, at least 1 ms. Upstream's <c>timeoutMs</c>. A web engine uses it as the timeout of the action it
    /// performs; null (a context built by hand) leaves the engine its own action timeout.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Names the first screen of a session wherever a screen id goes (<see cref="Screen"/>, <see cref="EngineScreensSpec"/>): the one the app showed
    /// first since the last launch, restart, or reset. A test's <c>screen</c> is pinned to it. Once it has closed it stays closed, and a call that
    /// names it fails, until the session has no open screen and opens one again. It shares the namespace of <see cref="EngineScreen.Id"/> and is
    /// never one: no engine may give a screen this id. Upstream's <c>FIRST_SCREEN</c>.
    /// </summary>
    public const string FirstScreen = "first";

    /// <summary>
    /// The screen the call reads or acts on: an id <see cref="EngineScreensSpec.List"/> gave, or <see cref="FirstScreen"/>. Null, the call goes to
    /// the active screen. Only an engine that declares <c>screens</c> receives one. Naming a screen never makes it the active one. A screen that has
    /// closed is <c>ACTION_FAILED</c>, never a read of another screen in its place. A call with no screen of its own (a restart, a state capture)
    /// ignores it. Upstream's <c>screen</c>.
    /// </summary>
    public string? Screen { get; init; }

    /// <summary>
    /// A best-effort read of the harness's own (failure evidence, a held screen, a hint, the attempt's video), which leaves a pending <c>error</c>
    /// event for the step or the settle it fails. The engine never sees it. Upstream's <c>SessionCall.diagnostic</c>.
    /// </summary>
    public bool Diagnostic { get; init; }

    /// <summary><paramref name="operation"/> as a diagnostic read. Upstream's <c>diagnosticCall</c> (<c>engine/surface.ts</c>).</summary>
    public static OperationContext DiagnosticCall(OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation with { Diagnostic = true };
    }

    /// <summary>A test's own step: an engine may act without settling.</summary>
    public static OperationContext Test { get; } = new(OperationOrigin.Test);

    /// <summary>The agent: an engine may wait for the transition to end first.</summary>
    public static OperationContext Agent { get; } = new(OperationOrigin.Agent);
}
