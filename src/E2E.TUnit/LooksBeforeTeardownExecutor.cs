// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using TUnit.Core;
using TUnit.Core.Interfaces;
using TUnitContext = global::TUnit.Core.TestContext;

namespace E2E.TUnit;

/// <summary>What the test body did: it threw, it skipped itself, or it ran to the end (with the soft failures it kept, closed).</summary>
internal sealed record TestOutcome(Exception? Failure, string? Skipped, TestException? Soft = null);

/// <summary>
/// Wraps the test method, so the app is looked at the moment the body fails, as upstream does. A derived
/// <c>[After(Test)]</c> hook runs after the method, and runs before this fixture's own, so it could navigate away first.
/// The wrapper also keeps what the body did, because TUnit sets the test result only after its hooks have run.
/// </summary>
public sealed class LooksBeforeTeardownExecutor : ITestExecutor
{
    private static readonly ConditionalWeakTable<TUnitContext, TestOutcome> Outcomes = new();

    internal static void Forget(TUnitContext context) => Outcomes.Remove(context);

    internal static TestOutcome? OutcomeOf(TUnitContext context) =>
        Outcomes.TryGetValue(context, out var outcome) ? outcome : null;

    [SlopwatchSuppress("SW003", "A settle the run cancelled is secondary: the body's own failure stays the verdict")]
    public async ValueTask ExecuteTest(TUnitContext context, Func<ValueTask> action)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(action);
        // The body runs in its poll scope, as the in-memory runner runs it (upstream's `runInPollScope(bodyPolls, mainWork)`):
        // starting it here keeps that scope in its flow, so a body a timeout abandons reads an ended budget wherever it
        // resumes, while this executor — and the hooks that follow it — stay out of the body's scope.
        var polls = (context.Metadata.TestDetails.ClassInstance as E2ETest)?.CurrentSession?.BodyPolls;
        try
        {
            await (
                polls is null ? action().AsTask() : PollScopes.RunInPollScope(polls, () => action().AsTask())
            ).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            BodyDone(context);
            var outcome = Outcome(ex);
            // What the body left running is noted beside its failure; a skip keeps its verdict alone.
            if (context.Metadata.TestDetails.ClassInstance is E2ETest { CurrentSession: { } session })
            {
                await session
                    .NoteNotAwaitedAsync(outcome.Skipped is { } skipped ? new SkipException(skipped) : ex)
                    .ConfigureAwait(false);
            }

            // A soft failure outranks a skip, as in the other adapters. TUnit reports a body that threw a skip as skipped, whatever its
            // hooks throw after it, so the failure is thrown here in place of the skip. The session caches the close, so the after-test hook gets the same one.
            if (
                outcome.Skipped is not null
                && context.Metadata.TestDetails.ClassInstance is E2ETest fixture
                && fixture.CloseSoftFailures() is { } soft
            )
            {
                Outcomes.AddOrUpdate(context, new TestOutcome(soft, null));
                await LookAsync(context, soft).ConfigureAwait(false);
                throw new TestException(
                    soft.Code,
                    soft.Message + Environment.NewLine + "Skipped: " + outcome.Skipped,
                    ex
                );
            }

            Outcomes.AddOrUpdate(context, outcome);
            if (outcome.Failure is not null)
            {
                // A handler failure after the body's own is only collected, so it does not reach the next test. A cancelled settle is secondary too: the body's failure stays primary.
                try
                {
                    await SettleLateAsync(context).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Dropped behind the body's failure.
                }

                await LookAsync(context, outcome.Failure).ConfigureAwait(false);
            }

            throw;
        }

        BodyDone(context);

        // A route or dialog handler that failed after the last step fails the attempt here, as a step would.
        Exception? late;
        try
        {
            late = await SettleLateAsync(context).ConfigureAwait(false);
        }
        catch (OperationCanceledException cancelled)
        {
            // The body passed, so a cancelled run is the result: the cache must not record a pass.
            Outcomes.AddOrUpdate(context, new TestOutcome(cancelled, null));
            throw;
        }

        if (late is not null)
        {
            Outcomes.AddOrUpdate(context, new TestOutcome(late, null));
            await LookAsync(context, late).ConfigureAwait(false);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(late);
        }

        // Soft failures fail the test when the after-test hook runs. The app is looked at now, before a derived teardown can move it.
        // The close drains the failures, so the outcome keeps them for the hook. A body that passed is checked for an uncaught app
        // error now, the evidence captured before a derived [After(Test)] hook navigates away; the failure is reported at OnTestEnd.
        var kept = context.Metadata.TestDetails.ClassInstance is E2ETest owner ? owner.CloseSoftFailures() : null;
        Outcomes.AddOrUpdate(context, new TestOutcome(null, null, kept));
        if (kept is not null)
        {
            await LookAsync(context, kept).ConfigureAwait(false);
        }
        else if (context.Metadata.TestDetails.ClassInstance is E2ETest fixture)
        {
            await fixture
                .NoteAppErrorsAfterBodyAsync(E2ETest.TestMethodOf(context.Metadata.TestDetails))
                .ConfigureAwait(false);
        }
    }

    // What runs after the test method (a derived [After(Test)] hook) is a teardown: Slow() and SetTimeout() are refused from there.
    private static void BodyDone(TUnitContext context) =>
        (context.Metadata.TestDetails.ClassInstance as E2ETest)?.BodyDone();

    private static async Task<Exception?> SettleLateAsync(TUnitContext context)
    {
        if (context.Metadata.TestDetails.ClassInstance is not E2ETest fixture)
        {
            return null;
        }

        try
        {
            await fixture.SettleLateAsync(context.Execution.CancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The failure is the handler's: it becomes the test's result, or is dropped behind an earlier one.
            return ex;
        }
    }

    private static TestOutcome Outcome(Exception ex) =>
        ex.GetType().Name == "SkipTestException" ? new TestOutcome(null, ex.Message) : new TestOutcome(ex, null);

    private static async Task LookAsync(TUnitContext context, Exception failure)
    {
        if (context.Metadata.TestDetails.ClassInstance is not E2ETest fixture)
        {
            return;
        }

        try
        {
            await fixture.CaptureEvidenceOf(failure).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The look is a courtesy: the test's own failure is the one to report.
        }
    }
}
