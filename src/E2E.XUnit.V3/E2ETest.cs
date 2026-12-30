// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Reflection;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace E2E.XUnit.V3;

/// <summary>
/// Base class for an xUnit v3 test that drives the app. <see cref="InitializeAsync"/> starts one
/// engine session. <see cref="DisposeAsync"/> commits the replay cache from the xUnit result: a
/// pass or a skip records verified acts, a failure evicts the unverified ones it recorded or
/// replayed, and a cancelled test leaves the cache alone. xUnit has no retry, so every test is a
/// first attempt and can replay. A check in a derived <c>DisposeAsync</c> after a failure verifies nothing.
/// Each <c>Expect.Soft</c> failure is kept on the session. The test body runs on, and the test
/// fails when it is disposed, with every soft failure in one message.
/// Settings come from <see cref="E2EFixture"/>.
/// </summary>
[LooksBeforeTeardown]
[TestMethodOrderer(typeof(SetupTestMethodOrderer))]
public abstract class E2ETest : E2EFixture, IAsyncLifetime
{
    // The attribute that looks before the teardown gets the test, not the instance.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, E2ETest> Running = new(
        StringComparer.Ordinal
    );

    // A run that registers no E2ERunFixture ends here, so the sessions xUnit abandoned are still completed.
    static E2ETest() => AppDomain.CurrentDomain.ProcessExit += (_, _) => CompleteAbandonedAtExit();

    private static void CompleteAbandonedAtExit()
    {
        try
        {
            CompleteAbandonedAsync().Wait(TimeSpan.FromSeconds(30));
        }
#pragma warning disable CA1031 // The process is ending: a cleanup failure must not change the exit code.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Console.Error.WriteLine("E2E: completing abandoned sessions failed: " + ex.Message);
        }
    }

    /// <summary>
    /// The test's title: its cache identity, and the <c>Test:</c> line every prompt's context opens with.
    /// The default is the class and method name, with every theory
    /// argument in full, so each test and theory row keeps its own replay. The xUnit display name
    /// is not used, because xUnit shortens long arguments in it and a display setting can change it.
    /// </summary>
    protected virtual string CacheTitle(ITest test)
    {
        ArgumentNullException.ThrowIfNull(test);
        var name = test.TestCase.TestClassName + "." + test.TestCase.TestMethodName;
        return test is IXunitTest { TestMethodArguments.Length: > 0 } row
            ? name
                + "("
                + string.Join(
                    ", ",
                    row.TestMethodArguments.Select(argument =>
                        FormatArgument(argument, row.TestMethodArguments.Length > 1)
                    )
                )
                + ")"
            : name;
    }

    // A lazy or self-containing collection must not hang the title.
    private const int MaxTitleDepth = 4;
    private const int MaxTitleItems = 1000;

    // A simple argument keeps its plain text. A null, a collection, or a string that could pass for
    // another row's argument list is written so that no two rows share a title. A comma only matters
    // when the row has several arguments, where ("a, b") and ("a", "b") would read alike.
    private static string FormatArgument(object? argument, bool quoteComma, int depth = 0)
    {
        return argument switch
        {
            null => "null",
            string text => text.Contains('"', StringComparison.Ordinal)
            || text.Contains('\\', StringComparison.Ordinal)
            || text.StartsWith('[')
            || text == "null"
            || (quoteComma && text.Contains(',', StringComparison.Ordinal))
                ? "\""
                    + text.Replace("\\", "\\\\", StringComparison.Ordinal)
                        .Replace("\"", "\\\"", StringComparison.Ordinal)
                    + "\""
                : text,
            System.Collections.IEnumerable items when depth < MaxTitleDepth => "["
                + string.Join(
                    ", ",
                    items.Cast<object?>().Take(MaxTitleItems).Select(item => FormatArgument(item, true, depth + 1))
                )
                + "]",
            _ => Convert.ToString(argument, CultureInfo.InvariantCulture) ?? "null",
        };
    }

    /// <summary>
    /// Skips the running test as fixme when <paramref name="condition"/> holds (upstream's <c>test.fixme(condition, reason)</c>). The skip reports
    /// the cause <c>fixme</c> and the reason <c>fixme</c>, or <c>fixme: &lt;reason&gt;</c> for a reason that is not blank. Like <c>Assert.Skip</c>
    /// it ends the test method at once. A call from a setup test fails it with the message "Fixme() cannot skip a setup test" (the report code is <c>INVALID_ARGUMENT</c>); a call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>.
    /// </summary>
    public void Fixme(bool condition = true, string? reason = null)
    {
        try
        {
            if (E2E.Internal.Skip.FixmeRunningTest(CurrentSession, condition, reason) is { } skip)
            {
                throw new InvalidOperationException(RunSelection.DynamicSkipToken + skip.Reason);
            }
        }
        catch (TestException refused)
        {
            // xUnit keeps only a failure's type and message, so the refusal is kept here for the report to read its code.
            _refused = refused;
            throw;
        }
    }

    private TestException? _refused;

    /// <summary>Set once the test method returned: what runs after it (a derived <c>DisposeAsync</c>) comes after the verdict is reached.</summary>
    internal void BodyDone() => _bodyDone = true;

    private bool _bodyDone;

    /// <summary>
    /// Changes the running test's timeout from its body or a set-up, counted from the start of the attempt like the configured
    /// <c>timeout</c>, which it replaces for this attempt (upstream's <c>test.setTimeout(timeout)</c>). A timeout shorter than the time already
    /// spent times the test out at once. A timeout that is not a positive whole number of milliseconds, or above 2147483647, and a call from code
    /// the test left running after its attempt ended are test errors, <c>INVALID_ARGUMENT</c>. A call outside a test throws
    /// <see cref="InvalidOperationException"/> where upstream has <c>COLLECTION_ERROR</c>. A call from a teardown (a derived <c>DisposeAsync</c>, after the test method returned) is refused too.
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

    // A derived fixture that overrides this must not make the override async around the base call, or the slot is lost to the body.
    // Not async: StartSessionAsync reserves the slot a host the test body launches finds its attempt through, in the flow of its caller, and xUnit
    // runs the body in the flow it called this method from. An async method would keep the slot to itself.
    public virtual ValueTask InitializeAsync()
    {
        var current = Xunit.TestContext.Current;
        var test = current.Test
            ?? throw new InvalidOperationException("The E2E session starts inside a running xUnit test.");
        var method = (test.TestCase as IXunitTestCase)?.TestMethod?.Method;
        var serial = IsSerial ? Serial.GroupOf(GetType(), () => SerialMembersOf(GetType())) : null;
        if (serial is not null)
        {
            try
            {
                RejectSerialMember(method);
            }
            catch (TestException refused)
            {
                // A refused member is the group's failure: the later members skip.
                lock (serial.Gate)
                {
                    serial.Failure ??= refused;
                }

                EndSerialMemberAsync(serial, current.CancellationToken).GetAwaiter().GetResult();
                throw;
            }
        }

        if (RunSelection.ReasonFor(GetType(), test.TestCase.TestMethodName, () => DeclaredTarget.Name) is { } leftOut)
        {
            return new ValueTask(SkipLeftOutAsync(leftOut, serial, current.CancellationToken));
        }

        try
        {
            RunSelection.SkipIfSetupRan(GetType(), test.TestCase.TestMethodName);
        }
        catch (InvalidOperationException) when (serial is not null)
        {
            // A member the run leaves out never runs, and the group must not wait for it.
            EndSerialMemberAsync(serial, current.CancellationToken).GetAwaiter().GetResult();
            throw;
        }

        if (serial is not null)
        {
            Exception? predecessor;
            lock (serial.Gate)
            {
                predecessor = serial.Failure;
            }

            if (predecessor is not null)
            {
                // A member skipped for a failed predecessor never ran: the group's attempt still records it.
                serial.Session?.FinishSerialMember(
                    CacheTitle(test),
                    test.TestCase.TestMethodName,
                    new SkipException("a previous test of the serial group failed"),
                    true,
                    TestSourceOf(TestMethodOf(test)),
                    current.CancellationToken
                );
                EndSerialMemberAsync(serial, current.CancellationToken).GetAwaiter().GetResult();
                RunSelection.SkipWith("a previous test of the serial group failed");
            }

            if (serial.Session is { } open)
            {
                AdoptSession(open);
                HandOverAttempt();
                // A member that sets [Platforms] or [Targets] is refused, though it starts no session of its own.
                _ = TargetOptionsOf(method);
                open.StartSerialMember(
                    CacheTitle(test),
                    test.TestCase.TestMethodName,
                    FailsOnAppError(method),
                    FailOnAppErrorOption(method) == true
                );
                RequireAppErrorsForMember(method, CacheTitle(test));
                Running[test.UniqueID] = this;
                return default;
            }
        }

        if (method?.GetCustomAttribute<FixmeAttribute>(true) is { } fixme)
        {
            return new ValueTask(SkipFixmeWithoutSessionAsync(method, fixme, current.CancellationToken));
        }

        var started = StartSessionAsync(CacheTitle(test), 1, null, HasFailed, current.CancellationToken, method);
        return new ValueTask(RegisterRunningAsync(started, test.UniqueID, method!, serial, current.CancellationToken));
    }

    private int _serialCounted;

    internal override E2E.Internal.SourceLocation? TestSourceOf(System.Reflection.MethodBase? testMethod) =>
        RunSelection.SourceOf(testMethod);

    internal override bool IsSerialLayer(Type layer) => layer.IsDefined(typeof(SerialAttribute), true);

    internal override bool InSerialGroup => IsSerial;

    private bool IsSerial => !BuiltToPlan && GetType().IsDefined(typeof(SerialAttribute), true);

    // The members of a serial class are its facts: xUnit builds a theory's rows when it runs, so the group could not tell when the last one is done.
    private static int SerialMembersOf(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Count(method =>
                method.GetCustomAttributes(true).OfType<IFactAttribute>().FirstOrDefault() is { } fact
                && string.IsNullOrEmpty(fact.Skip)
            );

    // Upstream refuses a skip inside a serial group at collection (COLLECTION_ERROR); an unfiltered run does not collect, so it is refused here.
    private void RejectSerialMember(MethodInfo? method)
    {
        if (method is null)
        {
            return;
        }

        if (method.IsDefined(typeof(FixmeAttribute), true))
        {
            throw new TestException(
                "COLLECTION_ERROR",
                "[Fixme] cannot be used inside a serial group, which skips as one unit; set skip on the serial class instead"
            );
        }

        if (method.GetCustomAttributes(true).OfType<TheoryAttribute>().Any())
        {
            throw new TestException(
                "COLLECTION_ERROR",
                $"{GetType().Name} is [Serial], so its members are [Fact] tests: a [Theory] has rows the group cannot count"
            );
        }
    }

    // One member is done: the last one ends the group.
    private async Task EndSerialMemberAsync(SerialGroupState group, CancellationToken cancellationToken)
    {
        // A member that skipped in InitializeAsync may or may not be disposed after it: it is counted once.
        if (Interlocked.Exchange(ref _serialCounted, 1) == 1)
        {
            return;
        }

        bool last;
        lock (group.Gate)
        {
            last = ++group.Finished >= group.Members;
        }

        if (last)
        {
            await FinishE2ESerialGroupAsync(GetType(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Ends the serial group of <paramref name="fixture"/>: completes the session the members shared with the first failure of the group, if any,
    /// and disposes it. It runs after the last member (xUnit has no class-level hook that sees the class type).
    /// </summary>
    internal static Task FinishE2ESerialGroupAsync(Type fixture, CancellationToken cancellationToken) =>
        Serial.Take(fixture)?.EndAsync(cancellationToken) ?? Task.CompletedTask;

    // A member of a serial group settles its own attempt and leaves the session open for the next member; the first failure of the group is the verdict.
    private async Task FinishSerialMemberAsync()
    {
        var current = Xunit.TestContext.Current;
        var group = Serial.GroupOf(GetType(), () => SerialMembersOf(GetType()));
        var session = TakeSession();
        if (session is null)
        {
            // The first member's session never started: its failure is the group's.
            await EndSerialMemberAsync(group, current.CancellationToken).ConfigureAwait(false);
            return;
        }

        var soft = session.CloseSoftFailures();
        Exception? late = null;
        try
        {
            await session.SettleAttemptAsync(current.CancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Reported below, after the member is recorded. A cancelled run leaves the test's own result.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            late = ex;
        }

        // A member that failed or errored ends the group: the later members skip, and the session commits as failed. A skip does not.
        var memberError = ErrorForCache(current.TestState, soft, _refused) ?? late;
        var testMethod = current.Test is { } runningTest ? TestMethodOf(runningTest) : null;
        if (memberError is null)
        {
            if (await AppErrorsAfterTeardownAsync(session, testMethod).ConfigureAwait(false) is { } appErrors)
            {
                session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                memberError = appErrors;
                late ??= appErrors;
            }
        }

        var test = current.Test;
        session.FinishSerialMember(
            test is null ? GetType().FullName! : CacheTitle(test),
            test?.TestCase.TestMethodName,
            memberError,
            false,
            test is null ? null : TestSourceOf(TestMethodOf(test)),
            current.CancellationToken
        );
        lock (group.Gate)
        {
            group.Session ??= session;
            if (memberError is not null and not SkipException)
            {
                group.Failure ??= memberError;
            }
        }

        await EndSerialMemberAsync(group, current.CancellationToken).ConfigureAwait(false);
        if (soft is not null)
        {
            throw soft;
        }

        if (late is not null && current.TestState?.Result != TestResult.Failed)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(late);
        }
    }

    // A test the filters left out: its row in the report takes this instance's title, and it skips before its session starts.
    private async Task SkipLeftOutAsync(string reason, SerialGroupState? serial, CancellationToken cancellationToken)
    {
        try
        {
            await TitleRunningLeftOutAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (serial is not null)
            {
                // A member the run leaves out never runs, and the group must not wait for it.
                await EndSerialMemberAsync(serial, cancellationToken).ConfigureAwait(false);
            }
        }

        RunSelection.SkipWith(reason);
    }

    private Task TitleRunningLeftOutAsync(CancellationToken cancellationToken) =>
        Xunit.TestContext.Current.Test is { TestCase.TestMethodName: { } method } test
            ? TitleLeftOutAsync(method, CacheTitle(test), cancellationToken)
            : Task.CompletedTask;

    // The setup test that saves the session this test restores failed: the test is reported skipped, as upstream's scheduler does.
    private async Task SkipSetupFailedAsync(
        SetupFailedException failure,
        MethodInfo method,
        CancellationToken cancellationToken
    )
    {
        var discovered = RunSelection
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

        RunSelection.SkipWith(E2E.Units.SetupFailedSkip(failure.Session, failure.SetupTestId).Reason);
    }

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

        RunSelection.SkipWith(offTarget.Skip.Reason);
    }

    // A test registered with [Fixme] that the run fixture did not collect (an [Explicit] fixture runs alone) is reported here, and skips before its session starts.
    private async Task SkipFixmeWithoutSessionAsync(
        MethodInfo method,
        FixmeAttribute fixme,
        CancellationToken cancellationToken
    )
    {
        // Upstream's standing: platforms and targets are judged before a skip.
        if (OffTargetWithoutSession(method) is { } offTarget)
        {
            await SkipOffTargetAsync(method, offTarget, cancellationToken).ConfigureAwait(false);
        }

        var discovered = RunSelection
            .Discover([GetType()], GetType().Assembly, includeExplicit: true)
            .FirstOrDefault(test => test.Fixme && test.Title == method.Name);
        if (discovered is not null)
        {
            await HostTestFilters
                .ReportFixmeAsync(Config, discovered, DeclaredTarget, ResultsDirectory, cancellationToken)
                .ConfigureAwait(false);
            await TitleRunningLeftOutAsync(cancellationToken).ConfigureAwait(false);
        }

        RunSelection.SkipWith(E2E.Internal.Skip.FixmeReason(fixme.Reason));
    }

    private async Task RegisterRunningAsync(
        Task started,
        string uniqueId,
        MethodInfo method,
        SerialGroupState? serial,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await started.ConfigureAwait(false);
            await RequireAppErrorsForSessionAsync().ConfigureAwait(false);
        }
        catch (OffTargetException offTarget)
        {
            await SkipOffTargetAsync(method, offTarget, cancellationToken).ConfigureAwait(false);
        }
        catch (SetupFailedException failure)
        {
            await SkipSetupFailedAsync(failure, method, cancellationToken).ConfigureAwait(false);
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

        Running[uniqueId] = this;
    }

    /// <summary>
    /// Completes the sessions of tests that xUnit never disposed: a derived <c>InitializeAsync</c> that threw after the base started the session
    /// (a skip from a hook, say) ends the test with neither the look nor <see cref="DisposeAsync"/>. The run calls it before its report is final.
    /// </summary>
    internal static async Task CompleteAbandonedAsync()
    {
        List<Exception>? errors = null;
        foreach (var uniqueId in Running.Keys.ToArray())
        {
            // A serial member's session is the group's: the loop over the open groups below completes it.
            if (
                !Running.TryRemove(uniqueId, out var fixture)
                || fixture.IsSerial
                || fixture.TakeSession() is not { } session
            )
            {
                continue;
            }

            try
            {
                // The hook ended the test before xUnit could say how: a fixme skip is the one verdict the session knows.
                session.Complete(
                    session.RuntimeSkip is { } skip
                        ? new SkipException(skip.Reason)
                        : new TestException("TEST_FAILED", "The test ended in InitializeAsync.")
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                (errors ??= []).Add(ex);
            }
            finally
            {
                try
                {
                    await DisposeSessionAsync(session, null).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    (errors ??= []).Add(ex);
                }
            }
        }

        // A serial group whose last member never came (a filtered run, a crashed class) is ended here, with its first failure.
        foreach (var type in Serial.OpenGroups())
        {
            try
            {
                await FinishE2ESerialGroupAsync(type, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                (errors ??= []).Add(ex);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException(errors);
        }
    }

    /// <summary>The poll scope of the session of <paramref name="test"/>, whose body is about to run (.NET-only: the look attribute's <c>Before</c> names it in the test's flow).</summary>
    internal static PollScope? PollsOf(IXunitTest test) =>
        Running.TryGetValue(test.UniqueID, out var fixture) ? fixture.CurrentSession?.BodyPolls : null;

    // The test body has ended and the class is not disposed yet: a failed body is looked at now, ahead of the teardown.
    // The entry goes with the look, or with the dispose when the test method never ran.
    internal static void LookAtFailure(IXunitTest test)
    {
        if (!Running.TryRemove(test.UniqueID, out var fixture))
        {
            return;
        }

        // A route or dialog handler that failed after the last step fails the attempt here, as a step would. A body that failed first keeps
        // its own failure as the verdict, and the handler's is only collected so it does not reach the next test.
        fixture.BodyDone();
        // A body that failed or skipped notes what it left running beside its verdict, before the settle reads it as a passing body's.
        var ended = Xunit.TestContext.Current.TestState;
        if (ended is { Result: TestResult.Failed or TestResult.Skipped })
        {
            var cause =
                ended.Result == TestResult.Skipped
                    ? new SkipException("skipped")
                    : ErrorForCache(ended, null, fixture._refused)!;
            fixture.CurrentSession?.NoteNotAwaitedAsync(cause).GetAwaiter().GetResult();
        }

        var late = fixture.SettleLate();
        if (Xunit.TestContext.Current.TestState is { Result: TestResult.Failed } state)
        {
            Look(fixture, ErrorForCache(state, null, fixture._refused)!);
            return;
        }

        if (late is not null)
        {
            // xUnit keeps only a failure's type and message, so the failure is kept here for the report to read its code.
            fixture._refused ??= late as TestException;
            Look(fixture, late);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(late);
        }

        // The body passed: an uncaught app error it met is noted now, and its screen captured before a derived DisposeAsync navigates away.
        if (Xunit.TestContext.Current.TestState?.Result == TestResult.Passed)
        {
            fixture.NoteAppErrorsAfterBody(TestMethodOf(test));
        }
    }

    private static MethodInfo? TestMethodOf(IXunitTest test) => (test.TestCase as IXunitTestCase)?.TestMethod?.Method;

    private static MethodInfo? TestMethodOf(ITest test) => (test.TestCase as IXunitTestCase)?.TestMethod?.Method;

    internal void NoteAppErrorsAfterBody(MethodInfo? method)
    {
        try
        {
            AppErrorsAfterBodyAsync(method).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException cancelled)
        {
            // Capturing the screen is a courtesy; the final check still reports the app error.
            System.Diagnostics.Debug.WriteLine(cancelled.Message);
        }
    }

    private static void Look(E2ETest fixture, Exception failure)
    {
        try
        {
            fixture.CaptureFailureEvidenceAsync(failure).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // The look is a courtesy: the test's own failure is the one to report.
        }
    }

    private Exception? SettleLate()
    {
        try
        {
            SettleAttemptAsync(Xunit.TestContext.Current.CancellationToken).GetAwaiter().GetResult();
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

    public virtual async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (Xunit.TestContext.Current.Test is { } running)
        {
            // The look removes it when the test method ran. A test that never got there (a failed setup) leaves it here.
            Running.TryRemove(running.UniqueID, out _);
        }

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

        var current = Xunit.TestContext.Current;
        var soft = session.CloseSoftFailures();

        // A handler that failed during the teardown, with no step after it, fails the attempt before the verdict.
        Exception? late = null;
        try
        {
            await session.SettleAttemptAsync(current.CancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The run was cancelled: the test's own result stands.
        }
#pragma warning disable CA1031 // Reported below, after the session is released.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            late = ex;
        }

        // An app error the test passed with is found once the teardown is over, a derived DisposeAsync included (upstream's final check).
        if ((ErrorForCache(current.TestState, soft, _refused) ?? late) is null)
        {
            var method = current.Test is { } test ? TestMethodOf(test) : null;
            if (await AppErrorsAfterTeardownAsync(session, method).ConfigureAwait(false) is { } appErrors)
            {
                session.FailurePhase = session.AppErrorAtBody ? "body" : "afterEach";
                late ??= appErrors;
            }
        }

        // A setup test that passed every check, its app errors included, saves its sessions; a contract it broke fails it, and its result stands.
        if (
            current.TestState?.Result is TestResult.Passed
            && soft is null
            && (ErrorForCache(current.TestState, soft, _refused) ?? late) is null
        )
        {
            try
            {
                await session.FinishSetupAsync(true, current.CancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The run was cancelled: the test's own result stands.
            }
#pragma warning disable CA1031 // Reported below, after the session is released.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                late = ex;
            }
        }

        try
        {
            session.Complete(ErrorForCache(current.TestState, soft, _refused) ?? late, current.CancellationToken);
        }
        finally
        {
            await DisposeSessionAsync(session, soft).ConfigureAwait(false);
        }

        if (soft is not null)
        {
            throw soft;
        }

        // A test that failed already keeps its first failure as the verdict.
        if (late is not null && current.TestState?.Result != TestResult.Failed)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(late);
        }
    }

    // A cleanup error must not hide the soft failures, so both are reported.
    private static async Task DisposeSessionAsync(E2ESession session, TestException? soft)
    {
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (soft is not null)
        {
            throw new AggregateException(soft, ex);
        }
    }

    // The xUnit result is set when the test body ends, before the test class is disposed.
    private static bool HasFailed()
    {
        return Xunit.TestContext.Current.TestState?.Result == TestResult.Failed;
    }

    private static readonly HashSet<string> CancellationTypes = new(StringComparer.Ordinal)
    {
        typeof(OperationCanceledException).FullName!,
        typeof(TaskCanceledException).FullName!,
    };

    // xUnit keeps only the failure's type and message. The session itself knows when an agent call hit
    // a model outage or a stale replay, so the cache still keeps its entries then.
    // xUnit's own skips: Assert.Skip and Skip.Test (upstream's isRuntimeSkip).
    internal override bool IsRuntimeSkip(Exception thrown) =>
        thrown is SkipException || thrown.Message.StartsWith(RunSelection.DynamicSkipToken, StringComparison.Ordinal);

    private static Exception? ErrorForCache(TestResultState? state, TestException? soft, TestException? refused = null)
    {
        // A soft failure outranks a skip: xUnit fails the test at dispose, so the cache sees a failure.
        if (state?.Result is TestResult.Passed || (soft is not null && state?.Result is TestResult.Skipped))
        {
            return soft;
        }

        var type = state?.ExceptionTypes?.FirstOrDefault();
        var message = state?.ExceptionMessages?.FirstOrDefault();
        if (
            state?.Result == TestResult.Skipped
            || string.Equals(type, typeof(SkipException).FullName, StringComparison.Ordinal)
        )
        {
            return new SkipException(string.IsNullOrWhiteSpace(message) ? "skipped" : message);
        }

        // A cancelled test stays a cancellation: the session reads the runner's token to tell the user's cancel from any other.
        if (type is not null && CancellationTypes.Contains(type))
        {
            return new OperationCanceledException(
                string.IsNullOrWhiteSpace(message) ? "The test was cancelled." : message
            );
        }

        // The refusal of Fixme, and what the body left running, keep their own code, which the host's type and message cannot carry.
        if (
            refused is not null
            && string.Equals(type, typeof(TestException).FullName, StringComparison.Ordinal)
            && string.Equals(message, refused.Message, StringComparison.Ordinal)
        )
        {
            return refused;
        }

        return new TestException("TEST_FAILED", string.IsNullOrWhiteSpace(message) ? "The test failed." : message);
    }
}
