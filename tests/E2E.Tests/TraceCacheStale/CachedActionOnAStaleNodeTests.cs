// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;

namespace E2E.Tests.TraceCacheStale;

/// <summary>Upstream's <c>describe('cached action on a stale node')</c> of <c>tests/integration/trace-cache-stale.test.ts</c>.</summary>
public sealed class CachedActionOnAStaleNodeTests
{
    private static StepVerdict Moved() =>
        new(
            StepVerdictStatus.Passed,
            "moved",
            Verify:
            [
                new ReplayCheck
                {
                    Role = "status",
                    Name = "Result",
                    Check = "exact",
                    Expected = "Moved",
                },
            ]
        );

    private sealed class ScriptedNode
    {
        public required string Id { get; set; }

        public required string Role { get; init; }

        public required string Name { get; init; }

        public string? Text { get; set; }

        public string? TestId { get; set; }

        public string? Placeholder { get; set; }

        public SemanticNode ToSemantic() =>
            new(new NodeRef(Id, ""), Role: Role, Name: Name, Text: Text, TestId: TestId)
            {
                Attributes = Placeholder is null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : new Dictionary<string, string>(StringComparer.Ordinal) { ["placeholder"] = Placeholder },
            };
    }

    private static EngineHandle Engine(
        string[] actions,
        Func<IEnumerable<ScriptedNode>> scene,
        Action<NodeRef, LocatorAction> perform
    )
    {
        Observation Observe() =>
            new()
            {
                Route = "/",
                Roots = [.. scene().Select(node => node.ToSemantic())],
                Viewport = new TraceViewport(1280, 720),
            };

        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "fake",
                Observe = (context, options) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
                Locate = (expression, context) =>
                    Task.FromResult(E2E.LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden)),
                Perform = (reference, action, context) =>
                {
                    perform(reference, action);
                    return Task.CompletedTask;
                },
                Actions = actions,
                Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
            }
        );
    }

    private static string Target(NodeRef reference, LocatorAction action) =>
        action is LocatorAction.DragTo drag ? drag.Target.Id : reference.Id;

    private static EngineException Remounted() => new(EngineErrorCodes.NodeStale, "remounted", retryable: true);

    private static async Task<ReportStep> ActAsync(
        FixtureProject project,
        EngineHandle engine,
        TestExecutor executor,
        bool strictCache
    )
    {
        var outcome = await RunProject.RunExistingAsync(
            project,
            new RunProjectOptions
            {
                Tests = [new InMemoryTest("move", async session =>
                    {
                        await session.App.OpenAsync();
                        await session.Agent.ActAsync("move the card");
                        await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("Moved");
                    })],
                EngineHandle = engine,
                Config = """{ "cache": { "mode": "read-write" } }""",
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Executor = executor } },
                StrictCache = strictCache,
            }
        );
        var attempt = RunProject.ResultByTitle(outcome, "move").Attempts[0];
        return attempt.Steps.First(step => step.Api == "agent.act");
    }

    [Theory]
    [InlineData("tap")]
    [InlineData("scroll")]
    [InlineData("drag")]
    [InlineData("drag with reused destination id")]
    public async Task Keeps_the_test_ID_on_retry_for(string action)
    {
        var project = RunProject.CreateProject();
        var target = new ScriptedNode
        {
            Id = "original",
            Role = "button",
            Name = "Move",
            TestId = "primary",
        };
        var status = new ScriptedNode
        {
            Id = "status",
            Role = "status",
            Name = "Result",
            Text = "Ready",
        };
        var card = new ScriptedNode
        {
            Id = "card",
            Role = "button",
            Name = "Card",
        };
        List<string> attempts = [];
        List<List<string>> calls = [];
        string? remount = null;
        var engine = Engine(
            ["tap", "dragTo", "swipe"],
            () => [card, target, status],
            (reference, operation) =>
            {
                attempts.Add(Target(reference, operation));
                if (remount is not null && attempts.Count == 1)
                {
                    if (action != "drag with reused destination id")
                    {
                        target.Id = "replacement";
                    }

                    if (remount == "lose")
                    {
                        target.TestId = null;
                    }

                    throw Remounted();
                }

                status.Text = "Moved";
            }
        );
        var executor = new TestExecutor("move", async (context, _) =>
        {
            calls.Add([.. attempts]);
            if (remount is null)
            {
                await context.ObserveAsync();
                var to = new ExecutorTarget(target.Id);
                if (action == "tap")
                {
                    await context.Actions.TapAsync(to);
                }
                else if (action == "scroll")
                {
                    await context.Actions.ScrollAsync(to, ScrollDirection.Down);
                }
                else
                {
                    await context.Actions.DragAsync(new ExecutorTarget("card"), to);
                }
            }
            else
            {
                status.Text = "Moved";
            }

            return Moved();
        });
        Task<ReportStep> Run(string? change = null, bool strictCache = false)
        {
            remount = change;
            target.Id = "original";
            target.TestId = "primary";
            status.Text = "Ready";
            attempts.Clear();
            calls.Clear();
            return ActAsync(project, engine, executor, strictCache);
        }

        try
        {
            Assert.Equal(E2E.Reports.CacheWrite.Saved, (await Run()).Cache?.Write);
            Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, (await Run("keep", true)).Cache?.Mode);
            Assert.Equal(
                ["original", action == "drag with reused destination id" ? "original" : "replacement"],
                attempts
            );
            Assert.Empty(calls);

            var strict = await Run("lose", true);
            Assert.Equal(["original"], attempts);
            Assert.Equal("REPLAY_STALE", strict.Error?.Code);
            Assert.Empty(calls);

            var normal = await Run("lose");
            Assert.Equal(["original"], Assert.Single(calls));
            Assert.Equal(["original"], attempts);
            Assert.Equal((E2E.Reports.CacheMode.Missed, 0), (normal.Cache?.Mode, normal.Cache?.ReplayedActions));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("tap")]
    [InlineData("drag")]
    [InlineData("drag with reused destination id")]
    public async Task Keeps_a_placeholder_the_recording_did_not_capture_on_retry_for(string action)
    {
        var project = RunProject.CreateProject();
        var field = new ScriptedNode
        {
            Id = "original",
            Role = "textbox",
            Name = "Address",
        };
        var status = new ScriptedNode
        {
            Id = "status",
            Role = "status",
            Name = "Result",
            Text = "Ready",
        };
        var card = new ScriptedNode
        {
            Id = "card",
            Role = "button",
            Name = "Card",
        };
        List<string> attempts = [];
        List<List<string>> calls = [];
        var replacementId = action == "drag with reused destination id" ? "original" : "replacement";
        string? replacementPlaceholder = null;
        var engine = Engine(
            ["tap", "dragTo"],
            () => [card, field, status],
            (reference, operation) =>
            {
                attempts.Add(Target(reference, operation));
                if (replacementPlaceholder is not null && attempts.Count == 1)
                {
                    field.Id = replacementId;
                    field.Placeholder = replacementPlaceholder;
                    throw Remounted();
                }

                status.Text = "Moved";
            }
        );
        var executor = new TestExecutor("move", async (context, _) =>
        {
            calls.Add([.. attempts]);
            if (replacementPlaceholder is null)
            {
                await context.ObserveAsync();
                if (action == "tap")
                {
                    await context.Actions.TapAsync(new ExecutorTarget(field.Id));
                }
                else
                {
                    await context.Actions.DragAsync(new ExecutorTarget("card"), new ExecutorTarget(field.Id));
                }
            }
            else
            {
                status.Text = "Moved";
            }

            return Moved();
        });
        Task<ReportStep> Replay(string placeholder, bool strictCache)
        {
            replacementPlaceholder = placeholder;
            field.Id = "original";
            field.Placeholder = "Billing address";
            status.Text = "Ready";
            attempts.Clear();
            calls.Clear();
            return ActAsync(project, engine, executor, strictCache);
        }

        try
        {
            Assert.Equal(E2E.Reports.CacheWrite.Saved, (await ActAsync(project, engine, executor, false)).Cache?.Write);
            Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, (await Replay("Billing address", true)).Cache?.Mode);
            Assert.Equal(["original", replacementId], attempts);
            Assert.Empty(calls);

            var step = await Replay("Shipping address", true);
            Assert.Equal(["original"], attempts);
            Assert.Equal("REPLAY_STALE", step.Error?.Code);
            Assert.Empty(calls);

            var normal = await Replay("Shipping address", false);
            Assert.Equal(["original"], attempts);
            Assert.Equal(["original"], Assert.Single(calls));
            Assert.Equal((E2E.Reports.CacheMode.Missed, 0), (normal.Cache?.Mode, normal.Cache?.ReplayedActions));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("the twins swap places", new[] { "secondary", "primary" }, false)]
    [InlineData("the first twin leaves and another arrives", new[] { "secondary", "tertiary" }, false)]
    [InlineData("the twins keep their places", new[] { "primary", "secondary" }, true)]
    [InlineData("the only target gets a new test ID", new[] { "secondary" }, true)]
    public async Task Holds_a_drop_target_to_a_test_ID_the_recording_did_not_capture_when(
        string change,
        string[] after,
        bool retried
    )
    {
        _ = change;
        var project = RunProject.CreateProject();
        var status = new ScriptedNode
        {
            Id = "status",
            Role = "status",
            Name = "Result",
            Text = "Ready",
        };
        var card = new ScriptedNode
        {
            Id = "card",
            Role = "button",
            Name = "Card",
        };
        var slots = after
            .Select(
                (_, index) =>
                    new ScriptedNode
                    {
                        Id = "slot-" + index,
                        Role = "button",
                        Name = "Slot",
                    }
            )
            .ToList();
        void Label(string[] testIds)
        {
            for (var index = 0; index < slots.Count; index++)
            {
                slots[index].TestId = testIds[index];
            }
        }

        List<string?> dropped = [];
        var replaying = false;
        var calls = 0;
        var engine = Engine(
            ["dragTo"],
            () => [card, .. slots, status],
            (_, operation) =>
            {
                var drag =
                    operation as LocatorAction.DragTo ?? throw new InvalidOperationException("unexpected " + operation);
                dropped.Add(slots.FirstOrDefault(slot => slot.Id == drag.Target.Id)?.TestId);
                if (replaying && dropped.Count == 1)
                {
                    Label(after);
                    throw Remounted();
                }

                status.Text = "Moved";
            }
        );
        var executor = new TestExecutor("move", async (context, _) =>
        {
            calls++;
            await context.ObserveAsync();
            await context.Actions.DragAsync(new ExecutorTarget("card"), new ExecutorTarget("slot-0"));
            return Moved();
        });

        try
        {
            Assert.Equal(E2E.Reports.CacheWrite.Saved, (await ActAsync(project, engine, executor, false)).Cache?.Write);
            replaying = true;
            Label(["primary", "secondary"]);
            status.Text = "Ready";
            dropped.Clear();
            calls = 0;

            var step = await ActAsync(project, engine, executor, true);
            Assert.Equal(retried ? ["primary", after[0]] : ["primary"], dropped);
            Assert.Equal(retried ? null : "REPLAY_STALE", step.Error?.Code);
            Assert.Equal(0, calls);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
