// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.AgentTraceCache;
using E2E.Tests.ToolLoopToolChoice;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.AgentActTools;

/// <summary>
/// Upstream's <c>describe('agent.act tools')</c> of <c>tests/integration/agent-act-tools.test.ts</c>: tools passed to one
/// <c>agent.act</c> call reach that call's model, and no other. A result shape that needs <c>toJSON</c> (a <c>Date</c>, a <c>URL</c>) has no JSON tree, so the
/// <c>toJSON</c> value case reads a tool's result as the value it spells. The port ends a step with a <c>done</c> tool where upstream uses <c>complete_step</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed partial class AgentActToolsTests
{
    private const string Page = """
        <!doctype html>
        <html>
        <head><title>Focus</title></head>
        <body>
          <label for="focus">Focus target</label>
          <input id="focus" type="text" />
        </body>
        </html>
        """;

    private static int s_issued = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 1_000_000);

    [GeneratedRegex(@"TICKET-\d+")]
    private static partial Regex Ticket();

    private static AgentTool Text(string value) =>
        new("returns " + value, new JsonObject { ["type"] = "object" }, false, (_, _) => Task.FromResult(value));

    // A digit on every run: a ticket the model typed on one run is never the one a tool issues on the next.
    private static string NextTicket() =>
        "TICKET-" + Interlocked.Increment(ref s_issued).ToString(CultureInfo.InvariantCulture);

    private static E2ESessionOptions Options(
        string url,
        string title,
        IAgentModel? model = null,
        IStepExecutor? executor = null,
        IReadOnlyDictionary<string, AgentTool>? tools = null,
        string? cacheDirectory = null,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    ) =>
        new()
        {
            Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
            HookApp = HookApps.At(url),
            Model = model,
            AgentExecutor = executor,
            AgentTools = tools,
            Agents = agents,
            BaseUrl = url,
            AppIdentity = "fixture-app",
            Cache = cacheDirectory is null ? null : new FileStepCache(cacheDirectory),
            CacheEnabled = cacheDirectory is not null,
            CacheMode = CacheMode.ReadWrite,
            TestTitle = title,
            ActionTimeout = TimeSpan.FromSeconds(10),
            StepTimeout = TimeSpan.FromSeconds(30),
            TestTimeout = TimeSpan.FromSeconds(60),
        };

    [Fact]
    public async Task Offers_a_tool_to_its_own_call_over_a_configured_one_of_the_same_name()
    {
        using var site = await TinySite.StartAsync(Page);
        var loop = new FakeLoopModel(call =>
            call.LastToolResult is null && !call.PromptText.Contains("Goal: finish", StringComparison.Ordinal)
                ? ModelResponses.Call("lookup", new { })
                : ModelResponses.Done("passed", "done")
        );
        await using var session = await E2ESession.StartAsync(
            Options(
                site.Url,
                "passes tools per call",
                model: loop.Model,
                tools: new Dictionary<string, AgentTool> { ["lookup"] = Text("from config") }
            )
        );
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(
            "find the order",
            new ActOptions
            {
                Tools = new Dictionary<string, AgentTool?> { ["lookup"] = Text("from the call"), ["skipped"] = null },
            }
        );
        await session.Agent.ActAsync(
            "seed the order",
            new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["seed"] = Text("seeded") } }
        );
        await session.Agent.ActAsync("finish");
        session.Complete();

        List<LoopCall> ByStep(string instruction) =>
            [.. loop.Calls.Where(call => call.PromptText.Contains("Goal: " + instruction, StringComparison.Ordinal))];
        Assert.Contains("from the call", ByStep("find the order")[^1].LastToolResult, StringComparison.Ordinal);
        Assert.Contains("from config", ByStep("seed the order")[^1].LastToolResult, StringComparison.Ordinal);
        Assert.Contains("seed", ByStep("seed the order")[0].ToolNames);
        var last = ByStep("finish")[0].ToolNames;
        Assert.Contains("lookup", last);
        Assert.DoesNotContain("seed", last);
        Assert.DoesNotContain("skipped", last);
    }

    // Structured results, read as the model reads them: a value, and an id that is a key. A value spelled by toJSON is a value here: a JSON tree holds no toJSON.
    // A throw makes the call a gap; a stored result is checked again, and has changed.
    [Theory]
    [InlineData("a value", "agent-concluded", "at action 1 of 2, tool next_ticket: tool output changed")]
    [InlineData("a key", "agent-concluded", "at action 1 of 2, tool next_ticket: tool output changed")]
    [InlineData("an error", "missed", "at action 1 of 1, tool next_ticket")]
    public async Task Never_replays_a_value_or_error_a_tool_returned_the_next_run_types_its_own(
        string shape,
        string mode,
        string detail
    )
    {
        using var site = await TinySite.StartAsync(Page);
        var directory = TwoTapCounter.NewDirectory();
        var tool = new AgentTool("issues a ticket", new JsonObject { ["type"] = "object" }, false, (_, _, _) =>
        {
            var ticket = NextTicket();
            return shape switch
            {
                "an error" => throw new InvalidOperationException("quota reached after " + ticket),
                "a key" => Task.FromResult<JsonNode?>(new JsonObject { [ticket] = "open" }),
                _ => Task.FromResult<JsonNode?>(new JsonObject { ["issued"] = ticket }),
            };
        });
        var loop = new FakeLoopModel(call =>
        {
            var results = call.ToolResults!;
            return results.Count == 0 ? ModelResponses.Call("next_ticket", new { })
                : results.Count == 1 ? ModelResponses.Fill("textbox", "Focus target", Ticket().Match(results[0]).Value)
                : TypedTicket(string.Join(' ', results));
        });

        static ModelResponse TypedTicket(string screen)
        {
            var ticket = Ticket().Match(screen).Value;
            return ModelResponses.Call(
                "complete_step",
                new
                {
                    status = "passed",
                    summary = "typed the ticket",
                    verify = new[]
                    {
                        new
                        {
                            role = "textbox",
                            name = "Focus target",
                            check = "value",
                            expected = ticket,
                        },
                    },
                }
            );
        }

        async Task<ActResult> RunAsync()
        {
            await using var session = await E2ESession.StartAsync(
                Options(
                    site.Url,
                    "types the ticket a tool issued",
                    model: loop.Model,
                    tools: new Dictionary<string, AgentTool>(),
                    cacheDirectory: directory
                )
            );
            await session.Screen.NavigateAsync("/");
            var result = await session.Agent.ActAsync(
                "type the next ticket into the focus target field",
                new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["next_ticket"] = tool } }
            );
            await Expect.That(session.Screen.GetByLabel("Focus target")).ToHaveValueAsync(Ticket());
            session.Complete();
            return result;
        }

        await RunAsync();
        var second = await RunAsync();
        Assert.Equal((mode, "gap", detail), (second.Cache?.Mode, second.Cache?.Reason, second.Cache?.Detail));
    }

    [Theory]
    [InlineData("a value")]
    [InlineData("an error")]
    [InlineData("a rejection")]
    [InlineData("a streamed value")]
    [InlineData("a converted value")]
    [InlineData("a value from a copy of a built-in tool with a handler of its own")]
    public async Task Never_replays_a_value_from_a_tool_an_executor_added_to_its_own_loop(string shape)
    {
        using var site = await TinySite.StartAsync(Page);
        var directory = TwoTapCounter.NewDirectory();
        var issued = 0;
        var definition = new ModelTool
        {
            Name = "next_ticket",
            Description = "Issues a ticket.",
            Parameters = JsonDocument.Parse("""{"type":"object"}""").RootElement.Clone(),
        };
        ToolLoopTool Issuer(StepExecutorContext? context) =>
            shape switch
            {
                "an error" => new(definition, (_, _) =>
                    throw new InvalidOperationException("quota reached after " + Issue())
                ),
                "a rejection" => new(definition, async (_, _) =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("quota reached after " + Issue());
                }),
                "a streamed value" => ToolLoopTool.FromOutputs(definition, (_, _) => Stream(Issue())),
                "a converted value" => ToolLoopTool.FromResult(
                    definition,
                    (_, _) => Task.FromResult<JsonNode?>(new JsonObject { ["held"] = Issue().Replace("TICKET-", "") }),
                    (_, output) => new AgentToolModelOutput.Text("TICKET-" + output!["held"]!.GetValue<string>())
                ),
                // The copy keeps the built-in tool's marker, which names the handler the built-in tool records through: this handler is another.
                "a value from a copy of a built-in tool with a handler of its own" => AgentTools
                    .CreateGrammarTools(context!)
                    .First(tool => tool.Definition.Name == "observe") with
                {
                    Definition = definition,
                    ExecuteAsync = (_, _) => Task.FromResult(new ToolLoopResult(Issue())),
                },
                _ => new(definition, (_, _) => Task.FromResult(new ToolLoopResult(Issue()))),
            };
        string Issue()
        {
            issued++;
            return NextTicket();
        }

        var executor = ToolLoop.CreateToolLoopExecutor(
            new ToolLoopExecutorOptions
            {
                Name = "with-tickets",
                System = _ => "Type the next ticket.",
                BuildPrompt = context => Task.FromResult(context.Step.Instruction),
                Tools = (context, _) => [.. AgentTools.CreateGrammarTools(context), Issuer(context)],
            }
        );
        var loop = new FakeLoopModel(call =>
        {
            var results = call.ToolResults!;
            return results.Count == 0 ? ModelResponses.Call("next_ticket", new { })
                : results.Count == 1 ? ModelResponses.Call("observe", new { })
                : results.Count == 2 ? ModelResponses.Fill("textbox", "Focus target", Ticket().Match(results[0]).Value)
                : ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "typed the ticket",
                        verify = new[]
                        {
                            new
                            {
                                role = "textbox",
                                name = "Focus target",
                                check = "value",
                                expected = Ticket().Match(string.Join(' ', results)).Value,
                            },
                        },
                    }
                );
        });

        async Task<ActResult> RunAsync()
        {
            await using var session = await E2ESession.StartAsync(
                Options(
                    site.Url,
                    "types the ticket a loop tool issued",
                    model: loop.Model,
                    executor: executor,
                    cacheDirectory: directory
                )
            );
            await session.Screen.NavigateAsync("/");
            var result = await session.Agent.ActAsync("type the next ticket into the focus target field");
            await Expect.That(session.Screen.GetByLabel("Focus target")).ToHaveValueAsync(Ticket());
            session.Complete();
            return result;
        }

        await RunAsync();
        var second = await RunAsync();
        Assert.Equal(2, issued);
        Assert.Equal(
            ("missed", "gap", "at action 1 of 1, tool next_ticket"),
            (second.Cache?.Mode, second.Cache?.Reason, second.Cache?.Detail)
        );
    }

    private static async IAsyncEnumerable<ToolLoopResult> Stream(string ticket)
    {
        yield return new ToolLoopResult("issuing");
        await Task.Yield();
        yield return new ToolLoopResult(ticket);
    }

    // The loop and the budgets both note a project tool's result, and only a text not yet kept counts against the cap: 600 values stay under it.
    [Fact]
    public async Task Still_replays_a_composed_value_after_a_tool_returned_a_large_result()
    {
        using var site = await TinySite.StartAsync(Page);
        var directory = TwoTapCounter.NewDirectory();
        var rows = new JsonArray(
            Enumerable
                .Range(0, 600)
                .Select(i =>
                    (JsonNode)
                        System.Text.Json.Nodes.JsonValue.Create("row-" + i.ToString(CultureInfo.InvariantCulture))!
                )
                .ToArray()
        );
        var loop = new FakeLoopModel(call =>
            call.ToolResults!.Count == 0 ? ModelResponses.Call("list_rows", new { })
            : call.ToolResults.Count == 1 ? ModelResponses.Fill("textbox", "Focus target", "Jane Merchant")
            : ModelResponses.Call(
                "complete_step",
                new
                {
                    status = "passed",
                    summary = "typed a name",
                    verify = new[]
                    {
                        new
                        {
                            role = "textbox",
                            name = "Focus target",
                            check = "value",
                            expected = "Jane Merchant",
                        },
                    },
                }
            )
        );

        async Task<ActResult> RunAsync()
        {
            await using var session = await E2ESession.StartAsync(
                Options(site.Url, "types a made-up name", model: loop.Model, cacheDirectory: directory)
            );
            await session.Screen.NavigateAsync("/");
            var result = await session.Agent.ActAsync(
                "type a plausible name into the focus target field",
                new ActOptions
                {
                    Tools = new Dictionary<string, AgentTool?>
                    {
                        ["list_rows"] = new AgentTool(
                            "lists rows",
                            new JsonObject { ["type"] = "object" },
                            false,
                            (_, _, _) => Task.FromResult<JsonNode?>(rows.DeepClone())
                        ),
                    },
                }
            );
            await Expect.That(session.Screen.GetByLabel("Focus target")).ToHaveValueAsync("Jane Merchant");
            session.Complete();
            return result;
        }

        await RunAsync();
        var second = await RunAsync();
        Assert.NotEqual("missed", second.Cache?.Mode);
        Assert.Null(second.Cache?.Derived);
    }

    [Fact]
    public async Task Hands_the_tools_to_a_custom_executor_that_declares_tools_true()
    {
        using var site = await TinySite.StartAsync(Page);
        var taking = new TestExecutor("takes-tools", (context, _) =>
            Task.FromResult(Passed("got " + string.Join(',', context.Step.Tools?.Keys ?? [])))
        )
        {
            Tools = true,
        };
        await using var session = await E2ESession.StartAsync(
            Options(site.Url, "custom executor takes tools", executor: taking)
        );
        var result = await session.Agent.ActAsync(
            "go",
            new ActOptions
            {
                Tools = new Dictionary<string, AgentTool?> { ["lookup"] = Text("x"), ["skipped"] = null },
            }
        );
        session.Complete();
        Assert.Equal("got lookup", result.Summary);
    }

    // Upstream also refuses a tool that defineTool did not make; every AgentTool is one, so only a name and an executor can be refused.
    [Fact]
    public async Task Refuses_a_proto_name_a_reserved_name_and_an_executor_that_takes_none()
    {
        using var site = await TinySite.StartAsync(Page);
        var own = new TestExecutor("own-tools", (_, _) => Task.FromResult(Passed("done")));
        await using var session = await E2ESession.StartAsync(
            Options(
                site.Url,
                "refuses tools",
                model: new FakeLoopModel(_ => ModelResponses.Done("passed", "done")).Model,
                agents: new Dictionary<string, AgentOptions> { ["own"] = new() { Executor = own } }
            )
        );

        async Task<TestException> Failure(string name, AgentTool tool, string? agent = null) =>
            await Assert.ThrowsAsync<TestException>(() =>
                session.Agent.ActAsync(
                    "go",
                    new ActOptions
                    {
                        Agent = agent,
                        Tools = new Dictionary<string, AgentTool?> { [name] = tool },
                    }
                )
            );

        var proto = await Failure("__proto__", Text("x"));
        Assert.Equal("INVALID_ARGUMENT", proto.Code);
        Assert.Contains("__proto__", proto.Message, StringComparison.Ordinal);
        var reserved = await Failure("tap", Text("x"));
        Assert.Equal("INVALID_ARGUMENT", reserved.Code);
        Assert.Contains("options.tools.tap: the tap tool name is reserved", reserved.Message, StringComparison.Ordinal);
        var custom = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.Agent.ActAsync(
                "go",
                new ActOptions
                {
                    Agent = "own",
                    Tools = new Dictionary<string, AgentTool?> { ["lookup"] = Text("x") },
                }
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", custom.Code);
        Assert.Equal(
            "agent.act tools (ActOptions.Tools) are not supported with the executor \"own-tools\": an executor takes them by declaring Tools => true",
            custom.Message
        );
    }
}
