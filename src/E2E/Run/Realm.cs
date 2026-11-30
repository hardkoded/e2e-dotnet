// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// The scopes a run has entered, in order (upstream's <c>RealmManager</c>, <c>run/realm.ts</c>, for the one worker of an in-memory run: a scope is its realm's suite instance).
/// A suite hook runs with the worker fixtures it names and no attempt (<c>planSuiteHook</c> and <c>bindFixtures</c>).
/// </summary>
internal sealed class RealmManager(WorkerFixturePool workers, BuiltInTarget target)
{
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
                    await RunHookAsync(hook, cancellationToken).ConfigureAwait(false);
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
                    await RunHookAsync(hook, CancellationToken.None)
                        .WaitAsync(E2EDefaults.CleanupTimeout)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    failures.Add(ex);
                }
            }
        }

        return failures;
    }

    private async Task RunHookAsync(SuiteHook hook, CancellationToken cancellationToken)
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
            await bound.SetUpAsync().ConfigureAwait(false);
            await bound.CallAsync(hook).ConfigureAwait(false);
        }
        finally
        {
            // A suite hook sees worker fixtures only: the pool owns their teardown, and taking the (empty) list ends the binding.
            _ = bound.Teardowns();
        }
    }
}
