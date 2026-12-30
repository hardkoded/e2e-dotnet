// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using E2E.Internal;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace E2E.NUnit;

/// <summary>
/// Base class for an NUnit test that drives the app. Setup starts one engine
/// session. Teardown commits the replay cache from the NUnit result: a pass
/// or a skip records verified acts, a failure evicts the unverified ones it
/// recorded or replayed, and a cancelled test leaves the cache alone. The first
/// attempt can replay. <c>[Retry]</c> attempts call the model and still record. Each
/// <c>[Repeat]</c> iteration is a first attempt. A check in a derived [TearDown]
/// after a failure verifies nothing.
/// Each <c>Expect.Soft</c> failure is recorded on the NUnit result, as inside
/// <c>Assert.EnterMultipleScope</c>, so the test fails when its body ends and
/// lists every soft failure. A soft failure outranks a skip: <c>Assert.Ignore</c> or
/// <c>Assert.Inconclusive</c> after one fails the test, and the skip reason stays in the message. <c>Assert.Pass</c> after one fails the test too.
/// The report and <c>e2e mcp</c> read a test that only soft failures failed as one <c>ASSERTION_FAILED</c>; after a body error, they are listed beside it.
/// Settings come from <see cref="E2EFixture"/>.
/// </summary>
[LooksBeforeTeardown]
[SessionTeardown]
public abstract partial class E2ETest : E2EFixture
{
    /// <summary>
    /// The test's title: its cache identity, and the <c>Test:</c> line every prompt's context opens with. The default is the NUnit
    /// full name, so each test keeps its own replay.
    /// </summary>
    protected virtual string CacheTitle(global::NUnit.Framework.TestContext.TestAdapter test)
    {
        ArgumentNullException.ThrowIfNull(test);
        return string.IsNullOrWhiteSpace(test.FullName) ? test.Name : test.FullName;
    }

    /// <summary>Records an <c>Expect.Soft</c> failure on the running NUnit test. The test body runs on and fails when it ends.</summary>
    protected virtual void RecordSoftFailure(TestException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        TestExecutionContext.CurrentContext.CurrentResult.RecordAssertion(
            AssertionStatus.Failed,
            failure.Message,
            failure.StackTrace
        );
    }

    /// <summary>
    /// Marks the running test expected to fail when <paramref name="condition"/> holds (upstream's <c>test.fail(condition, reason)</c>).
    /// It does not throw: the body runs on, and the verdict follows <c>settleExpectedFailure</c>. A blank <paramref name="reason"/> becomes
    /// <c>expected to fail</c>. A mark from a teardown, a setup test, or a serial group member is a test error, <c>INVALID_ARGUMENT</c>.
    /// </summary>
    public void Fail(bool condition = true, string? reason = null) =>
        ExpectedFailureMarks.MarkRunningTestExpectedToFail(CurrentSession, condition, reason, IsSerial, _bodyDone);

    /// <summary>
    /// Skips the running test as fixme when <paramref name="condition"/> holds (upstream's <c>test.fixme(condition, reason)</c>). The skip reports
    /// the cause <c>fixme</c> and the reason <c>fixme</c>, or <c>fixme: &lt;reason&gt;</c> for a reason that is not blank. Like <c>Assert.Ignore</c>
    /// it ends the test method at once. A call from a setup test is a test error, <c>INVALID_ARGUMENT</c>; a call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>.
    /// </summary>
    public void Fixme(bool condition = true, string? reason = null)
    {
        if (E2E.Internal.Skip.FixmeRunningTest(CurrentSession, condition, reason) is { } skip)
        {
            Assert.Ignore(skip.Reason);
        }
    }

    /// <summary>
    /// Changes the running test's timeout from its body or a <c>[SetUp]</c>, counted from the start of the attempt like the configured
    /// <c>timeout</c>, which it replaces for this attempt (upstream's <c>test.setTimeout(timeout)</c>). A timeout shorter than the time already
    /// spent times the test out at once. A timeout that is not a positive whole number of milliseconds, or above 2147483647, a call from a teardown (after the test method returned), and one
    /// from code the test left running after it ended are test errors, <c>INVALID_ARGUMENT</c>. A call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>.
    /// </summary>
    public void SetTimeout(TimeSpan timeout)
    {
        var attempt = Attempts.CurrentAttempt();
        if (attempt is null && E2E.Internal.TestTimeout.CurrentSuiteHook() is null && !E2E.PollScopes.LeftRunning())
        {
            throw new InvalidOperationException(
                "SetTimeout(timeout) must be called inside a test body or a [SetUp]; to set a test's timeout ahead of time, set the timeout in the configuration"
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

    /// <summary>Set once the test method returned: what runs after it (a derived [TearDown]) comes after the verdict is reached.</summary>
    internal void BodyDone() => _bodyDone = true;

    /// <summary>
    /// The failure the settle at the body's end set as the result: NUnit keeps only its message there, so it is kept here for the report to read its code.
    /// </summary>
    internal void KeepLate(Exception late) => _late = late as TestException;

    private TestException? _late;

    private bool _bodyDone;

    // The running test's Expect.Soft failures, beside the NUnit assertion results RecordSoftFailure makes of them: NUnit keeps only their text.
    private readonly System.Collections.Concurrent.ConcurrentQueue<TestException> _softFailures = new();

    // Set by the method's wrapper: whether the body failed for more than its soft failures. NUnit's recorded exception does not say, as a
    // derived [TearDown] that threw after the body replaces it.
    private bool _bodyThrew;

    internal void KeepBodyThrown(Exception thrown)
    {
        _bodyThrew =
            thrown
                is not ResultStateException
                {
                    ResultState.Status: not global::NUnit.Framework.Interfaces.TestStatus.Failed
                }
            && !IsRuntimeSkip(thrown);
    }

    // An assertion the body recorded that no soft matcher made, such as an Assert.That it caught: NUnit fails the test for it too.
    internal void NoteBodyAssertions(TestResult result) =>
        _bodyThrew |=
            result.AssertionResults.Count(assertion => assertion.Status == AssertionStatus.Failed)
            > _softFailures.Count;

    // The body, or a [SetUp] before it, failed with an error of its own, which stays primary over the soft failures.
    private bool FailedOnItsOwn(global::NUnit.Framework.TestContext.ResultAdapter result) =>
        _bodyThrew || result.Outcome.Site == global::NUnit.Framework.Interfaces.FailureSite.SetUp;

    private void KeepSoftFailure(TestException failure)
    {
        _softFailures.Enqueue(failure);
        RecordSoftFailure(failure);
    }

    /// <summary>
    /// The one <c>ASSERTION_FAILED</c> of the running test's soft failures (upstream's <c>soft.close(redact)</c>), or null when it kept none.
    /// </summary>
    internal TestException? SoftFailureOf(E2ESession session)
    {
        var soft = new SoftFailures { Redact = session.Screen.SoftFailures.Redact };
        foreach (var failure in _softFailures)
        {
            soft.Keep(failure);
        }

        return soft.Close();
    }

    // A body that failed on its own keeps its error, and the soft failures land beside it (upstream's secondaryErrors).
    private void NoteSoftBesideBodyError(E2ESession session)
    {
        if (
            FailedOnItsOwn(global::NUnit.Framework.TestContext.CurrentContext.Result)
            && SoftFailureOf(session) is { } soft
        )
        {
            session.RecordSecondaryError(soft);
        }
    }

    // Not async: StartSessionAsync reserves the slot a host the test body launches finds its attempt through, in the flow of its caller. An
    // async [SetUp] would keep the slot to itself, and NUnit runs the body in the flow of the method it calls, not in the one an async method ends in.
    [SetUp]
    public Task StartE2ESessionAsync()
    {
        _bodyDone = false;
        _late = null;
        _softFailures.Clear();
        _bodyThrew = false;
        var current = global::NUnit.Framework.TestContext.CurrentContext;
        var method = TestExecutionContext.CurrentContext.CurrentTest.Method?.MethodInfo;
        if (RunSelection.ReasonFor(GetType(), current.Test.MethodName, () => DeclaredTarget.Name) is { } leftOut)
        {
            return SkipLeftOutAsync(leftOut);
        }

        if (SetupDependencies.HasRun(GetType(), current.Test.MethodName))
        {
            Assert.Ignore("the setup test already ran for a test that restores its session");
        }

        RejectParallelChildren(current.Test.MethodName);
        if (IsSerial)
        {
            // Upstream refuses a skip inside a serial group at collection (COLLECTION_ERROR); an unfiltered run does not collect, so it is refused here, ahead of the session handover.
            if (
                TestExecutionContext.CurrentContext.CurrentTest.Method?.MethodInfo.IsDefined(
                    typeof(FixmeAttribute),
                    true
                ) == true
            )
            {
                throw new TestException(
                    "COLLECTION_ERROR",
                    "[Fixme] cannot be used inside a serial group, which skips as one unit; set skip on the serial describe instead"
                );
            }

            RejectInstancePerTest();
            if (
                TestExecutionContext.CurrentContext.CurrentTest.Method is { } member
                && RunSelection.FailErrorOf(GetType(), member.MethodInfo) is { } failError
            )
            {
                // Upstream refuses fail on, inside, or around a serial group at collection (COLLECTION_ERROR); an unfiltered run does not collect, so it is refused here.
                throw new TestException("COLLECTION_ERROR", failError);
            }

            if (_serialFailure is not null)
            {
                Assert.Ignore("a previous test of the serial group failed");
            }

            if (HasSession)
            {
                HandOverAttempt();
                // A member that sets [Platforms] or [Targets] is refused, though it starts no session of its own.
                _ = TargetOptionsOf(method);
                CurrentSession?.StartSerialMember(
                    CacheTitle(current.Test),
                    current.Test.MethodName,
                    FailsOnAppError(method),
                    FailOnAppErrorOption(method) == true
                );
                try
                {
                    RequireAppErrorsForMember(method, CacheTitle(current.Test));
                }
                catch (ConfigurationException refused)
                {
                    RecordSetupFailure(refused);
                    throw;
                }

                return Task.CompletedTask;
            }
        }

        if (method?.GetCustomAttribute<FixmeAttribute>(true) is { } fixme)
        {
            return SkipFixmeWithoutSessionAsync(method, fixme);
        }

        var (attempt, repeat) = ProgressOf(current);
        var started = StartSessionAsync(
            CacheTitle(current.Test),
            attempt,
            KeepSoftFailure,
            HasFailed,
            current.CancellationToken,
            method,
            repeat
        );
        return SkipWhenSetupFailedAsync(started, method, current.CancellationToken);
    }

    // A test the filters left out: its row in the report takes this instance's title, and it skips before its session starts.
    private async Task SkipLeftOutAsync(string reason)
    {
        await TitleRunningLeftOutAsync(global::NUnit.Framework.TestContext.CurrentContext.CancellationToken)
            .ConfigureAwait(false);
        Assert.Ignore(reason);
    }

    private Task TitleRunningLeftOutAsync(CancellationToken cancellationToken)
    {
        var test = global::NUnit.Framework.TestContext.CurrentContext.Test;
        return test.MethodName is { } method
            ? TitleLeftOutAsync(method, CacheTitle(test), cancellationToken)
            : Task.CompletedTask;
    }

    // The setup test that saves the session this test restores failed: the test is reported skipped, as upstream's scheduler does.
    private async Task SkipWhenSetupFailedAsync(Task started, MethodInfo? method, CancellationToken cancellationToken)
    {
        try
        {
            await started.ConfigureAwait(false);
            await RequireAppErrorsForSessionAsync().ConfigureAwait(false);
        }
        catch (OffTargetException offTarget) when (method is not null)
        {
            await SkipOffTargetAsync(method, offTarget, cancellationToken).ConfigureAwait(false);
        }
        catch (SetupFailedException failure)
        {
            var discovered = method is null
                ? null
                : RunSelection
                    .Discover([GetType()], GetType().Assembly, includeExplicit: true)
                    .FirstOrDefault(test => test.Title == method.Name);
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
                await TitleRunningLeftOutAsync(cancellationToken).ConfigureAwait(false);
            }

            Assert.Ignore(E2E.Units.SetupFailedSkip(failure.Session, failure.SetupTestId).Reason);
        }
        catch (ConfigurationException refused)
        {
            // A refusal once the handle opened (failOnAppError on an engine that reports no errors): the MCP runner rethrows it as the open's error.
            RecordSetupFailure(refused);
            throw;
        }
    }

    /// <summary>The NUnit test property that keeps a configuration refusal from set-up for <c>e2e mcp</c>'s <c>open_session {test}</c>.</summary>
    internal const string SetupFailureProperty = "E2E.SetupFailure";

    private static void RecordSetupFailure(ConfigurationException refused) =>
        TestExecutionContext.CurrentContext.CurrentTest.Properties.Set(SetupFailureProperty, refused);

    // A test its [Platforms] or [Targets] keep off this target is reported, and skips before its session starts.
    private async Task SkipOffTargetAsync(
        MethodInfo method,
        OffTargetException offTarget,
        CancellationToken cancellationToken
    )
    {
        var discovered = RunSelection
            .Discover([GetType()], GetType().Assembly, includeExplicit: true)
            .FirstOrDefault(test => test.Title == method.Name);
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
            await TitleRunningLeftOutAsync(cancellationToken).ConfigureAwait(false);
        }

        Assert.Ignore(offTarget.Skip.Reason);
    }

    // A test registered with [Fixme] that the run fixture did not collect (an [Explicit] fixture runs alone) is reported here, and skips before its session starts.
    private async Task SkipFixmeWithoutSessionAsync(MethodInfo method, FixmeAttribute fixme)
    {
        var token = global::NUnit.Framework.TestContext.CurrentContext.CancellationToken;
        // Upstream's standing: platforms and targets are judged before a skip.
        if (OffTargetWithoutSession(method) is { } offTarget)
        {
            await SkipOffTargetAsync(method, offTarget, token).ConfigureAwait(false);
        }

        var discovered = RunSelection
            .Discover([GetType()], GetType().Assembly, includeExplicit: true)
            .FirstOrDefault(test => test.Fixme && test.Title == method.Name);
        if (discovered is not null)
        {
            await HostTestFilters
                .ReportFixmeAsync(Config, discovered, DeclaredTarget, ResultsDirectory, token)
                .ConfigureAwait(false);
            await TitleRunningLeftOutAsync(token).ConfigureAwait(false);
        }

        Assert.Ignore(E2E.Internal.Skip.FixmeReason(fixme.Reason));
    }

    [TearDown]
    public async Task FinishE2ESessionAsync()
    {
        if (IsSerial)
        {
            await FinishSerialMemberAsync().ConfigureAwait(false);
            return;
        }

        var session = TakeSession();
        if (session is null)
        {
            return;
        }

        var deferredState = SessionTeardown.Current;
        if (deferredState is not null)
        {
            // The fixture that started the session is this one, whatever instance the command wrapper saw.
            deferredState.Fixture = this;
        }

        var skipped = FailSkippedAfterSoftFailure();
        FailPassedAfterSoftFailure();
        var current = global::NUnit.Framework.TestContext.CurrentContext;
        KeepSkipBesideFailure(session);
        NoteSoftBesideBodyError(session);

        // A derived [TearDown] that threw ran before this one: NUnit keeps its failure in the result, which the report tells as an afterEach secondary error.
        if (HookFailureOf(current.Result) is { } hookFailure)
        {
            session.RecordHookFailure(hookFailure);
        }

        // A handler that failed during the teardown, with no step after it, fails the attempt before the verdict.
        Exception? late = null;
        try
        {
            await session.SettleAttemptAsync(current.CancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException cancelled)
        {
            // The run was cancelled: the test's own result stands.
            System.Diagnostics.Debug.WriteLine(cancelled.Message);
        }
#pragma warning disable CA1031 // Reported below, after the session is released.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            late = ex;
        }

        // Upstream's enter('afterEach'): the rest of the teardown runs under a budget of its own, so a body its timeout
        // cut short can still drive the session.
        session.EnterTeardownBudget(current.CancellationToken);

        // A test marked as expected to fail (the NUnit property E2E.Fail) has its verdict settled with the attempt.
        if (
            !skipped
            && NUnitSessionTestRunner.ExpectedFailureOf(TestExecutionContext.CurrentContext.CurrentTest) is { } mark
        )
        {
            session.ExpectedFailure = mark;
        }

        // A host that asked for this test (e2e mcp's open_session {test}) keeps the session open: it completes and disposes it at close.
        // A fixture that built an engine handle hands that over in place of an engine, as it ran the test on it.
        // An app error the test passed with is found once the teardown is over, a derived [TearDown] included (upstream's final check);
        // while a host keeps the session open, only a body app error fails the opening now and the teardown's runs at close.
        if ((ErrorForCache(current.Result, _late, session) ?? late) is null)
        {
            if (deferredState is null)
            {
                if (await AppErrorsAfterTeardownAsync(session, CurrentMethod).ConfigureAwait(false) is { } appErrors)
                {
                    session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                    late ??= appErrors;
                }
            }
            else if (FailsOnAppError(CurrentMethod) && session.UncaughtAppErrorFailure() is { } appErrors)
            {
                session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                late ??= appErrors;
            }
        }

        // A setup test that passed every check, its app errors included, saves its sessions; a contract it broke fails it, and its result stands.
        if (
            current.Result.Outcome.Status == global::NUnit.Framework.Interfaces.TestStatus.Passed
            && (ErrorForCache(current.Result, _late, session) ?? late) is null
        )
        {
            try
            {
                await session.FinishSetupAsync(true, current.CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The run was cancelled: the test's own result stands, so what the setup left is kept as it is.
                late ??= null;
            }
#pragma warning disable CA1031 // Reported below, after the session is released.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                late ??= ex;
            }
        }

        DeferredTeardown? deferred = null;
        if (deferredState is not null)
        {
            var method = CurrentMethod;
            var bodyPassed = (ErrorForCache(current.Result, _late, session) ?? late) is null;
            deferred = new DeferredTeardown(() => RunDeferredTeardownAsync(session, method, deferredState, bodyPassed));
        }

        if (
            (EngineInUse is not null || EngineHandleInUse is not null || EngineDefinitionInUse is not null)
            && SessionHandover.TryOffer(
                current.Test.FullName,
                session,
                EngineInUse,
                EngineHandleInUse,
                session.VerdictOf(ErrorForCache(current.Result, _late, session) ?? late, current.CancellationToken),
                session.FailurePhase switch
                {
                    "afterEach" => RunPhase.AfterEach,
                    "beforeEach" => RunPhase.BeforeEach,
                    "beforeAll" => RunPhase.BeforeAll,
                    _ => RunPhase.Body,
                },
                EngineDefinitionInUse,
                deferred
            )
        )
        {
            return;
        }

        if (deferred is not null)
        {
            IReadOnlyList<Exception> failures;
            try
            {
                failures = await deferred.RunAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The teardown's own failure is the test's failure, as NUnit would have recorded it.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                failures = [ex];
            }

            if (late is null && failures.Count > 0)
            {
                late = failures[0] is TeardownFailure { InnerException: { } cause } ? cause : failures[0];
                session.FailurePhase = "afterEach";
            }
        }

        try
        {
            session.Complete(ErrorForCache(current.Result, _late, session) ?? late, current.CancellationToken);
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        if (session.SettledMark is { } settled)
        {
            // A product failure the mark covers passes; a pass fails with UNEXPECTED_PASS (upstream's settleExpectedFailure).
            if (settled.Error is not null)
            {
                TestExecutionContext.CurrentContext.CurrentResult.SetResult(ResultState.Success);
                late = null;
            }
            else if (session.SettledError is TestException { Code: "UNEXPECTED_PASS" } unexpected)
            {
                ExceptionDispatchInfo.Throw(unexpected);
            }
        }

        // A test that failed already keeps its first failure as the verdict.
        if (late is not null && current.Result.Outcome.Status != global::NUnit.Framework.Interfaces.TestStatus.Failed)
        {
            ExceptionDispatchInfo.Throw(late);
        }
    }

    /// <summary>
    /// Ends the serial group: completes the session the members shared with the first failure of the group, if any, and disposes it.
    /// </summary>
    [OneTimeTearDown]
    public async Task FinishE2ESerialGroupAsync()
    {
        var session = TakeSession();
        if (session is null)
        {
            return;
        }

        try
        {
            session.Complete(_serialFailure, global::NUnit.Framework.TestContext.CurrentContext.CancellationToken);
        }
        finally
        {
            _serialFailure = null;
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    internal Task CaptureEvidenceOf(Exception failure) => CaptureFailureEvidenceAsync(failure);

    internal Task SettleLate() => SettleAttemptAsync();

    /// <summary>The method of the NUnit test running now, for its <c>failOnAppError</c> option and refusal.</summary>
    internal MethodInfo? CurrentMethod =>
        TestExecutionContext.CurrentContext.CurrentTest.Method?.MethodInfo
        ?? ByName(TestExecutionContext.CurrentContext.CurrentTest.MethodName);

    private MethodInfo? ByName(string? name) =>
        name is null
            ? null
            : GetType()
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .FirstOrDefault(method => string.Equals(method.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// Snapshots what the app threw while the test body ran, before a derived <c>[TearDown]</c> navigates away: the evidence of the failure is
    /// captured now, and the failure stays pending until the teardown is over (upstream's body check before <c>enter('afterEach')</c>).
    /// </summary>
    internal void NoteAppErrorsAfterBody()
    {
        try
        {
            AppErrorsAfterBodyAsync(CurrentMethod).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException cancelled)
        {
            // The evidence is a courtesy; the final check still reports the app error.
            System.Diagnostics.Debug.WriteLine(cancelled.Message);
        }
    }

    private Exception? _serialFailure;

    internal override E2E.Internal.SourceLocation? TestSourceOf(System.Reflection.MethodBase? testMethod) =>
        testMethod is System.Reflection.MethodInfo method ? E2E.Internal.Source.OfMethod(method) : null;

    internal override IReadOnlyList<Type> CloseGenericSetup(Type definition) => RunSelection.CloseGeneric(definition);

    internal override string? SetupClassTitle(Type fixture) =>
        (fixture.IsGenericType ? RunSelection.FixtureNameOf(fixture) : null) ?? fixture.FullName;

    internal override bool IsSerialLayer(Type layer) => layer.IsDefined(typeof(SerialAttribute), true);

    internal override bool InSerialGroup => IsSerial;

    private bool IsSerial => GetType().IsDefined(typeof(SerialAttribute), true);

    // A member of a serial group settles its own attempt and leaves the session open for the next member; the first failure of the group is the verdict.
    private async Task FinishSerialMemberAsync()
    {
        if (!HasSession)
        {
            return;
        }

        FailSkippedAfterSoftFailure();
        FailPassedAfterSoftFailure();
        var current = global::NUnit.Framework.TestContext.CurrentContext;
        if (CurrentSession is { } session)
        {
            KeepSkipBesideFailure(session);
            NoteSoftBesideBodyError(session);
        }

        Exception? late = null;
        try
        {
            await SettleAttemptAsync(current.CancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The run was cancelled: the test's own result stands.
        }
#pragma warning disable CA1031 // Reported below, after the member is recorded.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            late = ex;
        }

        // A member that failed or errored ends the group: the later members skip, and the session commits as failed. A skip does not.
        var memberError = ErrorForCache(current.Result, _late, CurrentSession) ?? late;

        // An app error the member passed with is found once its teardown is over (upstream's final check per serial member).
        if (memberError is null && CurrentSession is { } serialSession)
        {
            if (await AppErrorsAfterTeardownAsync(serialSession, CurrentMethod).ConfigureAwait(false) is { } appErrors)
            {
                serialSession.FailurePhase = serialSession.AppErrorAtBody ? "body" : "afterEach";
                memberError = appErrors;
                late ??= appErrors;
            }
        }

        // The member's own record in the group's attempt: its steps, app log, error, and skip. A member skipped for a failed predecessor never ran.
        CurrentSession?.FinishSerialMember(
            CacheTitle(current.Test),
            current.Test.MethodName,
            memberError,
            _serialFailure is not null && memberError is SkipException,
            TestSourceOf(CurrentMethod),
            current.CancellationToken
        );
        if (memberError is not null and not SkipException)
        {
            _serialFailure ??= memberError;
        }

        if (late is not null && current.Result.Outcome.Status != global::NUnit.Framework.Interfaces.TestStatus.Failed)
        {
            ExceptionDispatchInfo.Throw(late);
        }
    }

    private void RejectInstancePerTest()
    {
        if (
            GetType()
                .GetCustomAttributes(typeof(FixtureLifeCycleAttribute), true)
                .Cast<FixtureLifeCycleAttribute>()
                .Any(attribute => attribute.LifeCycle == LifeCycle.InstancePerTestCase)
        )
        {
            throw new InvalidOperationException(
                $"{GetType().Name} is [Serial], so its tests share one fixture instance and one session: remove [FixtureLifeCycle(LifeCycle.InstancePerTestCase)]."
            );
        }
    }

    // NUnit shares one fixture instance among its tests, and the session lives on that instance.
    // Tests that run in parallel on one instance would overwrite each other's session.
    private void RejectParallelChildren(string? methodName)
    {
        var type = GetType();
        var methods = methodName is null
            ? []
            : type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
                )
                .Where(method => string.Equals(method.Name, methodName, StringComparison.Ordinal))
                .ToArray();
        var sources = new List<ICustomAttributeProvider> { type, type.Assembly };
        sources.AddRange(methods);

        // A fixture or an assembly that lets children run in parallel, or a test method that opts in itself,
        // unless the fixture or the method opts out.
        var parallel =
            sources.Any(source =>
                source
                    .GetCustomAttributes(typeof(ParallelizableAttribute), true)
                    .Cast<ParallelizableAttribute>()
                    .Any(attribute => (attribute.Scope & ParallelScope.Children) != 0)
            )
            || methods.Any(method =>
                method
                    .GetCustomAttributes(typeof(ParallelizableAttribute), true)
                    .Cast<ParallelizableAttribute>()
                    .Any(attribute => (attribute.Scope & ParallelScope.Self) != 0)
            );
        var fixtureOptedOut =
            type.IsDefined(typeof(NonParallelizableAttribute), true)
            && !type.GetCustomAttributes(typeof(ParallelizableAttribute), true)
                .Cast<ParallelizableAttribute>()
                .Any(attribute => (attribute.Scope & ParallelScope.Children) != 0);
        var optedOut =
            fixtureOptedOut
            || (
                methods.Length > 0 && methods.All(method => method.IsDefined(typeof(NonParallelizableAttribute), true))
            );
        var perTest = sources.Any(source =>
            source
                .GetCustomAttributes(typeof(FixtureLifeCycleAttribute), true)
                .Cast<FixtureLifeCycleAttribute>()
                .Any(attribute => attribute.LifeCycle == LifeCycle.InstancePerTestCase)
        );
        if (parallel && !perTest && !optedOut)
        {
            throw new InvalidOperationException(
                $"{type.Name} runs its tests in parallel on one fixture instance, so they would share one E2E session. "
                    + "Use [Parallelizable(ParallelScope.Fixtures)] to run fixtures in parallel, or add [FixtureLifeCycle(LifeCycle.InstancePerTestCase)]."
            );
        }
    }

    // NUnit reports a test that skipped itself as skipped, whatever it recorded before.
    // A failed Expect.Soft before the skip fails the test, as upstream does. Returns whether the test skipped itself: the mark drops with the skip,
    // also beside a failure (upstream's settleExpectedFailure returns early on a skip).
    private static bool FailSkippedAfterSoftFailure()
    {
        var result = TestExecutionContext.CurrentContext.CurrentResult;
        if (result.ResultState.Status is not (TestStatus.Skipped or TestStatus.Inconclusive))
        {
            return false;
        }

        if (result.AssertionResults.Any(assertion => assertion.Status == AssertionStatus.Failed))
        {
            // NUnit's message already lists the soft failures and the skip reason.
            result.SetResult(ResultState.Failure, result.Message, result.StackTrace);
        }

        return true;
    }

    // NUnit's Assert.Pass passes the test whatever it recorded before (passed: it is being thrown, and NUnit has not set the result yet). A kept Expect.Soft failure fails it (upstream's soft.close), with the
    // result NUnit gives a body that returns after one. A RecordSoftFailure override that records no assertion keeps its own verdict.
    internal bool FailPassedAfterSoftFailure(bool passed = false)
    {
        var result = TestExecutionContext.CurrentContext.CurrentResult;
        if (
            !(passed || result.ResultState.Status is TestStatus.Passed or TestStatus.Warning)
            || _softFailures.IsEmpty
            || !result.AssertionResults.Any(assertion => assertion.Status == AssertionStatus.Failed)
        )
        {
            return false;
        }

        result.RecordTestCompletion();
        return true;
    }

    // A failure outranks a skip, and the report keeps the skip beside it, as for Fixme (upstream's execute.ts keeps the runtime skip on a failed attempt).
    // NUnit's host skip message is not carried to the session, but a result with several outcomes lists the skip as an inconclusive assertion result.
    private static void KeepSkipBesideFailure(E2ESession session)
    {
        var result = TestExecutionContext.CurrentContext.CurrentResult;

        // A skip that decides the test keeps the host's own message.
        if (session.RuntimeSkip is not null || result.ResultState.Status != TestStatus.Failed)
        {
            return;
        }

        var skip = result.AssertionResults.FirstOrDefault(assertion =>
            assertion.Status == AssertionStatus.Inconclusive
        );
        if (skip is not null)
        {
            session.RuntimeSkip = RuntimeSkip.Create(skip.Message, "explicit");
        }
    }

    // NUnit's own skips: Assert.Ignore and Assert.Inconclusive (upstream's isRuntimeSkip).
    internal override bool IsRuntimeSkip(Exception thrown) =>
        thrown is global::NUnit.Framework.IgnoreException or global::NUnit.Framework.InconclusiveException;

    // NUnit counts both [Retry] and [Repeat] in CurrentRepeatCount. A retry is a later attempt; a [Repeat] iteration is a later repeat of a first
    // attempt, and a test with both attributes keeps its retry numbering, as the ported cache rule says each [Repeat] iteration is a first attempt.
    private (int Attempt, int Repeat) ProgressOf(global::NUnit.Framework.TestContext current)
    {
        var name = current.Test.MethodName;
        var matching = name is null
            ? []
            : GetType()
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                .Where(method => string.Equals(method.Name, name, StringComparison.Ordinal))
                .ToList();
        var retried = matching.Any(method => method.IsDefined(typeof(RetryAttribute), true));
        var repeated = matching.Any(method => method.IsDefined(typeof(RepeatAttribute), true));
        return (retried ? current.CurrentRepeatCount + 1 : 1, repeated && !retried ? current.CurrentRepeatCount : 0);
    }

    // A derived [TearDown] runs before this fixture's teardown, after the result of the test body is known.
    private static bool HasFailed()
    {
        return global::NUnit.Framework.TestContext.CurrentContext.Result.Outcome.Status
            == global::NUnit.Framework.Interfaces.TestStatus.Failed;
    }

    // NUnit writes the failure of a [TearDown] into the result's message as "TearDown : <exception>", beside the body's own failure when there is
    // one ("Multiple failures", each numbered), and its stack trace follows a "--TearDown" line.
    private static Exception? HookFailureOf(global::NUnit.Framework.TestContext.ResultAdapter result)
    {
        if (result.Outcome.Site != global::NUnit.Framework.Interfaces.FailureSite.TearDown)
        {
            return null;
        }

        var found = HookFailure().Match(result.Message ?? "");
        return found.Success ? new TestException("TEST_FAILED", found.Groups["text"].Value.Trim()) : null;
    }

    [GeneratedRegex(
        @"^(?:\s*\d+\)\s*)?TearDown : (?<text>.*?)(?=\r?\n\s*--TearDown|\z)",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex HookFailure();

    private Exception? ErrorForCache(
        global::NUnit.Framework.TestContext.ResultAdapter result,
        TestException? late,
        E2ESession? session
    )
    {
        var recorded = result.RecordedException;
        return result.Outcome.Status switch
        {
            global::NUnit.Framework.Interfaces.TestStatus.Passed
            or global::NUnit.Framework.Interfaces.TestStatus.Warning => null,
            global::NUnit.Framework.Interfaces.TestStatus.Skipped
            or global::NUnit.Framework.Interfaces.TestStatus.Inconclusive => recorded as SkipException
                ?? new SkipException(string.IsNullOrWhiteSpace(result.Message) ? "skipped" : result.Message),
            // Soft failures failed the test (a skip or a teardown failure after them does not outrank them): they are the error.
            _ when session is not null && !FailedOnItsOwn(result) && SoftFailureOf(session) is { } soft => soft,
            _ => recorded
                // NUnit appends what a teardown threw to the message.
                ?? (
                    late is not null && result.Message?.StartsWith(late.Message, StringComparison.Ordinal) == true
                        ? late
                        : null
                )
                ?? (Exception)
                    new TestException(
                        "TEST_FAILED",
                        string.IsNullOrWhiteSpace(result.Message) ? "The test failed." : result.Message
                    ),
        };
    }
}
