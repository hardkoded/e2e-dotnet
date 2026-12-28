// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScriptedScreen;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>
/// .NET-only (#2341): <see cref="Explorer.ExploreAsync"/> on a target that declares an <see cref="EngineHandle"/>. Upstream's targets always
/// hold a handle, so every upstream explore test runs one; the port's explore tests hand an <see cref="IEngine"/> over
/// <see cref="ExploreOptions.Engine"/>, and this one checks that a handle target is driven as it is.
/// </summary>
[Collection(ExploreCollection.Name)]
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
        using var scene = new ScriptedScene(_ =>
        {
            var counter = new ScriptedNode
            {
                Id = "counter",
                Role = "status",
                Name = "Counter",
                Text = "0",
            };
            return
            [
                new ScriptedNode
                {
                    Id = "increment",
                    Role = "button",
                    Name = "Increment",
                    On = (_, _) => counter.Text = "1",
                },
                counter,
            ];
        });
        var root = TempRoot();
        var config = ExploreHarness
            .Config(root, "\"actionTimeout\": 10000")
            .WithTarget("web", new ScriptedEngine(scene).Engine);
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
        Assert.Contains(scene.Performs, perform => perform.Id == "increment" && perform.Action is LocatorAction.Tap);
        Assert.True(scene.Observations > 0);
    }

    // .NET-only: a config target declares no engine, so the port builds its web engine, which must be started with the app's URL.
    [Fact]
    public async Task Opens_the_app_of_a_target_that_declares_no_engine_on_the_web_engine_it_builds()
    {
        using var site = await TinySite.StartAsync("<!doctype html><button>Increment</button>");
        var model = new ExploreModel(
            _ => ExploreModel.Step("Counter", "Look at the home page"),
            _ => ExploreModel.Done("passed", "The button is there")
        );
        var root = TempRoot();
        var options = new ExploreOptions
        {
            Cwd = root,
            RawConfig = E2EConfig.Parse(
                "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                    + site.Url
                    + "\" } }] }",
                root
            ),
            Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model.Model } },
            Goal = "Explore the home page",
            MaxSteps = 1,
            Timeout = TimeSpan.FromMinutes(3),
            Notice = _ => { },
        };
        var outcome = await Explorer.ExploreAsync(options);
        Assert.Null(outcome.Error);
        Assert.Contains("Increment", Everything(model.LoopCalls), StringComparison.Ordinal);
    }
}
