// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Reflection;
using TUnit.Core;
using TUnit.Core.Enums;
using TUnit.Core.Exceptions;
using TUnit.Core.Executors;
using TUnit.Core.Interfaces;
using TUnitContext = global::TUnit.Core.TestContext;

namespace E2E.TUnit;

/// <summary>
/// Base class for a TUnit test that drives the app. A before-test hook starts one engine session.
/// An after-test hook commits the replay cache from the TUnit result: a pass or a skip records
/// verified acts, a failure evicts the unverified ones it recorded or replayed, and a cancelled test
/// leaves the cache alone. A derived <c>[After(Test)]</c> hook that throws fails the test, and the cache sees that failure: the commit
/// runs when TUnit ends the test, because the result holds the hook's failure only then. The first attempt can replay. <c>[Retry]</c> attempts call the model and still
/// record. TUnit builds one instance per test, so the session lives on the instance.
/// Each <c>Expect.Soft</c> failure is kept on the session. The test body runs on, and the test
/// fails when its after-test hook runs, with every soft failure in one message.
/// Settings come from <see cref="E2EFixture"/>.
/// </summary>
[TestExecutor<LooksBeforeTeardownExecutor>]
public abstract class E2ETest : E2EFixture, ITestEndEventReceiver, ITestRegisteredEventReceiver
{
    /// <summary>
    /// The test's title: its cache identity, and the <c>Test:</c> line every prompt's context opens with.
    /// The default is the class and method name, with every argument in full, so each test and
    /// each data row keeps its own replay. The TUnit display name is not used, because a display name
    /// can be changed by an attribute or shortened for long arguments. A generic class is written
    /// with its type arguments by simple name, as NUnit writes it, so a new assembly version does
    /// not change the title.
    /// </summary>
    protected virtual string CacheTitle(TUnitContext test)
    {
        ArgumentNullException.ThrowIfNull(test);
        var details = test.Metadata.TestDetails;
        var name = TypeDisplayName.GetDisplayName(details.ClassType) + "." + details.MethodName;
        return details.TestMethodArguments.Length > 0
            ? name
                + "("
                + string.Join(
                    ", ",
                    details.TestMethodArguments.Select(argument =>
                        ArgumentTitle.Format(argument, details.TestMethodArguments.Length > 1)
                    )
                )
                + ")"
            : name;
    }

    // TUnit numbers each repeat case as the last dot-separated segment of its test id (and marks an inherited method after it).
    private static int RepeatIndexOf(TUnitContext context)
    {
        var id = context.Metadata.TestDetails.TestId;
        var tail = id[(id.LastIndexOf('.') + 1)..];
        if (tail.IndexOf("_inherited", StringComparison.Ordinal) is var inherited and >= 0)
        {
            tail = tail[..inherited];
        }

        return int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out var repeat) ? repeat : 0;
    }

    /// <summary>
    /// .NET-only: the cancellation token of the before-test hook that starts the session (TUnit's hook timeout and the run's cancellation).
    /// <see cref="E2EFixture.CreateEngine"/> runs inside that hook and can wait on it, so a subclass that blocks there passes this token, not the test's.
    /// </summary>
    protected CancellationToken SessionStartToken { get; private set; }

    /// <summary>
    /// Skips the running test as fixme when <paramref name="condition"/> holds (upstream's <c>test.fixme(condition, reason)</c>). The skip reports
    /// the cause <c>fixme</c> and the reason <c>fixme</c>, or <c>fixme: &lt;reason&gt;</c> for a reason that is not blank. Like <c>Skip.Test</c>
    /// it ends the test method at once. A call from a setup test fails it with the message "Fixme() cannot skip a setup test" (the report code is <c>INVALID_ARGUMENT</c>); a call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>.
    /// </summary>
    public void Fixme(bool condition = true, string? reason = null)
    {
        if (E2E.Internal.Skip.FixmeRunningTest(CurrentSession, condition, reason) is { } skip)
        {
            Skip.Test(skip.Reason);
        }
    }

    /// <summary>
    /// Changes the running test's timeout from its body or a set-up, counted from the start of the attempt like the configured
    /// <c>timeout</c>, which it replaces for this attempt (upstream's <c>test.setTimeout(timeout)</c>). A timeout shorter than the time already
    /// spent times the test out at once. A timeout that is not a positive whole number of milliseconds, or above 2147483647, and a call from code
    /// the test left running after its attempt ended are test errors, <c>INVALID_ARGUMENT</c>. A call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>. A call from a teardown (a derived <c>[After(Test)]</c> hook, after the test method returned) is refused too.
    /// </summary>
    public void SetTimeout(TimeSpan timeout)
    {
        var attempt = Attempts.CurrentAttempt();
        if (attempt is null && E2E.Internal.TestTimeout.CurrentSuiteHook() is null && !E2E.PollScopes.LeftRunning())
        {
            throw new InvalidOperationException(
                "SetTimeout(timeout) must be called inside a test body or a set-up; to set a test's timeout ahead of time, set the timeout in the configuration"
            );
        }

        E2E.Internal.TestTimeout.SetRunningTestTimeout(attempt, timeout, _bodyDone);
    }

    /// <summary>
    /// Triples the running test's timeout in force when <paramref name="condition"/> holds, as Playwright's <c>test.slow()</c> does (upstream's
    /// <c>test.slow(condition, reason)</c>): once per attempt, so a second call does nothing, and a retry is slowed again. After
    /// <see cref="SetTimeout"/> it triples that timeout. <paramref name="reason"/> is not reported. It follows <see cref="SetTimeout"/>'s rules: a call from a
    /// teardown or code the test left running after it ended is a test error, <c>INVALID_ARGUMENT</c>, and a call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>.
    /// </summary>
    public void Slow(bool condition = true, string? reason = null)
    {
        var attempt = Attempts.CurrentAttempt();
        if (attempt is null && E2E.Internal.TestTimeout.CurrentSuiteHook() is null && !E2E.PollScopes.LeftRunning())
        {
            throw new InvalidOperationException(
                "Slow() triples the running test's timeout and must be called inside a test body or a set-up; to give every test in a group more time, call Slow() in a set-up, or set the timeout in the configuration"
            );
        }

        E2E.Internal.TestTimeout.SlowRunningTest(attempt, condition, _bodyDone);
    }

    /// <summary>
    /// Runs <paramref name="body"/> as one step named <paramref name="title"/> and returns what it returns (upstream's <c>test.step(title, body)</c>).
    /// Reports show the title, with the calls <paramref name="body"/> makes nested under it; steps nest. The step fails when <paramref name="body"/>
    /// throws, and the error goes on to the test. A blank title is a test error, <c>INVALID_ARGUMENT</c>; a call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>, and one from code the test left running after it ended is cancelled.
    /// </summary>
    public Task<T> Step<T>(string title, Func<Task<T>> body) => E2E.Internal.TestStep.RunAsync(title, body);

    /// <inheritdoc cref="Step{T}(string, Func{Task{T}})"/>
    public Task Step(string title, Func<Task> body) => E2E.Internal.TestStep.RunAsync(title, body);

    /// <summary>Set once the test method returned: what runs after it (a derived <c>[After(Test)]</c> hook) comes after the verdict is reached.</summary>
    internal void BodyDone() => _bodyDone = true;

    private bool _bodyDone;

    [Before(HookType.Test)]
    public async Task StartE2ESessionAsync(TUnitContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        _bodyDone = false;
        SessionStartToken = cancellationToken;
        var details = context.Metadata.TestDetails;
        // TUnit reuses one context for every [Retry] attempt, so what an earlier attempt's body did must not read as this attempt's.
        LooksBeforeTeardownExecutor.Forget(context);
        if (RunSelection.ReasonFor(GetType(), details.MethodName, () => DeclaredTarget.Name) is { } leftOut)
        {
            // Its row in the report takes this instance's title.
            await TitleLeftOutAsync(details.MethodName, CacheTitle(context), cancellationToken).ConfigureAwait(false);
            Skip.Test(leftOut);
        }

        RunSelection.SkipIfSetupRan(GetType(), details.MethodName);

        var serial = IsSerial ? Serial.GroupOf(GetType(), () => 0) : null;
        if (serial is not null)
        {
            try
            {
                RejectSerialMember(details);
            }
            catch (TestException refused)
            {
                // A refused member is the group's failure: the later members skip.
                lock (serial.Gate)
                {
                    serial.Failure ??= refused;
                }

                throw;
            }

            Exception? predecessor;
            lock (serial.Gate)
            {
                predecessor = serial.Failure;
            }

            if (predecessor is not null)
            {
                // A member skipped for a failed predecessor never ran: the group's attempt still records it.
                serial.Session?.FinishSerialMember(
                    CacheTitle(context),
                    details.MethodName,
                    new SkipException("a previous test of the serial group failed"),
                    true,
                    TestSourceOf(TestMethodOf(details)),
                    cancellationToken
                );
                Skip.Test("a previous test of the serial group failed");
            }

            if (serial.Session is { } open)
            {
                AdoptSession(open);
                HandOverAttempt();
                var memberMethod = TestMethodOf(details);
                // A member that sets [Platforms] or [Targets] is refused, though it starts no session of its own.
                _ = TargetOptionsOf(memberMethod);
                open.StartSerialMember(
                    CacheTitle(context),
                    details.MethodName,
                    FailsOnAppError(memberMethod),
                    FailOnAppErrorOption(memberMethod) == true
                );
                RequireAppErrorsForMember(memberMethod, CacheTitle(context));
                context.AddAsyncLocalValues();
                return;
            }
        }

        // A test registered with [Fixme] that the run fixture did not collect (an [Explicit] fixture runs alone) is reported here, and skips before its session starts.
        if (TestMethodOf(details)?.GetCustomAttribute<FixmeAttribute>(true) is { } fixme)
        {
            // Upstream's standing: platforms and targets are judged before a skip.
            if (TestMethodOf(details) is { } method && OffTargetWithoutSession(method) is { } offTarget)
            {
                await SkipOffTargetAsync(offTarget, context, cancellationToken).ConfigureAwait(false);
            }

            var discovered = RunSelection
                .Discover([GetType()], GetType().Assembly, includeExplicit: true)
                .FirstOrDefault(test => test.Fixme && test.Title == details.MethodName);
            if (discovered is not null)
            {
                await HostTestFilters
                    .ReportFixmeAsync(Config, discovered, DeclaredTarget, ResultsDirectory, cancellationToken)
                    .ConfigureAwait(false);
                await TitleLeftOutAsync(details.MethodName, CacheTitle(context), cancellationToken)
                    .ConfigureAwait(false);
            }

            Skip.Test(E2E.Internal.Skip.FixmeReason(fixme.Reason));
        }

        var started = StartSessionAsync(
            CacheTitle(context),
            context.Execution.CurrentRetryAttempt + 1,
            null,
            () => LooksBeforeTeardownExecutor.OutcomeOf(context) is { Failure: not null },
            cancellationToken,
            TestMethodOf(details),
            RepeatIndexOf(context)
        );

        // StartSessionAsync reserved the slot a host the test body launches finds its attempt through, in this hook's flow; TUnit hands the body only
        // the async-local values a hook asks it to.
        context.AddAsyncLocalValues();
        try
        {
            await started.ConfigureAwait(false);
            await RequireAppErrorsForSessionAsync().ConfigureAwait(false);
        }
        catch (OffTargetException offTarget)
        {
            await SkipOffTargetAsync(offTarget, context, cancellationToken).ConfigureAwait(false);
        }
        catch (SetupFailedException failure)
        {
            // The setup test that saves the session this test restores failed: the test is reported skipped, as upstream's scheduler does.
            await SkipSetupFailedAsync(failure, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (serial is not null && ex is not OperationCanceledException)
        {
            // The group has no session: its first member failed, so the later ones skip.
            lock (serial.Gate)
            {
                serial.Failure ??= ex;
            }

            throw;
        }

        if (serial is not null)
        {
            // The session is the group's: the first member's instance lets go of it when the member ends.
            lock (serial.Gate)
            {
                serial.Session ??= CurrentSession;
            }
        }
    }

    internal override E2E.Internal.SourceLocation? TestSourceOf(System.Reflection.MethodBase? testMethod) =>
        RunSelection.SourceOf(testMethod);

    internal override IReadOnlyList<Type> CloseGenericSetup(Type definition) => RunSelection.CloseGeneric(definition);

    internal override bool IsSerialLayer(Type layer) => layer.IsDefined(typeof(SerialAttribute), true);

    internal override bool InSerialGroup => IsSerial;

    private bool IsSerial => GetType().IsDefined(typeof(SerialAttribute), true);

    // Upstream refuses a skip inside a serial group at collection (COLLECTION_ERROR); an unfiltered run does not collect, so it is refused here.
    private void RejectSerialMember(TestDetails details)
    {
        var method = TestMethodOf(details);
        if (method?.IsDefined(typeof(FixmeAttribute), true) == true)
        {
            throw new TestException(
                "COLLECTION_ERROR",
                "[Fixme] cannot be used inside a serial group, which skips as one unit; set skip on the serial class instead"
            );
        }

        if (details.TestMethodArguments.Length > 0 || method?.IsDefined(typeof(RetryAttribute), true) == true)
        {
            throw new TestException(
                "COLLECTION_ERROR",
                $"{GetType().Name} is [Serial], so its members run once each: a member with data rows or [Retry] would run its hooks again inside the group"
            );
        }
    }

    /// <summary>
    /// Ends the serial group: completes the session the members shared with the first failure of the group, if any, and disposes it. TUnit runs this
    /// hook once for each class, after its last member.
    /// </summary>
    [After(HookType.Class)]
    public static Task FinishE2ESerialGroupAsync(ClassHookContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Serial.Take(context.ClassType)?.EndAsync(cancellationToken) ?? Task.CompletedTask;
    }

    // TUnit's own skip: Skip.Test (upstream's isRuntimeSkip).
    internal override bool IsRuntimeSkip(Exception thrown) => thrown.GetType().Name == "SkipTestException";

    // A test its [Platforms] or [Targets] keep off this target is reported, and skips before its session starts.
    private async Task SkipOffTargetAsync(
        OffTargetException offTarget,
        TUnitContext context,
        CancellationToken cancellationToken
    )
    {
        var details = context.Metadata.TestDetails;
        var discovered = RunSelection
            .Discover([GetType()], GetType().Assembly, includeExplicit: true)
            .FirstOrDefault(test => test.Title == details.MethodName);
        if (discovered is not null)
        {
            await HostTestFilters
                .ReportOffTargetAsync(
                    Config,
                    discovered,
                    offTarget,
                    DeclaredTarget,
                    ResultsDirectory,
                    cancellationToken
                )
                .ConfigureAwait(false);
            await TitleLeftOutAsync(details.MethodName, CacheTitle(context), cancellationToken).ConfigureAwait(false);
        }

        Skip.Test(offTarget.Skip.Reason);
    }

    private async Task SkipSetupFailedAsync(
        SetupFailedException failure,
        TUnitContext context,
        CancellationToken cancellationToken
    )
    {
        var details = context.Metadata.TestDetails;
        var discovered = RunSelection
            .Discover([GetType()], GetType().Assembly, includeExplicit: true)
            .FirstOrDefault(test => test.Title == details.MethodName);
        if (discovered is not null)
        {
            await HostTestFilters
                .ReportSetupFailedAsync(
                    Config,
                    discovered,
                    failure,
                    DeclaredTarget,
                    ResultsDirectory,
                    cancellationToken
                )
                .ConfigureAwait(false);
            await TitleLeftOutAsync(details.MethodName, CacheTitle(context), cancellationToken).ConfigureAwait(false);
        }

        Skip.Test(E2E.Units.SetupFailedSkip(failure.Session, failure.SetupTestId).Reason);
    }

    /// <summary>
    /// The base class hook runs after the derived ones, so a teardown has run. It collects the soft failures and a handler failure
    /// the teardown left, and hands the session to <see cref="OnTestEnd"/>: TUnit sets the test result, which holds a failure of a
    /// derived <c>[After(Test)]</c> hook, only after every hook has run.
    /// </summary>
    [After(HookType.Test)]
    public async Task FinishE2ESessionAsync(TUnitContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var session = TakeSession();
        if (session is null)
        {
            return;
        }

        // From here the session is released by OnTestEnd, whatever this hook does.
        var pending = _pending = new Pending(session, cancellationToken)
        {
            Group = IsSerial ? Serial.GroupOf(GetType(), () => 0) : null,
            Title = CacheTitle(context),
            Method = context.Metadata.TestDetails.MethodName,
            TestMethod = TestMethodOf(context.Metadata.TestDetails),
        };
        pending.Outcome = LooksBeforeTeardownExecutor.OutcomeOf(context);
        pending.Soft = pending.Outcome?.Soft ?? session.CloseSoftFailures();

        // A handler that failed during the teardown, with no step after it, fails the attempt before the verdict.
        try
        {
            await session.SettleAttemptAsync(cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Reported below, after the session is released.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            pending.Late = ex;
        }

        if (pending.Soft is not null)
        {
            throw pending.Soft;
        }

        if (pending.Late is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(pending.Late);
        }
    }

    /// <summary>
    /// Runs after every hook, when the test result holds what a derived <c>[After(Test)]</c> hook threw: the verdict is the test body's, the soft
    /// failures', or the result's own, and then the session is completed and disposed.
    /// </summary>
    public int Order => int.MinValue;

    /// <inheritdoc cref="Order"/>
    public EventReceiverStage Stage => EventReceiverStage.Late;

    /// <summary>.NET-only: starts the likeliest tests first, in the priority of the relevance band that <see cref="E2ERunFixture"/> gave them (see <c>RunSelection.RankRegistered</c>).</summary>
    ValueTask ITestRegisteredEventReceiver.OnTestRegistered(TestRegisteredContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        RunSelection.RankRegistered(context.TestContext);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc cref="Order"/>
    public async ValueTask OnTestEnd(TUnitContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var completed = await FinishPendingAsync(context.Execution.Result, context).ConfigureAwait(false);
        // An uncaught app error (or a setup session that could not be saved) the test passed with fails it here, where TUnit's result is set.
        if (
            completed is TestException { Code: "APP_ERROR" } appError
            && context.Execution.Result?.State is null or TestState.Passed
        )
        {
            context.Execution.OverrideResult(TestState.Failed, $"{appError.Code}: {appError.Message}");
        }
        else if (
            completed is not null and not SkipException
            && context.Execution.Result?.State is null or TestState.Passed
        )
        {
            context.Execution.OverrideResult(
                TestState.Failed,
                completed is E2EException error ? $"{error.Code}: {error.Message}" : completed.Message
            );
        }
    }

    private async Task<Exception?> FinishPendingAsync(TestResult? result, TUnitContext context)
    {
        var pending = Interlocked.Exchange(ref _pending, null);
        if (pending is null)
        {
            return null;
        }

        if (pending.Group is { } group)
        {
            // A member of a serial group settles its own attempt and leaves the session open for the next member; the first failure of the group
            // is the verdict, and the class hook ends the group.
            var memberError = ErrorForCache(pending.Outcome, pending.Soft, result, pending.Session.RuntimeSkip)
                ?? pending.Late;
            if (memberError is null)
            {
                if (
                    await AppErrorsAfterTeardownAsync(pending.Session, pending.TestMethod).ConfigureAwait(false) is
                    { } appErrors
                )
                {
                    pending.Session.FailurePhase = pending.Session.AppErrorAtBody ? "body" : "afterEach";
                    memberError = appErrors;
                }
            }

            CompletedWith = memberError;
            pending.Session.FinishSerialMember(
                pending.Title,
                pending.Method,
                CompletedWith,
                false,
                TestSourceOf(pending.TestMethod),
                pending.CancellationToken
            );
            lock (group.Gate)
            {
                group.Session ??= pending.Session;
                if (CompletedWith is not null and not SkipException)
                {
                    group.Failure ??= CompletedWith;
                }
            }

            return CompletedWith;
        }

        try
        {
            var finalError = ErrorForCache(pending.Outcome, pending.Soft, result, pending.Session.RuntimeSkip)
                ?? pending.Late;
            if (finalError is null)
            {
                if (
                    await AppErrorsAfterTeardownAsync(pending.Session, pending.TestMethod).ConfigureAwait(false) is
                    { } appErrors
                )
                {
                    pending.Session.FailurePhase = pending.Session.AppErrorAtBody ? "body" : "afterEach";
                    finalError = appErrors;
                }
            }

            // A setup test that passed every check, its app errors included, saves its sessions; a contract it broke fails it.
            if (finalError is null && pending.Outcome is { Failure: null, Skipped: null } && pending.Soft is null)
            {
                try
                {
                    await pending.Session.FinishSetupAsync(true, pending.CancellationToken).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Reported below, after the session is released.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    finalError = ex;
                }
            }

            CompletedWith = finalError;
            pending.Session.Complete(CompletedWith, pending.CancellationToken);
            return CompletedWith;
        }
        finally
        {
            await pending.Session.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Snapshots what the app threw while the test body ran, before a derived <c>[After(Test)]</c> hook moves it: the evidence of the failure is
    /// captured now, and the failure stays pending until the teardown is over (upstream's body check before <c>enter('afterEach')</c>).
    /// </summary>
    internal async Task NoteAppErrorsAfterBodyAsync(MethodBase? method)
    {
        try
        {
            await AppErrorsAfterBodyAsync(method).ConfigureAwait(false);
        }
        catch (OperationCanceledException cancelled)
        {
            // Capturing the screen is a courtesy; the final check still reports the app error.
            System.Diagnostics.Debug.WriteLine(cancelled.Message);
        }
    }

    private Pending? _pending;

    /// <summary>.NET-only, for the tests of this adapter: the error the session was completed with (the cache's verdict), or null for a pass.</summary>
    internal Exception? CompletedWith { get; private set; }

    private sealed class Pending(E2ESession session, CancellationToken cancellationToken)
    {
        public E2ESession Session { get; } = session;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public TestException? Soft { get; set; }

        public TestOutcome? Outcome { get; set; }

        public Exception? Late { get; set; }

        public SerialGroupState? Group { get; init; }

        public string Title { get; init; } = "";

        public string? Method { get; init; }

        public MethodBase? TestMethod { get; init; }
    }

    // TUnit hands out its own method metadata, so the reflection method is found by name and parameter types.
    internal static MethodBase? TestMethodOf(TestDetails details)
    {
        var types = details.MethodMetadata.Parameters.Select(parameter => parameter.Type).ToArray();
        for (var type = details.ClassType; type is not null; type = type.BaseType)
        {
            var found = type.GetMethods(
                    System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.Static
                        | System.Reflection.BindingFlags.DeclaredOnly
                )
                .FirstOrDefault(method =>
                    string.Equals(method.Name, details.MethodName, StringComparison.Ordinal)
                    && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(types)
                );
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    internal Task SettleLateAsync(CancellationToken cancellationToken) => SettleAttemptAsync(cancellationToken);

    internal Task CaptureEvidenceOf(Exception failure) => CaptureFailureEvidenceAsync(failure);

    internal static Exception? ErrorForCache(
        TestOutcome? outcome,
        TestException? soft,
        TestResult? result,
        E2E.Internal.RuntimeSkip? hookSkip = null
    )
    {
        // No outcome means the body never ran (a derived before-test hook threw): TUnit fails the test, so the cache must not see a pass.
        if (outcome is null)
        {
            // A derived before-test hook that marked the test fixme skipped it: the session knows the reason.
            if (soft is null && hookSkip is not null && result is { State: TestState.Skipped })
            {
                return new SkipException(hookSkip.Reason);
            }

            return soft ?? new TestException("TEST_FAILED", "The test body did not run.");
        }

        var failure = outcome.Failure;
        if (failure is null)
        {
            // A soft failure outranks a skip: the test fails when the hook throws, so the cache sees a failure.
            if (soft is not null)
            {
                return soft;
            }

            // The body passed or skipped, and TUnit's result is the body's with the hooks' failures added: a derived [After(Test)] hook that threw fails it.
            if (result is { State: TestState.Failed or TestState.Timeout })
            {
                return ResultFailure(result);
            }

            return result is { State: TestState.Cancelled }
                    ? result.Exception as OperationCanceledException ?? new OperationCanceledException()
                : outcome.Skipped is { } reason ? new SkipException(reason)
                : null;
        }

        return failure is OperationCanceledException
            ? failure
            : failure as TestException
                ?? new TestException(
                    "TEST_FAILED",
                    string.IsNullOrWhiteSpace(failure.Message) ? "The test failed." : failure.Message
                );
    }

    private static Exception ResultFailure(TestResult result) =>
        result.Exception as TestException
        ?? new TestException(
            "TEST_FAILED",
            string.IsNullOrWhiteSpace(result.Exception?.Message)
                ? "A hook of the test failed."
                : result.Exception.Message
        );
}
