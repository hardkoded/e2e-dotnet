// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>A test file as the realm names it (upstream's <c>FileRef</c>, <c>run/realm.ts</c>).</summary>
/// <param name="File">The project-relative path.</param>
/// <param name="AbsolutePath">The absolute path.</param>
internal sealed record FileRef(string File, string AbsolutePath);

/// <summary>One test module's registration and the scopes entered in it (upstream's <c>Realm</c>, <c>run/realm.ts</c>).</summary>
internal sealed class Realm(
    string file,
    ModuleRegistration registration,
    IReadOnlyDictionary<string, RegisteredTest> testsByKey
)
{
    /// <summary>The project-relative test file, which a hook failure names so a rerun can find its scope's tests.</summary>
    public string File => file;

    /// <summary>What the module registered.</summary>
    public ModuleRegistration Registration => registration;

    /// <summary>Registered tests by title-path key, for per-attempt lookup.</summary>
    public IReadOnlyDictionary<string, RegisteredTest> TestsByKey => testsByKey;

    /// <summary>The scopes whose <c>beforeAll</c> ran in this realm, in entry order (outermost first), each with the failure that ended its <c>beforeAll</c> if one did. A scope leaves the list when its <c>afterAll</c> has run (upstream's <c>entered</c>).</summary>
    public List<EnteredScope> Entered { get; } = [];

    internal static string TitlePathKey(IReadOnlyList<string> titlePath) => string.Join("\u0000", titlePath);
}

/// <summary>A scope a realm entered, and the failure that ended its <c>beforeAll</c>, when one did.</summary>
internal sealed class EnteredScope(GroupNode? scope)
{
    /// <summary>The group, or null for the file scope.</summary>
    public GroupNode? Scope => scope;

    /// <summary>The failure of the scope's <c>beforeAll</c>: a test that follows it in the scope is left out with it.</summary>
    public Exception? Failed { get; set; }
}

/// <summary>
/// Runs suite-scope hooks with per-realm entry tracking (upstream's <c>RealmManager</c>, <c>run/realm.ts</c>, for the one worker of an in-memory run).
/// A suite hook runs with the worker fixtures it names, on the attempt <see cref="SuiteAttempt"/> gives it (<c>openSuiteHooks</c>).
/// </summary>
internal sealed class RealmManager(
    WorkerFixturePool workers,
    BuiltInTarget target,
    TimeSpan? timeout = null,
    TimeSpan? cleanupTimeout = null,
    ISuiteAttemptHost? host = null,
    Func<string, string>? redact = null,
    List<ReportError>? runErrors = null,
    TimeSpan? assertionTimeout = null,
    PassOptions? toPass = null,
    IReadOnlyList<TimeSpan>? pollIntervals = null,
    Func<FileRef, Task<ModuleRegistration>>? load = null
)
{
    private readonly SuiteAttemptContext _suiteAttempts = new(
        host ?? new InMemorySuiteAttemptHost(target, workers),
        cleanupTimeout ?? E2EDefaults.CleanupTimeout,
        assertionTimeout ?? E2EDefaults.AssertionTimeout,
        toPass ?? new PassOptions { Timeout = TimeSpan.Zero, Intervals = ExpectRetry.DefaultIntervals },
        pollIntervals ?? ExpectRetry.DefaultIntervals
    );

    private readonly TimeSpan _timeout = timeout ?? E2EDefaults.TestTimeout;
    private readonly TimeSpan _cleanupTimeout = cleanupTimeout ?? E2EDefaults.CleanupTimeout;

    /// <summary>The suite hook failures of the run, which no test result carries (upstream's <c>runErrors</c>).</summary>
    public List<ReportError> RunErrors { get; } = runErrors ?? [];

    /// <summary>
    /// Loads a test file and adopts what it registered (upstream's <c>create</c>). A .NET assembly has no module to import, so <c>load</c>
    /// (.NET-only) is what the host hands the manager to read a file's registration; a manager made without one refuses.
    /// </summary>
    public async Task<Realm> CreateAsync(FileRef file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (load is null)
        {
            throw new InvalidOperationException("this realm manager has no module loader");
        }

        return Adopt(await load(file).ConfigureAwait(false), file.File);
    }

    /// <summary>
    /// Wraps a registration no realm holds as a realm (upstream's <c>adopt</c>). A test is found by its title path, so two tests of one file must not share one
    /// (a later one replaces the earlier, as upstream's map does).
    /// </summary>
    public Realm Adopt(ModuleRegistration registration, string file)
    {
        var testsByKey = new Dictionary<string, RegisteredTest>();
        foreach (var test in registration.Tests)
        {
            testsByKey[Realm.TitlePathKey(test.TitlePath)] = test;
        }

        return new Realm(file, registration, testsByKey);
    }

    /// <summary>Finds a registered test in a realm by its exact title path (upstream's <c>findRegistered</c>).</summary>
    public static RegisteredTest? FindRegistered(Realm realm, IReadOnlyList<string> titlePath) =>
        realm.TestsByKey.GetValueOrDefault(Realm.TitlePathKey(titlePath));

    /// <summary>
    /// A test's hooks of one kind in execution order (upstream's <c>hooksFor</c>). <c>beforeEach</c> runs outer scope to inner, each scope's hooks in declaration
    /// order, wherever in the file a scope's hooks were declared relative to the test or to nested groups. <c>afterEach</c> mirrors it: inner scope to outer, each
    /// scope's hooks in reverse declaration order.
    /// </summary>
    public IReadOnlyList<TestHook> HooksFor(Realm realm, RegisteredTest test, string kind)
    {
        var ordered = Registry
            .HooksFor(realm.Registration, test)
            .OfType<TestHook>()
            .Where(hook => hook.Kind == kind)
            .ToList();
        if (kind != "beforeEach")
        {
            ordered.Reverse();
        }

        return ordered;
    }

    /// <summary>Enters, outermost first, each of the scopes <paramref name="test"/> sits in that the realm has not entered yet and runs its <c>beforeAll</c> hooks (upstream's <c>enterScopes</c>). Returns the failure of the first hook that failed, or null. <paramref name="shared"/> is the attempt already open on the engine (a serial group's), which the hooks run on (upstream's <c>shared</c>, a <c>TargetSession</c>).</summary>
    public async Task<Exception?> EnterScopesAsync(
        Realm realm,
        RegisteredTest test,
        CancellationToken cancellationToken,
        ISuiteAttemptSession? shared = null
    )
    {
        var hooks = new SuiteAttempt(_suiteAttempts, shared);
        try
        {
            foreach (var scope in Registry.ScopeChain(test))
            {
                if (realm.Entered.Find(entered => entered.Scope == scope) is { } already)
                {
                    if (already.Failed is not null)
                    {
                        return already.Failed;
                    }

                    continue;
                }

                // The scope counts as entered once its first hook started: its afterAll runs even when a hook fails.
                var enteredScope = new EnteredScope(scope);
                realm.Entered.Add(enteredScope);
                foreach (var hook in ScopeHooks(realm, scope, "beforeAll"))
                {
                    try
                    {
                        await hooks.RunAsync(hook, _timeout, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                        when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                    {
                        enteredScope.Failed = ex;
                        RunErrors.Add(HookFailed(realm, scope, "beforeAll", ex));
                        return ex;
                    }
                }
            }

            return null;
        }
        finally
        {
            await hooks.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Closes every entered scope that none of <paramref name="remaining"/> (the tests still to run in this realm) sits in, innermost first, running its <c>afterAll</c> hooks in
    /// reverse declaration order (upstream's <c>leaveFinished</c>), so a scope's <c>afterAll</c> runs when its last runnable member leaves it, not when the file ends. Returns the first
    /// <c>afterAll</c> failure. Every failure is a run error, and the remaining hooks and scopes still run.
    /// </summary>
    public Task<Exception?> LeaveFinishedAsync(
        Realm realm,
        IEnumerable<IReadOnlyList<string>> remaining,
        ISuiteAttemptSession? shared = null
    ) =>
        // A test the realm cannot find never runs here, so it holds nothing open.
        LeaveFinishedAsync(
            realm,
            remaining.Select(titlePath => FindRegistered(realm, titlePath)).OfType<RegisteredTest>(),
            shared
        );

    /// <summary><see cref="LeaveFinishedAsync(Realm, IEnumerable{IReadOnlyList{string}}, ISuiteAttemptSession)"/> for the tests themselves (.NET-only: an in-memory run keeps the tests it registered, whose titles need not be unique).</summary>
    public async Task<Exception?> LeaveFinishedAsync(
        Realm realm,
        IEnumerable<RegisteredTest> remaining,
        ISuiteAttemptSession? shared = null
    )
    {
        var needed = remaining.SelectMany(Registry.ScopeChain).ToHashSet();
        var failure = default(Exception);
        var hooks = new SuiteAttempt(_suiteAttempts, shared);
        try
        {
            foreach (var entered in Enumerable.Reverse(realm.Entered.ToList()))
            {
                if (needed.Contains(entered.Scope))
                {
                    continue;
                }

                realm.Entered.Remove(entered);
                foreach (var hook in Enumerable.Reverse(ScopeHooks(realm, entered.Scope, "afterAll")))
                {
                    try
                    {
                        await hooks.RunAsync(hook, _cleanupTimeout, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        RunErrors.Add(HookFailed(realm, entered.Scope, "afterAll", ex));
                        failure ??= ex;
                    }
                }
            }
        }
        finally
        {
            await hooks.CloseAsync().ConfigureAwait(false);
        }

        return failure;
    }

    /// <summary>Closes every entered scope: the realm ends here (upstream's <c>leave</c>).</summary>
    public async Task<Exception?> LeaveAsync(Realm realm, ISuiteAttemptSession? shared = null) =>
        await LeaveFinishedAsync(realm, Array.Empty<RegisteredTest>(), shared).ConfigureAwait(false);

    /// <summary>One scope's hooks of one kind, in declaration order (upstream's <c>scopeHooks</c>).</summary>
    private static List<SuiteHook> ScopeHooks(Realm realm, GroupNode? scope, string kind) =>
        [.. realm.Registration.Hooks.OfType<SuiteHook>().Where(hook => hook.Kind == kind && hook.Group == scope)];

    /// <summary>
    /// The message a suite hook's failure is reported with: the phase, then what the failure means. It is also the reason of the
    /// <c>hook-failed</c> skip the tests left behind get. Upstream's <c>hookFailed</c> message.
    /// </summary>
    /// <param name="phase"><c>beforeAll</c> or <c>afterAll</c>.</param>
    /// <param name="cause">What the hook threw.</param>
    internal static string HookFailureMessage(string phase, Exception cause) =>
        $"{phase} failed: {ErrorSerializer.Classify(cause).Message}";

    /// <summary>The <c>HOOK_FAILED</c> error of a suite hook's failure, without the scope a run error carries (upstream's <c>hookFailed</c>).</summary>
    internal static ReportError HookFailureError(string phase, Exception cause, Func<string, string>? redact = null) =>
        new("HOOK_FAILED", (redact ?? (text => text))(HookFailureMessage(phase, cause)), phase) { Category = "test" };

    /// <summary>A suite hook failure as a run error (upstream's <c>hookFailed</c>); the run's file and target name the scope, as results do.</summary>
    private ReportError HookFailed(Realm realm, GroupNode? scope, string phase, Exception cause)
    {
        // A group with an empty title is an in-memory run's file scope: it names no title path.
        var titlePath = Registry.GroupTitles(scope).Where(title => title.Length > 0).ToList();
        return HookFailureError(phase, cause, redact) with
        {
            ScopeId = titlePath.Count == 0 ? "file" : string.Join(" \u203a ", titlePath),
            Scope = new E2E.Reports.HookScope
            {
                File = realm.File,
                TargetId = target.Name,
                TitlePath = titlePath,
            },
        };
    }

    /// <summary>
    /// Runs one hook within its budget (upstream's <c>runHook</c>, <c>run/realm.ts</c>): one that overruns fails with <c>TEST_TIMEOUT</c> naming <paramref name="label"/>, and
    /// <paramref name="onTimeout"/> lets the caller cancel what it started. The hook owns the <c>expect.poll</c> calls it starts: one still running when it returns fails it
    /// with <c>STEP_NOT_AWAITED</c> and is cancelled, and one left by a hook that failed is cancelled beside that failure.
    /// </summary>
    internal static Task RunHookAsync(string label, Func<Task> run, TimeSpan timeout, Action? onTimeout = null) =>
        RunHookAsync(
            label,
            run,
            (work, timedOut) =>
                Time.WithTimeout(
                    Task.Run(async () =>
                    {
                        await work.ConfigureAwait(false);
                        return 0;
                    }),
                    timeout,
                    timedOut
                ),
            onTimeout
        );

    /// <summary>
    /// <see cref="RunHookAsync(string, Func{Task}, TimeSpan, Action?)"/> within a timeout <c>SetTimeout</c> can move (upstream's <c>runHook</c> with an
    /// <c>AttemptTimeout</c>): the hook times out when <paramref name="timedOut"/> is cancelled.
    /// </summary>
    internal static Task RunHookAsync(
        string label,
        Func<Task> run,
        CancellationToken timedOut,
        Action? onTimeout = null,
        Func<bool>? timeoutElapsed = null
    ) =>
        RunHookAsync(
            label,
            run,
            async (work, expired) =>
            {
                var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await using var registration = timedOut.Register(() => cancelled.TrySetResult()).ConfigureAwait(false);
                var settled = await Task.WhenAny(work, cancelled.Task).ConfigureAwait(false);

                // A step that failed as the deadline arrived was cut by the timeout, which cancelled it first: upstream's timer rejects the race
                // before the step throws, so the timeout is the verdict. The port's two completions race on the thread pool, so the cut step's
                // cancellation can be seen first.
                if (settled != work || (timedOut.IsCancellationRequested && IsCutByTimeout(work)))
                {
                    throw expired();
                }

                // The attempt's budget and the hook's timer are two timers on one timeout. A call the budget cut at its deadline can fail a moment before the
                // timer fires; that cancellation is the timeout's, so wait (bounded) for the timer rather than report "operation cancelled".
                if (
                    timeoutElapsed?.Invoke() == true
                    && !timedOut.IsCancellationRequested
                    && await CancelledAsync(work).ConfigureAwait(false)
                )
                {
                    await Task.WhenAny(cancelled.Task, Task.Delay(TimerGrace)).ConfigureAwait(false);
                    // Still the timeout's only when the caller did not cancel in the meantime; a caller's cancel stays a cancellation, whatever
                    // error the cut call ended with.
                    if (timeoutElapsed?.Invoke() != true)
                    {
                        throw new OperationCanceledException();
                    }

                    if (timedOut.IsCancellationRequested)
                    {
                        throw expired();
                    }
                }

                await work.ConfigureAwait(false);
            },
            onTimeout
        );

    // How long a hook whose call a timeout cut waits for the timeout's own timer to fire.
    private static readonly TimeSpan TimerGrace = TimeSpan.FromSeconds(1);

    // Whether a finished task ended as cancelled: a cancellation, or the cancelled error a step records for a call the timeout cut.
    private static async Task<bool> CancelledAsync(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
            return false;
        }
        catch (Exception ex)
        {
            return ex is OperationCanceledException or TestException { Code: ErrorSerializer.Cancelled };
        }
    }

    /// <summary>Whether <paramref name="work"/> failed with the cancellation a phase's timeout cuts a step with (<c>TimeOutIfDue</c>).</summary>
    private static bool IsCutByTimeout(Task work) =>
        work.IsFaulted
        && work.Exception?.GetBaseException() is { } error
        && string.Equals(ErrorSerializer.Classify(error).Code, ErrorSerializer.Cancelled, StringComparison.Ordinal);

    private static async Task RunHookAsync(
        string label,
        Func<Task> run,
        Func<Task, Func<Exception>, Task> race,
        Action? onTimeout
    )
    {
        ArgumentNullException.ThrowIfNull(run);
        var polls = new PollScope($"the {label}");
        var work = PollScopes.RunInPollScope(polls, () => Task.Run(run));
        try
        {
            await race(work, () =>
                {
                    onTimeout?.Invoke();
                    return new TestException("TEST_TIMEOUT", $"{label} timed out");
                })
                .ConfigureAwait(false);
        }
        catch
        {
            _ = polls.Close();
            await polls.SettleAsync().ConfigureAwait(false);
            // The hook was given up on: what its work rejects with afterwards is the abandoned work's, already told as the hook's failure, not a stray.
            _ = work.ContinueWith(
                static task =>
                {
                    foreach (var inner in task.Exception!.Flatten().InnerExceptions)
                    {
                        AbandonedWork.MarkRejection(inner);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            throw;
        }

        var notAwaited = polls.Close();
        await polls.SettleAsync().ConfigureAwait(false);
        if (notAwaited is not null)
        {
            throw notAwaited;
        }
    }
}
