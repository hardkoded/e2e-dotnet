// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.TraceCacheReplay.TraceCacheFlows;

namespace E2E.Tests.TraceCacheReplay;

/// <summary>
/// Upstream's <c>describe('trace cache: a unique() value that looks like a token')</c> of <c>trace-cache-replay.test.ts</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class TraceCacheAUniqueValueThatLooksLikeATokenTests
{
    private static Flow NamedCompany(string value) =>
        new(
            "creates a company",
            _ => "/companies/new",
            async (session, run) =>
            {
                run.Value = value;
                await session.Agent.ActAsync(
                    "create and save a company named {name}",
                    new ActOptions { Params = new Dictionary<string, object?> { ["name"] = Values.Unique(value) } }
                );
                await Expect.That(session.Screen.GetByRole("heading", value)).ToBeVisibleAsync();
            },
            FlowByTitle("creates a company").Script,
            [2]
        );

    [Fact]
    public async Task Records_once_and_replays_another_such_value_under_strict_cache_without_a_model_call()
    {
        using var app = await FlowsApp.StartAsync();
        var directory = CoreTests.TempCache();

        var first = await RunAsync(app, directory, [NamedCompany("User-9f3a1c2e")], Variant.Record, new Counter());
        Assert.Equal(
            [],
            first.Where(flow => flow.Error is not null).Select(flow => flow.Title + ": " + flow.Error!.Message)
        );
        var entry = Assert.Single(EntriesFor(directory, "creates a company"));
        var check = Assert.Single(entry.Verify!);
        Assert.Equal(("heading", "{{param:/name}}", "visible"), (check.Role, check.Name, check.Check));

        var calls = new Counter();
        var strict = await RunAsync(
            app,
            directory,
            [NamedCompany("Acme-3f9a2b1c")],
            Variant.Record,
            calls,
            strict: true
        );
        Assert.Equal(
            [],
            strict.Where(flow => flow.Error is not null).Select(flow => flow.Title + ": " + flow.Error!.Message)
        );
        Assert.Equal(0, calls.Value);
        ExpectReplayed(Assert.Single(Assert.Single(strict).ActSteps), 2);
    }
}
