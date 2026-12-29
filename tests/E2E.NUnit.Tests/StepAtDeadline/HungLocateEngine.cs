// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.NUnit.Tests.StepAtDeadline;

/// <summary>
/// Upstream's <c>createFakeEngine({ locate: unanswered })</c> (<c>tests/helpers/fake-engine.ts</c>) for a test the framework runs: the web engine, whose
/// handle's <c>locate</c> is one the app never answers. It ends when its budget does, as an engine's own timer ends it, or when it is cancelled.
/// </summary>
internal sealed class HungLocateEngine(List<TimeSpan> locateBudgets)
{
    /// <summary>Whether a <c>locate</c> is the one the app never answers; before, it is the engine's (the fixture's own set-up reads the screen).</summary>
    public volatile bool NeverAnswers;

    /// <summary>The budgets the engine's locate calls were handed, in order.</summary>
    public List<TimeSpan> LocateBudgets { get; } = locateBudgets;

    /// <summary>The web engine with its handles' <c>locate</c> hung. One instance, since core keys what it prepared on the engine.</summary>
    public Engine<WebResource> Engine => field ??= Hang(WebEngine.Create());

    private Engine<WebResource> Hang(Engine<WebResource> inner) =>
        inner with
        {
            Start = async options =>
            {
                var worker = await inner.Start!(options).ConfigureAwait(false);
                return new EngineWorker
                {
                    Open = async open => Hang(await worker.Open(open).ConfigureAwait(false)),
                    Dispose = worker.Dispose,
                };
            },
        };

    private EngineSessionHandle Hang(EngineSessionHandle handle) =>
        handle with
        {
            Locate = (expression, call) =>
            {
                if (!NeverAnswers)
                {
                    return handle.Locate!(expression, call);
                }

                lock (LocateBudgets)
                {
                    LocateBudgets.Add(call.Timeout);
                }

                return UnansweredAsync(call.Timeout, call.Signal);
            },
        };

    private static async Task<IReadOnlyList<SemanticNode>> UnansweredAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await Task.Delay(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new EngineException("CANCELLED", "locate cancelled");
        }

        throw new EngineException("OPERATION_TIMEOUT", "locate timed out");
    }
}
