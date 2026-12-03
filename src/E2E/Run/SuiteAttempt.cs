// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The attempt code that outlives a test runs in (upstream's <c>OpenAttempt</c>, <c>run/suite-attempt.ts</c>). .NET-only: upstream's holds the
/// attempt's built-ins, <c>AttemptBudget</c>, and <c>StepRecorder</c> as fields; the port's host builds them from its own session, so this is the
/// surface <see cref="SuiteAttempt"/> reads.
/// </summary>
internal interface ISuiteAttemptSession
{
    /// <summary>The attempt's built-in fixtures.</summary>
    BuiltInReader BuiltIns { get; }

    /// <summary>Gives the code the budget of a pass that follows <paramref name="interrupt"/> (upstream's <c>AttemptBudget.enter</c>); cancelling it stops the engine calls the code made.</summary>
    CancellationTokenSource Enter(CancellationToken interrupt);

    /// <summary>Names what times the hook out, so a step that fails as its deadline arrives is recorded as cut (upstream's <c>StepRecorder.timedBy</c>); disposing the result ends it.</summary>
    IDisposable TimedBy(IPhaseTimeout timeout);

    /// <summary>Caps the engine calls the code makes at <paramref name="deadline"/>, the hook's, which <c>test.setTimeout</c> moves (upstream's <c>AttemptBudget.shiftDeadline</c>); null for no cap.</summary>
    void SetBudgetDeadline(Deadline? deadline);

    /// <summary>Names who the steps the code starts belong to (upstream's <c>StepRecorder.owner</c>).</summary>
    void Own(string owner);

    /// <summary>Fails the steps the code started and did not await, and returns that failure; null when none was left running (upstream's <c>abandonRunning</c>).</summary>
    Exception? AbandonRunning();

    /// <summary>
    /// .NET-only: waits for the steps the hook's timeout cut to end, which they do a moment after it fires (<c>StepRecorder.WaitForRunningAsync</c>), so
    /// <see cref="AbandonRunning"/> does not record them as not awaited.
    /// </summary>
    Task WaitForCutAsync();

    /// <summary>Completes once what <see cref="AbandonRunning"/> cancelled has settled (upstream's <c>settleAbandoned</c>).</summary>
    Task SettleAbandonedAsync();

    /// <summary>Ends the attempt.</summary>
    Task CloseAsync();
}

/// <summary>The executor capabilities a suite attempt borrows (upstream's <c>SuiteAttemptHost</c>, <c>run/suite-attempt.ts</c>).</summary>
internal interface ISuiteAttemptHost
{
    /// <summary>The target the run executes.</summary>
    BuiltInTarget Target { get; }

    /// <summary>Cancelled when the run is interrupted.</summary>
    CancellationToken InterruptSignal { get; }

    /// <summary>Started service values exposed by the <c>services</c> fixture.</summary>
    IReadOnlyDictionary<string, object?> Services { get; }

    /// <summary>The worker fixtures.</summary>
    WorkerFixturePool WorkerFixtures { get; }

    /// <summary>Opens a short attempt on the engine (upstream's <c>launchSession</c> with the attempt built around it); <paramref name="shared"/> is the attempt already open on it, which the code then runs on.</summary>
    Task<ISuiteAttemptSession> OpenAsync(ISuiteAttemptSession? shared, CancellationToken cancellationToken);

    /// <summary>Called with a failure that belongs to no test: a launch failure, a failed teardown (upstream's <c>runErrors</c>). <paramref name="phase"/> is <c>launch</c> or <c>cleanup</c>.</summary>
    void RunError(string phase, Exception error);
}

/// <summary>What one pass of suite hooks runs on (upstream's <c>SuiteHookSession</c>, <c>run/realm.ts</c>).</summary>
internal interface ISuiteHookSession
{
    /// <summary>Runs one suite hook with its worker fixtures, within <paramref name="timeout"/>.</summary>
    Task RunAsync(SuiteHook hook, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>Ends what the pass opened for its hooks.</summary>
    Task CloseAsync();
}

/// <summary>What code that outlives a test runs on, and what it does not expose itself: the host and the run's cleanup timeout (upstream's <c>SuiteAttemptContext</c>).</summary>
internal sealed record SuiteAttemptContext(ISuiteAttemptHost Host, TimeSpan CleanupTimeout);

/// <summary>
/// What code that outlives a test runs on: a pass of suite hooks (the <c>beforeAll</c> hooks of the scopes a test enters, or the <c>afterAll</c> hooks of the
/// scopes it leaves), or the worker fixtures' teardowns (upstream's <c>SuiteAttempt</c>, <c>run/suite-attempt.ts</c>).
/// On an engine that isolates each attempt the code sees <c>platform</c> and nothing opens. On one whose state outlives an attempt it also sees the engine's
/// fixtures, <c>app</c>, and <c>screen</c>, from the attempt already open or from a short attempt of its own. A hook that fails is a run error naming its scope.
/// </summary>
internal sealed class SuiteAttempt(SuiteAttemptContext context, ISuiteAttemptSession? shared = null) : ISuiteHookSession
{
    /// <summary>The open attempt, or the launch failure, reported once as a run error, that left the pass without one.</summary>
    private Task<(ISuiteAttemptSession? Attempt, Exception? Failure)>? _opened;

    /// <summary>Runs one suite hook with the worker fixtures it names, within <paramref name="timeout"/>.</summary>
    public async Task RunAsync(SuiteHook hook, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hook);
        var host = context.Host;
        var plan = FixturePlanner.PlanSuiteHook(host.Target, hook);
        var label = $"{hook.Kind} hook";
        await WithinAsync(
                label,
                timeout,
                plan.UsesEngine,
                hook.Kind == "beforeAll" ? "a beforeAll hook" : "an afterAll hook",
                hook.Kind == "beforeAll",
                async (builtIns, owns, signal) =>
                {
                    var bound = FixturePool.BindFixtures(new BindOptions(plan, builtIns, host.WorkerFixtures, signal));
                    try
                    {
                        await bound
                            .SetUpAsync(fixture => owns(FixturePool.FixtureSetup(fixture)))
                            .ConfigureAwait(false);
                        owns($"the {label}");
                        await bound.CallAsync(hook).ConfigureAwait(false);
                    }
                    finally
                    {
                        // A suite hook sees worker fixtures only: the pool owns their teardown, and taking the (empty) list ends the binding.
                        _ = bound.Teardowns();
                    }
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="body"/> within <paramref name="timeout"/>, on an attempt when it <paramref name="usesEngine"/> and one can open. When none can, the code
    /// still runs, so an <c>afterAll</c> that needs no device and a worker fixture's teardown are not skipped; reading a built-in that needs an attempt then fails with
    /// the reason. The steps <paramref name="body"/> starts are <paramref name="label"/>'s unless it says otherwise through <c>owns</c>. <paramref name="hookName"/> names the
    /// code to <c>SetTimeout</c>, which moves the timeout, the attempt's budget with it, only when it is <paramref name="settable"/> (upstream's <c>running</c>).
    /// </summary>
    public async Task WithinAsync(
        string label,
        TimeSpan timeout,
        bool usesEngine,
        string hookName,
        bool settable,
        Func<BuiltInReader, Action<string>, CancellationToken, Task> body,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(body);
        var host = context.Host;
        var (attempt, reason) = await AcquireAsync(usesEngine).ConfigureAwait(false);
        var builtIns = attempt?.BuiltIns
            ?? FixturePool.AttemptlessBuiltIns(
                host.Target,
                host.Services,
                Unavailable(reason, label, host.Target.Engine?.Name ?? "none")
            );
        using var hookAbort = attempt?.Enter(host.InterruptSignal) ?? new CancellationTokenSource();
        // The caller's cancellation stops the code too: setup of the next fixture, and the hook.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, hookAbort.Token);
        // The hook's timeout, which test.setTimeout moves, for the engine calls the code makes as for the code (upstream's AttemptTimeout over the hook's budget).
        using var timedOut = new CancellationTokenSource();
        var attemptTimeout = new AttemptTimeout(timedOut, timeout, TimeProvider.System, (_, deadline) =>
            attempt?.SetBudgetDeadline(deadline)
        );
        if (timeout > TimeSpan.Zero && timeout != System.Threading.Timeout.InfiniteTimeSpan)
        {
            timedOut.CancelAfter(timeout);
            attempt?.SetBudgetDeadline(new Deadline(timeout, TimeProvider.System));
        }

        using var timed = attempt?.TimedBy(attemptTimeout);
        var running = new RunningSuiteHook(
            hookName,
            settable ? update => attemptTimeout.Set(update) ? TimeoutChange.Set : TimeoutChange.Ended : null
        );
        var leave = host.WorkerFixtures.Enter(builtIns);
        Exception? failure = null;
        Exception? notAwaited = null;
        try
        {
            void Owns(string owner) => attempt?.Own(owner);
            Owns($"the {label}");
            try
            {
                await TestTimeout
                    .InSuiteHookAsync(running, () =>
                        RealmManager.RunHookAsync(
                            label,
                            () => body(builtIns, Owns, linked.Token),
                            timedOut.Token,
                            () => hookAbort.Cancel()
                        )
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failure = ex;
            }
            finally
            {
                // The race settled: code the hook left running cannot move its timeout any more.
                attemptTimeout.End();
            }

            // A step the code started and did not await is failed at its call and cancelled, as after a test body: left alone it would fail once this
            // attempt closed, as a stray rejection charged to whichever test ran then.
            if (attempt is not null && timedOut.IsCancellationRequested)
            {
                await attempt.WaitForCutAsync().ConfigureAwait(false);
            }

            notAwaited = attempt?.AbandonRunning();
            if (attempt is not null && notAwaited is not null)
            {
                await hookAbort.CancelAsync().ConfigureAwait(false);
                // Bounded by the cleanup timeout; whether the steps settled in time or failed, the failure below is what the caller needs.
                var settled = attempt.SettleAbandonedAsync();
                _ = settled.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
                _ = await Task.WhenAny(settled, Task.Delay(context.CleanupTimeout)).ConfigureAwait(false);
            }
        }
        finally
        {
            leave();
        }

        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        if (notAwaited is not null)
        {
            throw notAwaited;
        }
    }

    /// <summary>Ends the attempt the pass opened, if it opened one.</summary>
    public async Task CloseAsync()
    {
        if (_opened is null)
        {
            return;
        }

        if ((await _opened.ConfigureAwait(false)).Attempt is { } attempt)
        {
            await attempt.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The error for built-in <c>name</c> when <paramref name="label"/> reads it with no attempt behind it, saying why there is none.</summary>
    private static Func<string, Exception> Unavailable(NoAttempt reason, string label, string engineName)
    {
        static string Refuse(string name, string label, string because) =>
            $"\"{name}\" is not available to the {label}: {because}";
        return reason.Kind switch
        {
            NoAttemptKind.Isolated => name => new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                Refuse(
                    name,
                    label,
                    $"engine {engineName} gives each attempt a fresh surface, so nothing of it outlives a test"
                )
            ),
            NoAttemptKind.Unnamed => name => new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                Refuse(name, label, "it names no engine fixture in its first parameter, so no attempt opened for it")
            ),
            NoAttemptKind.Interrupted => name => new E2EException(
                "INTERRUPTED",
                Refuse(name, label, "the run was interrupted, so no attempt opens for it")
            ),
            _ => name =>
            {
                var failure = ErrorSerializer.Classify(reason.Failure!);
                return new E2EException(
                    failure.Code,
                    Refuse(name, label, $"the attempt suite hooks run in could not open: {failure.Message}")
                );
            },
        };
    }

    /// <summary>The attempt the code runs in, opened at the first call that needs one, or why it has none.</summary>
    private async Task<(ISuiteAttemptSession? Attempt, NoAttempt Reason)> AcquireAsync(bool usesEngine)
    {
        var host = context.Host;
        if (host.Target.Engine?.Isolation != EngineIsolation.Worker)
        {
            return (null, new NoAttempt(NoAttemptKind.Isolated));
        }

        if (!usesEngine)
        {
            return (null, new NoAttempt(NoAttemptKind.Unnamed));
        }

        if (_opened is null && host.InterruptSignal.IsCancellationRequested)
        {
            return (null, new NoAttempt(NoAttemptKind.Interrupted));
        }

        _opened ??= OpenOnceAsync();
        var (attempt, failure) = await _opened.ConfigureAwait(false);
        return (attempt, new NoAttempt(NoAttemptKind.Failed, failure));
    }

    private async Task<(ISuiteAttemptSession? Attempt, Exception? Failure)> OpenOnceAsync()
    {
        try
        {
            return (await context.Host.OpenAsync(shared, context.Host.InterruptSignal).ConfigureAwait(false), null);
        }
        catch (Exception ex)
        {
            context.Host.RunError("launch", ex);
            return (null, ex);
        }
    }

    /// <summary>
    /// Tears the worker fixtures down, last set up first, each within its own cleanup budget (upstream's <c>tearDownWorkerFixtures</c>). On an engine whose state
    /// outlives an attempt a teardown that reaches the engine runs in a short attempt, so a worker fixture that holds <c>device</c> can still drive it. A failed
    /// teardown is a run error.
    /// </summary>
    public static async Task TearDownWorkerFixturesAsync(SuiteAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var teardowns = context.Host.WorkerFixtures.Close();
        if (teardowns.Count == 0)
        {
            return;
        }

        var attempt = new SuiteAttempt(context);
        try
        {
            foreach (var teardown in teardowns)
            {
                try
                {
                    await attempt
                        .WithinAsync(
                            $"fixture \"{teardown.Name}\" teardown",
                            context.CleanupTimeout,
                            teardown.UsesEngine,
                            $"a worker fixture \"{teardown.Name}\" teardown",
                            false,
                            (_, _, _) => teardown.Run(),
                            CancellationToken.None
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    context.Host.RunError("cleanup", ex);
                }
            }
        }
        finally
        {
            await attempt.CloseAsync().ConfigureAwait(false);
        }
    }

    private enum NoAttemptKind
    {
        Isolated,
        Unnamed,
        Interrupted,
        Failed,
    }

    /// <summary>Why code runs with no attempt behind it: the engine isolates each attempt, the code names no fixture that needs one, the run was interrupted, or the attempt could not open (upstream's <c>NoAttempt</c>).</summary>
    private readonly record struct NoAttempt(NoAttemptKind Kind, Exception? Failure = null);
}

/// <summary>
/// The host of an in-memory run (.NET-only: upstream's is the <c>TargetExecutor</c>). The in-memory runner drives an <see cref="IEngine"/>, which declares no
/// <c>isolation</c>, so every attempt is isolated and no suite attempt ever opens; an engine whose state outlives an attempt is refused where it would open one.
/// </summary>
internal sealed class InMemorySuiteAttemptHost(
    BuiltInTarget target,
    WorkerFixturePool workerFixtures,
    Action<string, Exception>? onRunError = null
) : ISuiteAttemptHost
{
    public BuiltInTarget Target => target;

    public CancellationToken InterruptSignal { get; init; }

    public IReadOnlyDictionary<string, object?> Services { get; } = new Dictionary<string, object?>();

    public WorkerFixturePool WorkerFixtures => workerFixtures;

    /// <summary>Opens the short attempt on the run's engine (.NET-only: the runner supplies it); null for a run whose engine isolates each attempt.</summary>
    public Func<CancellationToken, Task<ISuiteAttemptSession>>? Open { get; init; }

    public Task<ISuiteAttemptSession> OpenAsync(ISuiteAttemptSession? shared, CancellationToken cancellationToken) =>
        shared is not null ? Task.FromResult(shared)
        : Open is { } open ? open(cancellationToken)
        : throw new ConfigurationException(
            "UNSUPPORTED_CAPABILITY",
            $"engine {target.Engine?.Name ?? "none"} keeps its state across attempts, and the in-memory run does not open a short attempt on it for suite hooks yet"
        );

    public void RunError(string phase, Exception error) => onRunError?.Invoke(phase, error);
}
