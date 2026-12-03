// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// The scopes a run has entered, in order (upstream's <c>RealmManager</c>, <c>run/realm.ts</c>, for the one worker of an in-memory run: a scope is its realm's suite instance).
/// A suite hook runs with the worker fixtures it names, on the attempt <see cref="SuiteAttempt"/> gives it (<c>openSuiteHooks</c>).
/// </summary>
internal sealed class RealmManager(
    WorkerFixturePool workers,
    BuiltInTarget target,
    TimeSpan? timeout = null,
    TimeSpan? cleanupTimeout = null,
    ISuiteAttemptHost? host = null,
    string file = "",
    Func<string, string>? redact = null,
    List<E2E.Reports.ReportError>? runErrors = null
)
{
    private readonly SuiteAttemptContext _suiteAttempts = new(
        host ?? new InMemorySuiteAttemptHost(target, workers),
        cleanupTimeout ?? E2EDefaults.CleanupTimeout
    );

    private readonly TimeSpan _timeout = timeout ?? E2EDefaults.TestTimeout;
    private readonly TimeSpan _cleanupTimeout = cleanupTimeout ?? E2EDefaults.CleanupTimeout;

    private readonly List<InMemoryScope> _entered = [];

    /// <summary>The failure of the <c>beforeAll</c> of each scope whose hooks failed: a test that follows it in the scope is left out with it (upstream's <c>entered.failed</c>).</summary>
    private readonly Dictionary<InMemoryScope, Exception> _failed = [];

    /// <summary>The suite hook failures of the run, which no test result carries (upstream's <c>runErrors</c>).</summary>
    public List<E2E.Reports.ReportError> RunErrors { get; } = runErrors ?? [];

    /// <summary>Enters, outermost first, each of <paramref name="scopes"/> not entered yet and runs its <c>beforeAll</c> hooks (upstream's <c>enterScopes</c>). Returns the failure of the first hook that failed, or null.</summary>
    public async Task<Exception?> EnterScopesAsync(
        IReadOnlyList<InMemoryScope> scopes,
        CancellationToken cancellationToken
    )
    {
        var hooks = new SuiteAttempt(_suiteAttempts);
        try
        {
            foreach (var scope in scopes)
            {
                if (_entered.Contains(scope))
                {
                    if (_failed.TryGetValue(scope, out var earlier))
                    {
                        return earlier;
                    }

                    continue;
                }

                // The scope counts as entered once its first hook started: its afterAll runs even when a hook fails.
                _entered.Add(scope);
                foreach (var hook in scope.BeforeAll)
                {
                    try
                    {
                        await hooks.RunAsync(hook, _timeout, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                        when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                    {
                        _failed[scope] = ex;
                        RunErrors.Add(HookFailed(scope, E2E.Reports.ErrorPhase.BeforeAll, ex));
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

    /// <summary>Leaves each entered scope no test of <paramref name="remaining"/> sits in, so a scope's <c>afterAll</c> runs as soon as its last test is done (upstream's <c>leaveFinished</c>). Returns the failures of the hooks that failed.</summary>
    public Task<IReadOnlyList<Exception>> LeaveFinishedAsync(IEnumerable<InMemoryTest> remaining) =>
        LeaveScopesAsync(remaining.SelectMany(test => test.Scopes).ToList());

    /// <summary>Leaves every entered scope, innermost first: the suite instance is discarded (upstream's <c>leave</c>). Returns the failures of the hooks that failed.</summary>
    public Task<IReadOnlyList<Exception>> LeaveAsync() => LeaveScopesAsync([]);

    private async Task<IReadOnlyList<Exception>> LeaveScopesAsync(IReadOnlyList<InMemoryScope> keep)
    {
        var failures = new List<Exception>();
        var hooks = new SuiteAttempt(_suiteAttempts);
        try
        {
            foreach (var scope in Enumerable.Reverse(_entered.ToList()).Where(scope => !keep.Contains(scope)))
            {
                _entered.Remove(scope);
                _failed.Remove(scope);
                foreach (var hook in Enumerable.Reverse(scope.AfterAll))
                {
                    try
                    {
                        await hooks.RunAsync(hook, _cleanupTimeout, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(ex);
                        RunErrors.Add(HookFailed(scope, E2E.Reports.ErrorPhase.AfterAll, ex));
                    }
                }
            }
        }
        finally
        {
            await hooks.CloseAsync().ConfigureAwait(false);
        }

        return failures;
    }

    /// <summary>A suite hook failure as a run error (upstream's <c>hookFailed</c>); the run's file and target name the scope, as results do.</summary>
    private E2E.Reports.ReportError HookFailed(InMemoryScope scope, E2E.Reports.ErrorPhase phase, Exception cause)
    {
        var name = phase == E2E.Reports.ErrorPhase.BeforeAll ? "beforeAll" : "afterAll";
        return new E2E.Reports.ReportError
        {
            Category = E2E.Reports.ErrorCategory.Test,
            Code = "HOOK_FAILED",
            Message = (redact ?? (text => text))($"{name} failed: {ErrorSerializer.Classify(cause).Message}"),
            Phase = phase,
            ScopeId = scope.Title is { Length: > 0 } title ? title : "file",
            Scope = new E2E.Reports.HookScope
            {
                File = file,
                TargetId = target.Name,
                TitlePath = scope.Title is { Length: > 0 } path ? [path] : [],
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
        Action? onTimeout = null
    ) =>
        RunHookAsync(
            label,
            run,
            async (work, expired) =>
            {
                var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await using var registration = timedOut.Register(() => cancelled.TrySetResult()).ConfigureAwait(false);
                if (await Task.WhenAny(work, cancelled.Task).ConfigureAwait(false) != work)
                {
                    throw expired();
                }

                // A step cut by this very timeout (its failure at the deadline lost to it) ends the work too: the timeout came first, as upstream's
                // timeOutIfDue rejects the race before the step's own failure surfaces, so the timeout is the hook's error.
                if (work.IsFaulted || work.IsCanceled)
                {
                    if (timedOut.IsCancellationRequested)
                    {
                        _ = work.Exception;
                        throw expired();
                    }
                }

                await work.ConfigureAwait(false);
            },
            onTimeout
        );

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
            throw;
        }

        if (polls.Close() is { } notAwaited)
        {
            throw notAwaited;
        }
    }
}
