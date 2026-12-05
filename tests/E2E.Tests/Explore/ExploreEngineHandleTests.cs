// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Agent;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>
/// .NET-only (#2341): <see cref="Explorer.ExploreAsync"/> on a target that declares an <see cref="EngineHandle"/>. Upstream's targets always
/// hold a handle, so every upstream explore test runs one; the port's explore tests hand an <see cref="IEngine"/> over
/// <see cref="ExploreOptions.Engine"/>, and this one checks that a handle target is driven as it is.
/// </summary>
public sealed class ExploreEngineHandleTests
{
    [Fact]
    public async Task Explores_a_target_that_declares_an_engine_handle()
    {
        var model = new ExploreModel(
            _ => ExploreModel.Step("Counter", "Tap Increment once and check the counter"),
            call =>
                call.Turn switch
                {
                    1 => ModelResponses.Tap("button", "Increment"),
                    _ => ExploreModel.Done("passed", "Counter went to 1"),
                }
        );
        var root = TempRoot();
        var config = ExploreHarness
            .Config(root, "\"actionTimeout\": 10000")
            .WithTarget("web", EngineHandleAdapter.ToHandle(ExploreHarness.Engine()));
        var options = new ExploreOptions
        {
            Cwd = root,
            RawConfig = config,
            Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model.Model } },
            Goal = "Explore the home page",
            MaxSteps = 2,
            Timeout = TimeSpan.FromMinutes(3),
            Notice = _ => { },
        };
        var outcome = await Explorer.ExploreAsync(options);
        Assert.Null(outcome.Error);
        Assert.Equal(RunStatus.Passed, outcome.Status);
    }
}
