// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.FixturePool;

/// <summary>Upstream's <c>describe('when a later extend() overrides a worker fixture another one names')</c> of <c>describe('worker fixtures')</c>, <c>tests/unit/fixture-pool.test.ts</c>.</summary>
public sealed class WhenALaterExtendOverridesAWorkerFixtureAnotherOneNamesTests
{
    /// <summary>A worker fixture that logs its setup and hands over what it was built from.</summary>
    private static FixtureDefinition Derived(Log log, string name, string from, int layer = 0) =>
        Fixture(
            name,
            async (fixtures, use) =>
            {
                log.Add($"setup:{name}");
                await use(Obj((from, fixtures[from])));
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Layer: layer, Uses: [from])
        );

    /// <summary>Sets <paramref name="chain"/> up for a test naming <paramref name="names"/> on <paramref name="pool"/>, and returns what the body was handed.</summary>
    private static async Task<Dictionary<string, object?>> Body(
        WorkerFixturePool pool,
        IReadOnlyList<FixtureDefinition> chain,
        IReadOnlyList<string> names
    )
    {
        var bound = Attempt(chain, names, new AttemptOptions { Pool = pool, Target = ToyTarget() });
        await bound.SetUpAsync();
        return await bound.Body();
    }

    [Fact]
    public async Task Sets_the_fixture_up_again_for_the_overriding_chain_whichever_chain_runs_first_and_shares_it_within_each()
    {
        foreach (var adminFirst in new[] { false, true })
        {
            var log = new Log();
            var pool = new WorkerFixturePool(ToyTarget());
            FixtureDefinition[] baseChain =
            [
                Logged(log, "account", "customer", new FixtureOptions(Scope: FixtureScope.Worker)),
                Derived(log, "client", "account"),
            ];
            FixtureDefinition[] admin =
            [
                .. baseChain,
                Logged(log, "account", "admin", new FixtureOptions(Scope: FixtureScope.Worker, Layer: 1)),
            ];
            var runs = adminFirst ? new[] { admin, baseChain, admin, baseChain } : [baseChain, admin, baseChain, admin];
            foreach (var chain in runs)
            {
                var fixtures = await Body(pool, chain, ["account", "client"]);
                Assert.Equal(Obj(("account", fixtures["account"])), fixtures["client"]);
            }

            Assert.Equal(
                ["setup:account", "setup:account", "setup:client", "setup:client"],
                log.Lines.Order().ToList()
            );
        }
    }

    [Fact]
    public async Task Reaches_a_fixture_through_the_ones_in_between_and_sets_up_the_fixtures_both_chains_share_once()
    {
        var log = new Log();
        var pool = new WorkerFixturePool(ToyTarget());
        var worker = new FixtureOptions(Scope: FixtureScope.Worker);
        FixtureDefinition[] baseChain =
        [
            Logged(log, "region", "eu", worker),
            Logged(log, "account", "customer", worker),
            Derived(log, "link", "account"),
            Derived(log, "client", "link"),
        ];
        FixtureDefinition[] admin =
        [
            .. baseChain,
            Logged(log, "account", "admin", new FixtureOptions(Scope: FixtureScope.Worker, Layer: 1)),
        ];
        Assert.Equal(
            Obj(("link", Obj(("account", "customer")))),
            (await Body(pool, baseChain, ["client", "region"]))["client"]
        );
        Assert.Equal(
            Obj(("link", Obj(("account", "admin")))),
            (await Body(pool, admin, ["client", "region"]))["client"]
        );
        Assert.Equal(
            [
                "setup:region",
                "setup:account",
                "setup:link",
                "setup:client",
                "setup:account",
                "setup:link",
                "setup:client",
            ],
            log.Lines
        );
    }

    [Fact]
    public async Task Gives_an_override_that_hands_over_the_very_value_it_extends_instances_of_its_own()
    {
        var log = new Log();
        var pool = new WorkerFixturePool(ToyTarget());
        var shared = Obj(("id", "customer"));
        FixtureDefinition[] baseChain =
        [
            Logged(log, "account", shared, new FixtureOptions(Scope: FixtureScope.Worker)),
            Derived(log, "client", "account"),
        ];
        var passThrough = Fixture(
            "account",
            async (fixtures, use) => await use(fixtures["account"]),
            new FixtureOptions(Scope: FixtureScope.Worker, Layer: 1, Uses: ["account"])
        );
        var first = await Body(pool, baseChain, ["client"]);
        var second = await Body(pool, [.. baseChain, passThrough], ["client"]);
        Assert.Equal(first["client"], second["client"]);
        Assert.NotSame(first["client"], second["client"]);
        Assert.Equal(["setup:account", "setup:client", "setup:client"], log.Lines);
    }

    [Fact]
    public async Task Forgets_only_the_failing_chain_when_setup_throws_keeping_another_chains_instance_intact()
    {
        var log = new Log();
        var adminClientTries = 0;
        var pool = new WorkerFixturePool(ToyTarget());
        var client = Fixture(
            "client",
            async (fixtures, use) =>
            {
                log.Add($"setup:client:{fixtures["account"]}");
                if (Equals(fixtures["account"], "admin") && ++adminClientTries == 1)
                {
                    throw new InvalidOperationException("admin client not ready");
                }

                await use(Obj(("account", fixtures["account"])));
            },
            new FixtureOptions(Scope: FixtureScope.Worker, Uses: ["account"])
        );
        FixtureDefinition[] baseChain =
        [
            Logged(log, "account", "customer", new FixtureOptions(Scope: FixtureScope.Worker)),
            client,
        ];
        FixtureDefinition[] admin =
        [
            .. baseChain,
            Logged(log, "account", "admin", new FixtureOptions(Scope: FixtureScope.Worker, Layer: 1)),
        ];

        var customerFirst = await Body(pool, baseChain, ["client"]);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => Body(pool, admin, ["client"]));
        Assert.Contains("admin client not ready", failure.Message);
        var customerSecond = await Body(pool, baseChain, ["client"]);
        var adminRetry = await Body(pool, admin, ["client"]);

        Assert.Same(customerFirst["client"], customerSecond["client"]);
        Assert.Equal(Obj(("account", "admin")), adminRetry["client"]);
        Assert.Equal(
            [
                "setup:account",
                "setup:client:customer",
                "setup:account",
                "setup:client:admin",
                "setup:client:admin",
            ],
            log.Lines
        );
    }
}
