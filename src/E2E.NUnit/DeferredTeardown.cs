// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using NUnit.Framework.Internal;

namespace E2E.NUnit;

public abstract partial class E2ETest
{
    private static readonly MethodInfo? CurrentContextSetter = typeof(TestExecutionContext)
        .GetProperty(nameof(TestExecutionContext.CurrentContext), BindingFlags.Public | BindingFlags.Static)
        ?.GetSetMethod(nonPublic: true);

    /// <summary>
    /// Runs the test's NUnit <c>[TearDown]</c> methods and the final <c>failOnAppError</c> check at <c>close_session</c>, as upstream's
    /// standalone test does, and returns the failures as cleanup errors whose phase is <c>afterEach</c>.
    /// </summary>
    [E2E.SlopwatchSuppress("SW003", "When NUnit has no current context to restore, the deferred teardown still runs")]
    internal async Task<IReadOnlyList<Exception>> RunDeferredTeardownAsync(
        E2ESession session,
        MethodInfo? method,
        DeferredTeardownState state,
        bool bodyPassed
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(state);
        List<Exception> errors = [];
        TestExecutionContext? previous = null;
        try
        {
            previous = TestExecutionContext.CurrentContext;
        }
#pragma warning disable CA1031 // No current context to restore is fine: the teardown still runs.
        catch (Exception)
#pragma warning restore CA1031
        { }

        CurrentContextSetter?.Invoke(null, [state.Context]);
        var fixture = state.Fixture as E2ETest;
        fixture?.AdoptSession(session);
        using var hostBinding = SessionHandover.BindHost(state.HostConfig, state.HostTarget, state.HostServices);
        using var teardownAttempt = session.BodyAttempt is { } body ? Attempts.PublishAttempt(body) : null;
        session.EnterTeardownBudget(CancellationToken.None);
        try
        {
            state.Context.TestObject = state.Fixture;
            state.Context.CurrentTest.Fixture = state.Fixture;
            await RunDeferredTearDownsAsync(session, state, errors).ConfigureAwait(false);
            session.EnterTeardownBudget(CancellationToken.None);

            try
            {
                await session.SettleAttemptAsync(CancellationToken.None).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The reported error is the teardown's, after the body's.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                errors.Add(new TeardownFailure(AsTeardownError(ex), "afterEach"));
            }

            if (bodyPassed && FailsOnAppError(method))
            {
                try
                {
                    if (await AppErrorsAfterTeardownAsync(session, method).ConfigureAwait(false) is { } appErrors)
                    {
                        session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                        errors.Add(new TeardownFailure(appErrors, "afterEach"));
                    }
                }
#pragma warning disable CA1031 // A failure closing the guests is a teardown failure too.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    errors.Add(new TeardownFailure(AsTeardownError(ex), "afterEach"));
                }
            }
        }
        finally
        {
            if (fixture is not null)
            {
                _ = fixture.TakeSession();
            }

            if (previous is not null)
            {
                CurrentContextSetter?.Invoke(null, [previous]);
            }
        }

        return errors;
    }

    private static async Task RunDeferredTearDownsAsync(
        E2ESession session,
        DeferredTeardownState state,
        List<Exception> errors
    )
    {
        foreach (var level in state.Levels)
        {
            foreach (var method in level)
            {
                var timedOut = CancellationToken.None;
                var polls = new PollScope("the afterEach hook");
                try
                {
                    using var hookBudget = session.EnterHookBudget(CancellationToken.None, out timedOut);
                    await PollScopes
                        .RunInPollScope(polls, async () =>
                        {
                            var invoked = method.Invoke(method.IsStatic ? null : state.Fixture, null);
                            Task awaiting = invoked switch
                            {
                                Task task => task,
                                ValueTask valueTask => valueTask.AsTask(),
                                _ => Task.CompletedTask,
                            };
                            await awaiting.WaitAsync(timedOut).ConfigureAwait(false);
                        })
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (timedOut.IsCancellationRequested
                        && (ex is OperationCanceledException || ex is E2EException { Code: "CANCELLED" })
                    )
                {
                    _ = polls.Close();
                    await polls.SettleAsync().ConfigureAwait(false);
                    errors.Add(
                        new TeardownFailure(new TestException("TEST_TIMEOUT", $"{method.Name} timed out"), "afterEach")
                    );
                    break;
                }
#pragma warning disable CA1031 // Each level stops at its first failure, as NUnit's teardown does, and the next level still runs.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    _ = polls.Close();
                    await polls.SettleAsync().ConfigureAwait(false);
                    errors.Add(new TeardownFailure(AsTeardownError(Unwrap(ex)), "afterEach"));
                    break;
                }

                var notAwaited = polls.Close();
                await polls.SettleAsync().ConfigureAwait(false);
                if (notAwaited is not null)
                {
                    errors.Add(new TeardownFailure(notAwaited, "afterEach"));
                    break;
                }
            }
        }
    }

    private static Exception Unwrap(Exception cause) =>
        cause is TargetInvocationException { InnerException: { } inner } ? inner : cause;

    private static Exception AsTeardownError(Exception cause) =>
        cause is E2EException ? cause : new TestException("TEST_FAILED", cause.Message, cause);
}
