// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

namespace E2E.NUnit;

/// <summary>
/// Wraps the test method, so the app is looked at the moment the body fails, as upstream does. A derived [TearDown] runs
/// after the method, and an <see cref="ITestAction"/> runs after that, so neither can look before the teardown does.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class LooksBeforeTeardownAttribute : Attribute, IWrapTestMethod
{
    public TestCommand Wrap(TestCommand command) => new LookAtFailureCommand(command);

    private sealed class LookAtFailureCommand(TestCommand inner) : DelegatingTestCommand(inner)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            TestResult result;
            try
            {
                // The body runs in its poll scope, as the in-memory runner runs it (upstream's `runInPollScope(bodyPolls, mainWork)`):
                // a body a timeout abandons keeps that scope in its flow, so what it does once it resumes reads an ended budget
                // whichever phase runs then, the teardown's included. Restoring the scope as the method returns keeps this
                // flow — and the teardown that follows it — out of the body's scope.
                var polls = (context.TestObject as E2ETest)?.CurrentSession?.BodyPolls;
                result = polls is null
                    ? innerCommand.Execute(context)
                    : PollScopes.RunInPollScope(polls, () => innerCommand.Execute(context));
            }
            catch (Exception ex)
            {
                (context.TestObject as E2ETest)?.BodyDone();
                // NUnit wraps what a method that is not async throws.
                var thrown = ex is NUnitException { InnerException: { } inner } ? inner : ex;
                // Assert.Pass passes by throwing: what it left running fails it, as a body that returned.
                (context.TestObject as E2ETest)?.KeepBodyThrown(thrown);
                (context.TestObject as E2ETest)?.NoteBodyAssertions(context.CurrentResult);
                if (thrown is SuccessException && Settle(context) is { } leftRunning)
                {
                    Look(context, leftRunning);
                    throw leftRunning;
                }

                // The body failed first: what it left running is noted beside its failure, and a handler failure that lands after it is collected so
                // it does not reach the next test. The body's own failure stays the verdict.
                NoteNotAwaited(context, thrown);
                Settle(context);
                Look(context, ex);
                // Swallowed, so a derived [TearDown] sees the test as failed, as after a body that returned.
                if (
                    thrown is SuccessException
                    && (context.TestObject as E2ETest)?.FailPassedAfterSoftFailure(passed: true) == true
                )
                {
                    return context.CurrentResult;
                }

                throw;
            }

            (context.TestObject as E2ETest)?.BodyDone();
            (context.TestObject as E2ETest)?.NoteBodyAssertions(context.CurrentResult);

            // A route or dialog handler that failed after the last step fails the attempt here, as a step would.
            var late = Settle(context);
            if (late is not null && result.ResultState.Status is TestStatus.Passed or TestStatus.Warning)
            {
                result.SetResult(ResultState.Failure, late.Message, late.StackTrace);
                (context.TestObject as E2ETest)?.KeepLate(late);
                Look(context, late);
                return result;
            }

            // The body passed: an uncaught app error it met is noted now, and its screen captured before a derived [TearDown] navigates away.
            if (late is null && result.ResultState.Status == TestStatus.Passed)
            {
                (context.TestObject as E2ETest)?.NoteAppErrorsAfterBody();
            }

            Look(context, null);
            return result;
        }

        private static void NoteNotAwaited(TestExecutionContext context, Exception thrown)
        {
            if ((context.TestObject as E2ETest)?.CurrentSession is not { } session)
            {
                return;
            }

            // NUnit ends a test it skips by throwing: a skip keeps its verdict alone.
            var skipped = thrown is ResultStateException { ResultState.Status: not TestStatus.Failed };
            session.NoteNotAwaitedAsync(skipped ? new SkipException(thrown.Message) : thrown).GetAwaiter().GetResult();
        }

        private static Exception? Settle(TestExecutionContext context)
        {
            if (context.TestObject is not E2ETest fixture)
            {
                return null;
            }

            try
            {
                fixture.SettleLate().GetAwaiter().GetResult();
                return null;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
#pragma warning disable CA1031 // The failure is the handler's: it becomes the test's result, or is dropped behind an earlier one.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                return ex;
            }
        }

        // A skip or a pass is no failure, unless an Expect.Soft failed before it: that fails the test, as the teardown reports.
        private static void Look(TestExecutionContext context, Exception? thrown)
        {
            var failure = thrown
                is not null
                    and not ResultStateException
                    {
                        ResultState.Status: TestStatus.Skipped or TestStatus.Inconclusive or TestStatus.Passed
                    }
                ? thrown
                : SoftFailureOf(context);
            if (failure is null || context.TestObject is not E2ETest fixture)
            {
                return;
            }

            try
            {
                fixture.CaptureEvidenceOf(failure).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                // The look is a courtesy: the test's own failure is the one to report.
            }
        }

        // The soft failures of the body, or else any assertion it recorded and caught, which fails the test too.
        private static TestException? SoftFailureOf(TestExecutionContext context)
        {
            if (
                context.TestObject is E2ETest { CurrentSession: { } session } fixture
                && fixture.SoftFailureOf(session) is { } soft
            )
            {
                return soft;
            }

            var failed = context.CurrentResult.AssertionResults.FirstOrDefault(assertion =>
                assertion.Status == AssertionStatus.Failed
            );
            return failed is null ? null : new TestException("TEST_FAILED", failed.Message);
        }
    }
}
