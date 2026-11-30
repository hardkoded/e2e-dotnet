// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Realm;

/// <summary>Upstream: packages/e2e/tests/unit/realm.test.ts, describe('RealmManager'). Partial: the port's in-memory run has no collected realms, so only the hook budgets are covered, and a failure is an exception, not a run error naming the file scope.</summary>
public sealed class RealmManagerTests
{
    [Fact]
    public async Task Partial_Times_out_suite_hooks_against_their_budgets()
    {
        var target = new BuiltInTarget("web", "web", new Dictionary<string, string>());
        var realms = new RealmManager(
            new WorkerFixturePool(target),
            target,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(20)
        );
        SuiteHook Sleeper(string kind) =>
            new()
            {
                Kind = kind,
                Fixtures = [],
                Names = [],
                Fn = _ => Task.Delay(500),
            };
        var scope = new InMemoryScope([Sleeper("beforeAll")], [Sleeper("afterAll")]);

        var failure = await realms.EnterScopesAsync([scope], CancellationToken.None);
        Assert.Contains("beforeAll hook timed out", failure?.Message);

        var failures = await realms.LeaveAsync();
        Assert.Contains("afterAll hook timed out", Assert.Single(failures).Message);
    }
}
