// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.DismissKeyboard;

/// <summary>
/// .NET-only: no upstream <c>it</c> runs the <c>dismiss_keyboard</c> tool through the agent (upstream's tests only list the verb and fake the
/// host). These check the path end to end on an engine that can hide its keyboard: the tool, the action event, the trace, and the replay.
/// </summary>
public sealed class DismissKeyboardTests
{
    private static async Task<(
        List<string> Tools,
        string Results,
        List<ActionEvent> Events,
        int Dismissed,
        StepRecord Step
    )> RunAsync(FileStepCache? cache, bool canDismiss = true)
    {
        var device = new KeyboardDevice(canDismiss);
        var tools = new List<string>();
        var results = new List<string>();
        var model = new ScriptedModel(request =>
        {
            tools.AddRange(request.Tools.Select(tool => tool.Name));
            results.AddRange(
                request.Messages.Where(message => message.Role == "tool").Select(message => message.Content ?? "")
            );
            if (request.Messages.Count(message => message.Role == "tool") == 0)
            {
                return ModelResponses.Call("dismiss_keyboard", new { });
            }

            return request.System.Contains("Return verify", StringComparison.Ordinal)
                ? ModelResponses.Call(
                    VerdictTool.Name,
                    new
                    {
                        status = "passed",
                        summary = "ok",
                        verify = new object[]
                        {
                            new
                            {
                                role = "status",
                                name = "Ready",
                                check = "visible",
                            },
                        },
                    }
                )
                : ModelResponses.Done("passed", "ok");
        });
        var events = new List<ActionEvent>();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = device.Engine,
                Model = model,
                BaseUrl = "https://device.test",
                Cache = cache,
                CacheEnabled = cache is not null,
                CacheMode = CacheMode.ReadWrite,
                TestTitle = "dismiss the keyboard",
            }
        );
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(
            "hide the keyboard",
            new ActOptions
            {
                OnAction = e =>
                {
                    events.Add(e);
                    return Task.CompletedTask;
                },
            }
        );
        if (cache is not null)
        {
            await Expect.That(session.Screen.GetByRole("button", "Go")).ToBeVisibleAsync();
        }

        session.Complete();
        return (
            tools,
            string.Join("\n", results),
            events,
            device.Dismissed,
            session.StepRecords.Single(step => step.Api == "agent.act")
        );
    }

    [Fact]
    public async Task Offers_dismiss_keyboard_and_reports_the_action_when_the_engine_can_hide_its_keyboard()
    {
        var run = await RunAsync(null);
        Assert.Contains("dismiss_keyboard", run.Tools);
        Assert.Equal(1, run.Dismissed);
        Assert.Contains("Requested keyboard dismissal.", run.Results, StringComparison.Ordinal);
        var action = Assert.Single(run.Events);
        Assert.Equal(ActionName.DismissKeyboard, action.ActionName);
        Assert.Equal("dismiss the keyboard", action.Summary);
    }

    [Fact]
    public async Task Does_not_offer_dismiss_keyboard_when_the_engine_cannot_hide_its_keyboard()
    {
        var device = new KeyboardDevice(false);
        var tools = new List<string>();
        var model = new ScriptedModel(request =>
        {
            tools.AddRange(request.Tools.Select(tool => tool.Name));
            return ModelResponses.Done("passed", "ok");
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = device.Engine,
                Model = model,
                BaseUrl = "https://device.test",
                CacheEnabled = false,
                TestTitle = "no dismissal",
            }
        );
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync("look");
        session.Complete();
        Assert.DoesNotContain("dismiss_keyboard", tools);
    }

    [Fact]
    public async Task Replays_a_recorded_dismissal_from_the_cache_with_no_model_call()
    {
        var directory = Directory.CreateTempSubdirectory("dismiss-keyboard").FullName;
        try
        {
            var cache = new FileStepCache(directory);
            var recorded = await RunAsync(cache);
            Assert.Equal(1, recorded.Dismissed);

            var replayed = await RunAsync(cache);
            Assert.Equal(1, replayed.Dismissed);
            Assert.Equal(0, replayed.Step.Metrics?.ModelCalls);
            Assert.Equal(ActionName.DismissKeyboard, Assert.Single(replayed.Events).ActionName);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A one-button screen with a keyboard node that goes once the engine is asked to dismiss it.</summary>
    private sealed class KeyboardDevice(bool canDismiss)
    {
        public int Dismissed { get; private set; }

        /// <summary>This engine.</summary>
        public Engine<object> Engine => TestEngines.Of("ios", Open, platform: "ios");

        private EngineSessionHandle Open() =>
            new()
            {
                Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observed())),
                Locate = (expression, _) =>
                    Task.FromResult(E2E.LocatorResolver.Resolve(Observed(), expression, expression.IncludeHidden)),
                Perform = (_, _, _) => Task.CompletedTask,
                Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                Keyboard = new EngineKeyboard
                {
                    Type = (_, _) =>
                        Task.FromException(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "keyboard input is not supported by this engine."
                            )
                        ),
                    Press = (_, _) => Task.CompletedTask,
                    Dismiss = canDismiss
                        ? _ =>
                        {
                            Dismissed++;
                            return Task.CompletedTask;
                        }
                        : null,
                },
                Navigate = (_, _) => Task.CompletedTask,
            };

        private Observation Observed()
        {
            var children = new List<SemanticNode>
            {
                new SemanticNode(
                    new NodeRef("go", ""),
                    Role: "button",
                    Name: "Go",
                    Rect: new BoundingBox(10, 10, 50, 20)
                ),
            };
            if (Dismissed == 0)
            {
                children.Add(
                    new SemanticNode(
                        new NodeRef("kb", ""),
                        Role: "keyboard",
                        Name: "Keyboard",
                        Rect: new BoundingBox(0, 500, 400, 300)
                    )
                );
            }
            else
            {
                children.Add(new SemanticNode(new NodeRef("ready", ""), Role: "status", Name: "Ready"));
            }

            return new Observation
            {
                Route = "/",
                Viewport = new TraceViewport(400, 800),
                Roots =
                [
                    new SemanticNode(
                        new NodeRef("root", ""),
                        Rect: new BoundingBox(0, 0, 400, 800),
                        Children: children
                    ),
                ],
            };
        }
    }
}
