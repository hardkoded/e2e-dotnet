// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What a test framework package gives <c>e2e mcp</c> so <c>open_session</c> can run one test of the project's test assembly in the
/// session (.NET-only: upstream runs the test itself, with its own runner). The tool finds the implementation in a package the test
/// assembly references, so the tool names no test framework. <see cref="SessionHandover"/> is how the test's fixture hands over its session.
/// </summary>
internal interface ISessionTestRunner
{
    /// <summary>
    /// The tests that <paramref name="name"/> selects in <paramref name="tests"/>, without running any: none for a name that selects nothing,
    /// several for a class or a parameterized method. Upstream's <c>selectStandaloneTest</c> collects the same way.
    /// </summary>
    IReadOnlyList<SessionTestInfo> Select(Assembly tests, string name);

    /// <summary>Every test in <paramref name="tests"/>, without running any, each with its method (upstream collects the test files for <c>file:line</c>).</summary>
    IReadOnlyList<SessionTestInfo> List(Assembly tests);

    /// <summary>
    /// Runs the test named <paramref name="name"/> in <paramref name="tests"/>; null when no test has that name. <paramref name="host"/> is the
    /// config the host loaded: the test runs on its agent model and its replay cache, not on the fixture's own (see <see cref="SessionHandover.HostConfig"/>).
    /// <paramref name="hostTarget"/> is the target as the host started its app: the test runs against that app and starts none of its own (see <see cref="SessionHandover.HostTarget"/>).
    /// </summary>
    Task<SessionTestOutcome?> RunAsync(
        Assembly tests,
        string name,
        CancellationToken cancellationToken,
        E2EConfig? host = null,
        TargetConfig? hostTarget = null,
        ServiceValues? services = null
    );
}

/// <summary>A test <see cref="ISessionTestRunner.Select"/> found: its full name, why a session cannot run it alone (null when it can), and its method.</summary>
internal sealed record SessionTestInfo(string FullName, string? Unsupported, MethodInfo? Method = null);

/// <summary>
/// The phases a standalone run moves through before its teardown (upstream's <c>RunPhase</c>, <c>run/standalone-test.ts</c>); <see cref="AfterEach"/>
/// is .NET-only, for a test whose app-error verdict landed only in its teardown, which the handoff carries to the host.
/// </summary>
internal enum RunPhase
{
    BeforeAll,
    BeforeEach,
    Body,
    AfterEach,
}

/// <summary>
/// A test run for a session: its live session and engine, the test's name, and its failure, null when it passed (upstream's
/// <c>StandaloneTestOutcome</c>). <see cref="Phase"/> is where the failure landed. A test whose <c>beforeAll</c> failed never started a session:
/// <see cref="Session"/>, <see cref="Engine"/>, and <see cref="Handle"/> are null, and the host opens a fresh one. Exactly one of
/// <see cref="Engine"/>, <see cref="Handle"/> and <see cref="Definition"/> is set when a session was handed over: the engine the fixture built, or the handle it built
/// instead (.NET-only seam: upstream's test runs on the host's engine, so its outcome names no engine). <see cref="Secondary"/> are the failures
/// that landed after the first, such as another promise the test left rejected. <see cref="Run"/> is the run the host ends at
/// <c>close_session</c>, null when the test had no session. <see cref="ExpectedFailure"/> is the reason the test is marked as expected to fail
/// (upstream's <c>fail</c> option or <c>test.fail</c>), null when it is not; the marker is an NUnit property, so the verdict of the run itself is
/// not inverted (see COMPATIBILITY.md).
/// </summary>
internal sealed record SessionTestOutcome(
    string TestName,
    E2ESession? Session,
    IEngine? Engine,
    Exception? Failure,
    RunPhase Phase = RunPhase.Body,
    IReadOnlyList<Exception>? Secondary = null,
    LiveRun? Run = null,
    string? ExpectedFailure = null,
    EngineHandle? Handle = null,
    Engine<object>? Definition = null,
    DeferredTeardown? Teardown = null
) : IAsyncDisposable
{
    /// <summary>Closes what the test left: ends its run, then disposes its session. A host that reports the close's failures does both itself.</summary>
    [SlopwatchSuppress("SW003", "A host disposing without a close has nowhere to report the deferred teardown failure")]
    public async ValueTask DisposeAsync()
    {
        if (Teardown is { } teardown)
        {
            try
            {
                _ = await teardown.RunAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The host owner is disposing without a close to report to; the teardown still ran.
            catch (Exception)
#pragma warning restore CA1031
            { }
        }

        Run?.End();
        if (Session is { } session)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The teardown a test leaves for its host to run at close (.NET-only: upstream's standalone test runs <c>afterEach</c> and the fixture
/// teardowns at <c>close_session</c>). Runs once, however often asked.
/// </summary>
internal sealed class DeferredTeardown(Func<Task<IReadOnlyList<Exception>>> run)
{
    private readonly Lock _gate = new();
    private Task<IReadOnlyList<Exception>>? _running;

    public Task<IReadOnlyList<Exception>> RunAsync()
    {
        lock (_gate)
        {
            return _running ??= run();
        }
    }
}

/// <summary>
/// A cleanup failure that carries the phase of the hook it came from (.NET-only: upstream's serialized teardown errors keep the phase
/// <c>afterEach</c>, which <c>close_session</c> prints as <c>Cleanup (afterEach)</c>).
/// </summary>
internal sealed class TeardownFailure : E2EException
{
    public TeardownFailure(Exception cause, string? phase)
        : base(ErrorSerializer.Classify(cause).Code, cause.Message, cause)
    {
        Phase = phase;
    }

    public string? Phase { get; }
}

/// <summary>
/// A run whose turn ended and whose session is still open (upstream's <c>liveRuns</c> entries): a promise its test left can still reject.
/// What lands is kept until <see cref="End"/>, which the host calls when it closes the session.
/// </summary>
internal sealed class LiveRun(string test)
{
    private readonly List<Exception> _late = [];
    private int _ended;

    public string Test { get; } = test;

    /// <summary>Upstream's <c>late</c>: a promise the test left rejected after its turn ended.</summary>
    public void Late(Exception cause)
    {
        lock (_late)
        {
            _late.Add(cause);
        }
    }

    /// <summary>
    /// Ends the run at its session's close: what the test left rejected lands now, and is returned as the failures the close reports. A promise
    /// that rejects after this is the operator's warning.
    /// </summary>
    public IReadOnlyList<Exception> End()
    {
        // Once: a close after a dispose finds the failures told and the look already under way.
        if (Interlocked.Exchange(ref _ended, 1) == 1)
        {
            return [];
        }

        StrayRejections.Collect();
        StrayRejections.Remove(this);
        lock (_late)
        {
            return
            [
                .. _late.Select(cause =>
                    (Exception)
                        new TestException(
                            "UNHANDLED_REJECTION",
                            "a promise rejected after the test's body ended, most likely left by \""
                                + Test
                                + "\": "
                                + cause.Message,
                            cause
                        )
                ),
            ];
        }
    }
}

/// <summary>
/// Where a promise nobody observed goes once a session has run a test (upstream's <c>claimStrayRejection</c>, <c>run/standalone-test.ts</c>; a .NET
/// task that faults unobserved is reported when it is collected, so <see cref="Collect"/> forces the collection where upstream's event loop reports at
/// once): test code taking its turn fails with it; between turns the newest run still open reports it at its close; once every such session closed, the
/// operator is warned.
/// </summary>
internal static class StrayRejections
{
    private static readonly Lock Gate = new();
    private static readonly List<LiveRun> LiveRuns = [];
    private static readonly List<(
        string Test,
        string Id,
        Action<Exception> Take,
        Action<string, Exception>? Between
    )> Attempts = [];

    /// <summary>The attempts that ended, by id, with the run error handler of the run they belonged to.</summary>
    private static readonly Dictionary<string, (string Test, Action<string, Exception>? Between)> Finished = [];

    /// <summary>The run error handler of the run whose flow this is; an attempt takes it when it starts.</summary>
    private static readonly AsyncLocal<Action<string, Exception>?> RunBetween = new();

    /// <summary>How many exceptions each attempt's flow threw while it was in flight: an attempt that threw none left no faulted task, so no collection is worth forcing for it.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Thrown = new();

    /// <summary>The attempt whose flow threw each exception (.NET-only: a Node rejection is charged to the attempt in flight of a worker that runs one test, a .NET task cannot say which test made it).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Exception, Origin> Origins = new();

    /// <summary>The last test of each run that finished, for what lands from a flow that is no attempt's (a suite hook) between its attempts.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        Action<string, Exception>,
        string
    > LastOfRun = new();

    private sealed record Origin(string? Id, Action<string, Exception>? Between);

    private static Action<Exception>? _inTurn;
    private static Action<Exception>? _process;
    private static string? _lastTest;
    private static bool _installed;
    private static int _looking;

    /// <summary>How often, and how many times, a closed session's tasks are looked at again.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(500);

    private const int LooksAfterClose = 8;

    /// <summary>Tells the operator of a rejection that landed once every session closed; stderr by default.</summary>
    public static Action<string> Warn { get; set; } =
        message => E2E.OutputCapture.Error.WriteLine("e2e: [warning] " + message);

    /// <summary>Starts taking the tasks the process left faulted. Once; before any session ran a test, they are the process's own.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (_installed)
            {
                return;
            }

            _installed = true;
        }

        // Before the handler below can warn from the finalizer thread.
        ConsoleLocks.KeepErrorWriter();
        AppDomain.CurrentDomain.FirstChanceException += (_, args) =>
        {
            var id = E2E.Attempts.CurrentAttempt()?.AttemptId;
            if (id is not null)
            {
                // Only an attempt that registered has an entry, so a standalone session never leaves one behind, and a late callback cannot bring back one that was removed.
                while (Thrown.TryGetValue(id, out var count) && !Thrown.TryUpdate(id, count + 1, count)) { }
            }

            var run = RunBetween.Value;
            if (id is not null || run is not null)
            {
                var origin = new Origin(id, run);
                Origins.TryAdd(args.Exception, origin);

                // A task reports its fault as the exceptions inside the aggregate it threw, so those carry the origin too.
                if (args.Exception is AggregateException aggregate)
                {
                    foreach (var inner in aggregate.Flatten().InnerExceptions)
                    {
                        Origins.TryAdd(inner, origin);
                    }
                }
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            var cause = args.Exception.Flatten().InnerExceptions is [var only] ? only : args.Exception;
            if (Claim(cause))
            {
                args.SetObserved();
            }
        };
    }

    /// <summary>
    /// Charges what lands while the attempt of <paramref name="test"/> is in flight to <paramref name="take"/> (upstream's <c>strayFailure</c>, <c>run/execute.ts</c>).
    /// The attempt that took it is the one whose async flow threw the exception (<see cref="Origins"/>), so tests running in parallel never take each other's. Dispose to end the attempt, which then
    /// names the last test that finished.
    /// </summary>
    public static IDisposable Attempt(string test, string id, Action<Exception> take)
    {
        ArgumentNullException.ThrowIfNull(take);
        Install();
        Thrown[id] = 0;
        var entry = (test, id, take, RunBetween.Value);
        lock (Gate)
        {
            Attempts.Add(entry);
        }

        return new Ended(() =>
        {
            lock (Gate)
            {
                Attempts.Remove(entry);
                Thrown.TryRemove(id, out _);
                // Only an attempt of a run with a handler is remembered (the run releases it when it ends); an adapter's attempt has nobody to report to.
                if (entry.Value is { } run)
                {
                    Finished[id] = (test, run);
                    LastOfRun.AddOrUpdate(run, test);
                }
                _lastTest = test;
            }
        });
    }

    /// <summary>
    /// Sends what lands between attempts, with the name of the test that left it, to <paramref name="take"/>, for the attempts started in the flow
    /// that called this, until the returned scope is disposed (upstream's run error <c>UNHANDLED_REJECTION</c>, naming the last test that finished).
    /// Call it from a method that is not async, so the flows that follow inherit it.
    /// </summary>
    public static IDisposable OnBetween(Action<string, Exception> take)
    {
        ArgumentNullException.ThrowIfNull(take);
        RunBetween.Value = take;
        return new Ended(() =>
        {
            // The run is over: what it remembers of its attempts goes with it.
            lock (Gate)
            {
                // The handler is closed: a rejection that lands later has nobody to report to, so it is the operator's warning.
                LastOfRun.Remove(take);
                foreach (
                    var id in Finished
                        .Where(each => ReferenceEquals(each.Value.Between, take))
                        .Select(each => each.Key)
                        .ToList()
                )
                {
                    Finished.Remove(id);
                }
            }
        });
    }

    /// <summary>
    /// Sends what no turn, run, or attempt takes to <paramref name="take"/> instead of warning, until the returned scope is disposed
    /// (upstream's <c>process.on('unhandledRejection')</c> of <c>run/uncaught.ts</c>, which the runner holds while it catches uncaught errors).
    /// </summary>
    public static IDisposable OnProcess(Action<Exception> take)
    {
        ArgumentNullException.ThrowIfNull(take);
        Install();
        lock (Gate)
        {
            _process += take;
        }

        return new Ended(() =>
        {
            lock (Gate)
            {
                _process -= take;
            }
        });
    }

    // The exception itself, else the first of the exceptions a task wrapped (a task with several faults reports an aggregate of its own).
    private static Origin? OriginOf(Exception cause)
    {
        if (Origins.TryGetValue(cause, out var origin))
        {
            return origin;
        }

        if (cause is AggregateException aggregate)
        {
            foreach (var inner in aggregate.Flatten().InnerExceptions)
            {
                if (Origins.TryGetValue(inner, out origin))
                {
                    return origin;
                }
            }
        }

        return null;
    }

    /// <summary>Takes a rejection nobody handled; false before any session ran a test.</summary>
    public static bool Claim(Exception cause)
    {
        ArgumentNullException.ThrowIfNull(cause);
        Action<Exception>? inTurn;
        Action<Exception>? process;
        Action<Exception>? attempt;
        (string Test, Action<string, Exception>? Between) finished = default;
        LiveRun? newest;
        string? last;
        var ownFlow = false;
        lock (Gate)
        {
            inTurn = _inTurn;
            process = _process;
            // Charged to the attempt whose flow threw it; a rejection nobody's flow threw is no attempt's.
            attempt = null;
            if (OriginOf(cause) is { } origin)
            {
                ownFlow = origin.Id is not null;
                attempt = origin.Id is null ? null : Attempts.FindLast(each => each.Id == origin.Id).Take;
                if (attempt is null && origin.Id is not null)
                {
                    Finished.TryGetValue(origin.Id, out finished);

                    // It names the last test the run finished by now, not the one its task was made in.
                    if (finished.Between is { } owner && LastOfRun.TryGetValue(owner, out var latest))
                    {
                        finished = (latest, owner);
                    }
                }

                if (
                    attempt is null
                    && finished.Between is null
                    && origin.Between is { } run
                    && LastOfRun.TryGetValue(run, out var lastOfRun)
                )
                {
                    finished = (lastOfRun, run);
                }
            }

            newest = LiveRuns.Count > 0 ? LiveRuns[^1] : null;
            last = _lastTest;
        }

        // What an abandoned step or poll rejects with once it is cancelled is not a stray (upstream's isAbandonedRejection); before any test ran it is the process's.
        if (AbandonedWork.IsRejection(cause))
        {
            return inTurn is not null
                || attempt is not null
                || newest is not null
                || finished.Between is not null
                || process is not null
                || last is not null;
        }

        if (inTurn is not null)
        {
            inTurn(cause);
            return true;
        }

        // The run of a kept-open session reports at its close, as it did before attempts were charged.
        if (newest is not null)
        {
            newest.Late(cause);
            return true;
        }

        if (attempt is not null)
        {
            attempt(cause);
            return true;
        }

        // A rejection an ended attempt's flow threw is a run error of the run it belonged to, naming that test (upstream's `lastAttemptTestId`).
        if (finished.Between is { } between)
        {
            between(finished.Test!, cause);
            return true;
        }

        // What an attempt's own flow left is that attempt's and not the process's (upstream's runner ignores what lands while its worker is alive).
        if (process is not null)
        {
            if (ownFlow)
            {
                Warn("a promise rejected during the run: " + ErrorRedaction.Redact(cause.Message));
            }
            else
            {
                process(cause);
            }

            return true;
        }

        if (last is null)
        {
            return false;
        }

        Warn(
            "a promise rejected after its session closed, most likely left by test \"" + last + "\": " + cause.Message
        );
        return true;
    }

    /// <summary>Sends what lands while test code takes its turn to <paramref name="take"/>; dispose to end the turn.</summary>
    public static IDisposable Turn(Action<Exception> take)
    {
        lock (Gate)
        {
            _inTurn = take;
        }

        return new Ended(() =>
        {
            lock (Gate)
            {
                _inTurn = null;
            }
        });
    }

    /// <summary>The run of <paramref name="test"/> whose turn ended and whose session stays open.</summary>
    public static LiveRun Keep(string test)
    {
        var run = new LiveRun(test);
        lock (Gate)
        {
            LiveRuns.Add(run);
        }

        return run;
    }

    internal static void Remove(LiveRun run)
    {
        lock (Gate)
        {
            LiveRuns.Remove(run);
            _lastTest = run.Test;
        }

        // What the test left for after the close is reported when its task is collected: look again for a few seconds after, one loop at a time.
        if (Interlocked.Exchange(ref _looking, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                for (var look = 0; look < LooksAfterClose; look++)
                {
                    await Task.Delay(LookEvery).ConfigureAwait(false);
                    Collect();
                }
            }
            finally
            {
                Volatile.Write(ref _looking, 0);
            }
        });
    }

    /// <summary>
    /// Collects the garbage for the attempt <paramref name="attemptId"/> when its flow threw anything, so a task it left faulted reports now; an attempt
    /// that threw nothing has none, and a forced collection per test would slow a large suite down.
    /// </summary>
    public static void CollectFor(string attemptId)
    {
        if (Thrown.TryGetValue(attemptId, out var count) && count > 0)
        {
            Collect();
        }
    }

    /// <summary>Collects the garbage so the tasks nobody observed report their failure now.</summary>
    public static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private sealed class Ended(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}

/// <summary>
/// The one test a host asked to keep open (.NET-only). A fixture offers its session at teardown; when its test is the requested one, the
/// host owns the session from then on and the fixture does not complete or dispose it. One test runs at a time per process: a request
/// waits for its turn (<see cref="TakeTurnAsync{T}"/>), as upstream's test runs take turns in <c>standalone-test.ts</c>.
/// </summary>
internal static class SessionHandover
{
    private static readonly Lock Gate = new();
    private static Request? _current;

    /// <summary>The last turn queued; the next turn starts once it has settled. Guarded by <see cref="Gate"/>.</summary>
    private static Task _tail = Task.CompletedTask;

    /// <summary>
    /// Runs <paramref name="work"/> once every turn queued before it has settled, so one test runs at a time per process (upstream's
    /// <c>takeTurn</c>). A caller that cancels while it waits gets the cancel at once, and its work then never starts: a test whose open was
    /// cancelled while it waited for its turn runs none of its code. The turn holds until <paramref name="work"/> has ended, whatever the
    /// caller does, so a test still running never overlaps the next one.
    /// </summary>
    public static Task<T> TakeTurnAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        Task<T> turn;
        lock (Gate)
        {
            turn = _tail
                .ContinueWith(
                    _ => Turn(work, cancellationToken),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .Unwrap();
            // The queue goes on past a turn that failed or was cancelled, and observes its failure so none is left unobserved.
            _tail = turn.ContinueWith(
                static finished =>
                {
                    _ = finished.Exception;
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
        }

        return turn.WaitAsync(cancellationToken);
    }

    /// <summary>Completes once every turn queued so far has settled, so a test's assembly can be unloaded after the test has stopped running.</summary>
    public static Task Drained
    {
        get
        {
            lock (Gate)
            {
                return _tail;
            }
        }
    }

    private static Task<T> Turn<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        // A caller cancelled while it waited for its turn: none of its code runs.
        cancellationToken.ThrowIfCancellationRequested();
        return work();
    }

    /// <summary>Whether a host is running one test for its session; the test filters leave such a run alone, as upstream's open-session path never applies <c>changedSince</c>.</summary>
    public static bool IsActive
    {
        get
        {
            lock (Gate)
            {
                return _current is not null;
            }
        }
    }

    /// <summary>
    /// The config the host loaded for the test it runs, or null when no host asked or the host gave none. The test's fixture takes its agent
    /// model, judge, named agents, and replay cache from it, so a host decides them without the fixture's own config (.NET-only: upstream runs the
    /// test in the host's process with the host's resolved config).
    /// </summary>
    public static E2EConfig? HostConfig
    {
        get
        {
            if (Bound.Value is { } bound)
            {
                return bound.Host;
            }

            lock (Gate)
            {
                return _current?.Host;
            }
        }
    }

    /// <summary>
    /// The target as the host started its services, with a served app's URL, or null when no host asked. The test's
    /// fixture runs against that app and starts none of its own (.NET-only: upstream runs the test in the host's process, on the app the host started).
    /// </summary>
    public static TargetConfig? HostTarget
    {
        get
        {
            if (Bound.Value is { } bound)
            {
                return bound.HostApp;
            }

            lock (Gate)
            {
                return _current?.HostApp;
            }
        }
    }

    /// <summary>The service values the host acquired for the session open that runs the test, or null when no host asked.</summary>
    public static ServiceValues? HostServices
    {
        get
        {
            if (Bound.Value is { } bound)
            {
                return bound.Services;
            }

            lock (Gate)
            {
                return _current?.Services;
            }
        }
    }

    /// <summary>
    /// Restores the host binding a deferred teardown reads after its test's session turn ended (<c>BaseUrl</c>, the hosted config and services),
    /// as if the test's turn were still active (.NET-only). Null values leave the binding unset.
    /// </summary>
    internal static IDisposable BindHost(E2EConfig? host, TargetConfig? hostApp, ServiceValues? services)
    {
        var previous = Bound.Value;
        Bound.Value = new HostBinding(host, hostApp, services);
        return new HostBindingScope(() => Bound.Value = previous);
    }

    private static readonly AsyncLocal<HostBinding?> Bound = new();

    private sealed record HostBinding(E2EConfig? Host, TargetConfig? HostApp, ServiceValues? Services);

    private sealed class HostBindingScope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    /// <summary>
    /// Asks for the session of the test named <paramref name="testName"/>. Dispose the request to withdraw it. Called within a turn
    /// (<see cref="TakeTurnAsync{T}"/>), so a second request while one is open is a bug, not a wait.
    /// </summary>
    public static Request Begin(
        string testName,
        E2EConfig? host = null,
        TargetConfig? hostTarget = null,
        ServiceValues? hostServices = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(testName);
        StrayRejections.Install();
        lock (Gate)
        {
            if (_current is not null)
            {
                throw new InvalidOperationException("another test is already being run for a session");
            }

            return _current = new Request(testName, host, hostTarget, hostServices);
        }
    }

    /// <summary>
    /// Offers the session of <paramref name="testName"/>, with the engine or the handle the fixture built for it (exactly one set); true when a
    /// request took it and the caller must leave it alone.
    /// </summary>
    public static bool TryOffer(
        string testName,
        E2ESession session,
        IEngine? engine,
        EngineHandle? handle,
        Exception? failure,
        RunPhase phase = RunPhase.Body,
        Engine<object>? definition = null,
        DeferredTeardown? teardown = null
    )
    {
        if (engine is null && handle is null && definition is null)
        {
            return false;
        }

        lock (Gate)
        {
            if (_current is not { } request || !string.Equals(request.TestName, testName, StringComparison.Ordinal))
            {
                return false;
            }

            // A second offer (a retried test) finds the first taken: it keeps no run of its own.
            if (request.Taken.Task.IsCompleted)
            {
                return false;
            }

            return request.Taken.TrySetResult(
                new SessionTestOutcome(
                    testName,
                    session,
                    engine,
                    failure,
                    phase,
                    null,
                    StrayRejections.Keep(testName),
                    Handle: handle,
                    Definition: definition,
                    Teardown: teardown
                )
            );
        }
    }

    internal sealed class Request(
        string testName,
        E2EConfig? host,
        TargetConfig? hostApp,
        ServiceValues? services = null
    ) : IDisposable
    {
        public string TestName { get; } = testName;

        /// <summary>The config the host loaded; see <see cref="SessionHandover.HostConfig"/>.</summary>
        public E2EConfig? Host { get; } = host;

        /// <summary>The target as the host started its app; see <see cref="SessionHandover.HostTarget"/>.</summary>
        public TargetConfig? HostApp { get; } = hostApp;

        /// <summary>The service values the host acquired for the session open; see <see cref="SessionHandover.HostServices"/>.</summary>
        public ServiceValues? Services { get; } = services;

        public TaskCompletionSource<SessionTestOutcome> Taken { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The outcome, or null when the test ended without offering a session.</summary>
        public SessionTestOutcome? Outcome => Taken.Task.IsCompletedSuccessfully ? Taken.Task.Result : null;

        public void Dispose()
        {
            lock (Gate)
            {
                if (ReferenceEquals(_current, this))
                {
                    _current = null;
                }
            }
        }
    }
}
