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

    /// <summary>A test's own step: an engine may act without settling.</summary>
    public static OperationContext Test { get; } = new(OperationOrigin.Test);

    /// <summary>The agent: an engine may wait for the transition to end first.</summary>
    public static OperationContext Agent { get; } = new(OperationOrigin.Agent);
}
