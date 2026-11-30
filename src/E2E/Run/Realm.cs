// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// The scopes a run has entered, in order (upstream's <c>RealmManager</c>, <c>run/realm.ts</c>, for the one worker of an in-memory run: a scope is its realm's suite instance).
/// A suite hook runs with the worker fixtures it names and no attempt (<c>planSuiteHook</c> and <c>bindFixtures</c>).
/// </summary>
internal sealed class RealmManager(
    WorkerFixturePool workers,
    BuiltInTarget target,
    TimeSpan? timeout = null,
    TimeSpan? cleanupTimeout = null
)
{
    private readonly TimeSpan _timeout = timeout ?? E2EDefaults.TestTimeout;
    private readonly TimeSpan _cleanupTimeout = cleanupTimeout ?? E2EDefaults.CleanupTimeout;

    private readonly List<InMemoryScope> _entered = [];

    /// <summary>Enters, outermost first, each of <paramref name="scopes"/> not entered yet and runs its <c>beforeAll</c> hooks (upstream's <c>enterScopes</c>). Returns the failure of the first hook that failed, or null.</summary>
    public async Task<Exception?> EnterScopesAsync(
        IReadOnlyList<InMemoryScope> scopes,
        CancellationToken cancellationToken
    )
    {
        foreach (var scope in scopes.Where(scope => !_entered.Contains(scope)))
        {
            // The scope counts as entered once its first hook started: its afterAll runs even when a hook fails.
            _entered.Add(scope);
            foreach (var hook in scope.BeforeAll)
            {
                try
                {
                    await RunHookAsync(hook, _timeout, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    return ex;
                }
            }
        }

        return null;
    }

    /// <summary>Leaves each entered scope no test of <paramref name="remaining"/> sits in, so a scope's <c>afterAll</c> runs as soon as its last test is done (upstream's <c>leaveFinished</c>). Returns the failures of the hooks that failed.</summary>
    public Task<IReadOnlyList<Exception>> LeaveFinishedAsync(IEnumerable<InMemoryTest> remaining) =>
        LeaveScopesAsync(remaining.SelectMany(test => test.Scopes).ToList());

    /// <summary>Leaves every entered scope, innermost first: the suite instance is discarded (upstream's <c>leave</c>). Returns the failures of the hooks that failed.</summary>
    public Task<IReadOnlyList<Exception>> LeaveAsync() => LeaveScopesAsync([]);

    private async Task<IReadOnlyList<Exception>> LeaveScopesAsync(IReadOnlyList<InMemoryScope> keep)
    {
        var failures = new List<Exception>();
        foreach (var scope in Enumerable.Reverse(_entered.ToList()).Where(scope => !keep.Contains(scope)))
        {
            _entered.Remove(scope);
            foreach (var hook in scope.AfterAll)
            {
                try
                {
                    await RunHookAsync(hook, _cleanupTimeout, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    failures.Add(ex);
                }
            }
        }

        return failures;
    }

    /// <summary>
    /// Runs one hook within its budget (upstream's <c>runHook</c>, <c>run/realm.ts</c>): one that overruns fails with <c>TEST_TIMEOUT</c> naming <paramref name="label"/>, and
    /// <paramref name="onTimeout"/> lets the caller cancel what it started. The hook owns the <c>expect.poll</c> calls it starts: one still running when it returns fails it
    /// with <c>STEP_NOT_AWAITED</c> and is cancelled, and one left by a hook that failed is cancelled beside that failure.
    /// </summary>
    internal static async Task RunHookAsync(string label, Func<Task> run, TimeSpan timeout, Action? onTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        var polls = new PollScope($"the {label}");
        var work = PollScopes.RunInPollScope(polls, () => Task.Run(run));
        try
        {
            await Time.WithTimeout(
                    Task.Run(async () =>
                    {
                        await work.ConfigureAwait(false);
                        return 0;
                    }),
                    timeout,
                    () =>
                    {
                        onTimeout?.Invoke();
                        return new TestException("TEST_TIMEOUT", $"{label} timed out");
                    }
                )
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

    private async Task RunHookAsync(SuiteHook hook, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var bound = FixturePool.BindFixtures(
            new BindOptions(
                FixturePlanner.PlanSuiteHook(target, hook),
                FixturePool.AttemptlessBuiltIns(
                    target,
                    new Dictionary<string, object?>(),
                    name => new ConfigurationException(
                        "UNSUPPORTED_CAPABILITY",
                        $"\"{name}\" is not available to a suite hook of this run"
                    )
                ),
                workers,
                cancellationToken
            )
        );
        try
        {
            // The budget covers the worker fixtures' setup too, as upstream's `within` runs `setUp` inside `runHook`.
            await RunHookAsync(
                    $"{hook.Kind} hook",
                    async () =>
                    {
                        await bound.SetUpAsync().ConfigureAwait(false);
                        await bound.CallAsync(hook).ConfigureAwait(false);
                    },
                    timeout
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // A suite hook sees worker fixtures only: the pool owns their teardown, and taking the (empty) list ends the binding.
            _ = bound.Teardowns();
        }
    }
}
