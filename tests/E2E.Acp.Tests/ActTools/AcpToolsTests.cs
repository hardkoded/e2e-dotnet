// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.ActTools;

/// <summary>Ports <c>describe('acp tools')</c> of e2e-inc/e2e <c>packages/acp/tests/act-tools.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AcpToolsTests : IDisposable
{
    private static readonly object Pass = Call("complete_step", new { status = "passed", summary = "added" });

    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-acp-test-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException error)
        {
            // The scripted agent may still hold its log open.
            Console.Error.WriteLine("Could not remove " + _directory + ": " + error.Message);
        }
    }

    [Fact]
    public async Task Sends_the_image_of_a_toModelOutput_content_result_beside_its_text()
    {
        var chart = new AgentTool(
            "Charts",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            mutates: false,
            (_, _, _) => Task.FromResult<JsonNode?>(JsonValue.Create("drawn")),
            toModelOutput: (_, _) =>
                new AgentToolModelOutput.Content([
                    new AgentToolOutputPart.Text("the chart"),
                    new AgentToolOutputPart.Media(Convert.ToBase64String([137, 80, 78, 71]), "image/png"),
                ])
        );
        var agent = Scripted(_directory, Turns([Call("chart"), Pass]));
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var result = await session.Agent.ActAsync(
            "add a todo",
            new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["chart"] = chart } }
        );

        Assert.Equal("added", result.Summary);
        var call = agent.ResultOf("chart")!;
        Assert.Contains("the chart", call, StringComparison.Ordinal);
        Assert.Contains("\"mimeType\":\"image/png\"", call, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Lists_a_tool_schema_with_a_counting_getter_and_a_proxy_without_running_their_code_and_fails_deep_schemas_with_POLICY_DENIED()
    {
        var tool = new AgentTool("Deep", DeepSchema(257), mutates: false, (_, _) => Task.FromResult("done"));
        var agent = Scripted(_directory, Turns([Pass]));
        var extended = agent.Executor.Extend(
            new ExecutorExtension { Tools = new Dictionary<string, AgentTool> { ["Deep"] = tool } }
        )!;
        await using var session = await StartAsync(extended, new TodoPage().World());
        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains(
            "the input schema of tool \"Deep\" is nested too deep to mask the secret values in its descriptions, so it was not sent: flatten it, or move the nested part into $defs",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Lists_verify_for_recorded_steps_only_and_ignores_one_sent_on_a_step_that_is_not_recorded()
    {
        var agent = Scripted(
            _directory,
            Turns([
                Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "added",
                        verify = new[] { new { check = "nope" } },
                    }
                ),
            ])
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var result = await session.Agent.ActAsync("add a todo");

        Assert.Equal("added", result.Summary);
        var listed = Assert.Single(agent.Sessions())["session"]!["schemas"]!["complete_step"]!["properties"]![
            "verify"
        ]!;
        Assert.Contains(
            "Leave out unless the step's message says the step is recorded for replay",
            listed["description"]!.GetValue<string>(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Lists_every_action_and_a_complete_step_with_verify_from_a_verify_only_first_step_refusing_the_actions_while_a_step_only_verifies()
    {
        var page = new TodoPage();
        var executor = new ScenarioExecutor(async context =>
        {
            var verifying = new HandedContext(context) { Verifying = true };
            var slot = new StepSlot(() => Task.CompletedTask) { Active = ActiveOf(verifying) };
            var listed = StepTools.Create(slot, verifying, new Dictionary<string, AgentTool>());
            Task<ToolResult> Run(string name, object args) =>
                listed
                    .Single(tool => tool.Name == name)
                    .RunAsync(JsonSerializer.SerializeToElement(args), CancellationToken.None);

            foreach (var name in new[] { "tap", "type", "navigate", "complete_step" })
            {
                Assert.Contains(listed, tool => tool.Name == name);
            }

            var tapped = await Run("tap", new { target = "e2" });
            Assert.True(tapped.IsError);
            Assert.Contains("only verifies", tapped.Text, StringComparison.Ordinal);

            var corrected = new HandedContext(context);
            slot.Active = ActiveOf(corrected);
            corrected.Verifying = true;
            var used = context.Budgets.ActionsUsed();
            foreach (
                var (name, args) in new (string, object)[]
                {
                    ("scroll", new { direction = "down" }),
                    ("scroll_to", new { target = "e2" }),
                }
            )
            {
                var scrolled = await Run(name, args);
                Assert.True(scrolled.IsError);
                Assert.Contains("only verifies", scrolled.Text, StringComparison.Ordinal);
            }

            // A scroll that reached the dispatcher would have taken an action slot.
            Assert.Equal(used, context.Budgets.ActionsUsed());
            Assert.Null(slot.Active.Halted);
            Assert.Contains("button \"Add\"", (await Run("observe", new { })).Text, StringComparison.Ordinal);

            var verify = new[]
            {
                new ReplayCheck
                {
                    Role = "button",
                    Name = "Add",
                    Check = "visible",
                },
            };
            slot.Active = ActiveOf(new HandedContext(context, _ => new ReplayCheckDecision(verify)));
            await Run(
                "complete_step",
                new
                {
                    status = "passed",
                    summary = "added",
                    verify = new[]
                    {
                        new
                        {
                            role = "button",
                            name = "Add",
                            check = "visible",
                        },
                    },
                }
            );
            var verdict = StepTools.VerdictOf(slot.Active)!.Value;
            Assert.Equal(StepVerdictStatus.Passed, verdict.Status);
            Assert.Equal("added", verdict.Summary);
            Assert.Equal(verify, verdict.Verify);
            return new StepVerdict(StepVerdictStatus.Passed, "added");
        });
        await using var session = await StartAsync(executor, page.World());

        await session.Agent.ActAsync("add a todo");

        Assert.Equal(0, page.Adds);
    }

    private static ActiveStep ActiveOf(StepExecutorContext context) =>
        new(context, new Dictionary<string, AgentTool>());

    /// <summary>Runs a test's body inside a step the runtime opened, which the step tools need.</summary>
    private sealed class ScenarioExecutor(Func<StepExecutorContext, Task<StepVerdict>> body) : IStepExecutor
    {
        public string Name => "scenario";

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            body(context);
    }

    /// <summary>The step's context with verify-only and recording set as a cache session sets them.</summary>
    private sealed class HandedContext : StepExecutorContext
    {
        private readonly StepExecutorContext _inner;

        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
        public HandedContext(StepExecutorContext inner, RecordChecksDelegate? recordChecks = null)
        {
            _inner = inner;
            Step = inner.Step;
            Attempt = inner.Attempt;
            Target = inner.Target;
            RecordChecks = recordChecks;
            Ledger = inner.Ledger;
            Budgets = inner.Budgets;
            Actions = inner.Actions;
            Host = inner.Host;
            Start = inner.Start;
        }

        public bool Verifying { get; set; }

        protected override bool VerifyOnlyNow() => Verifying;

        public override Task<ExecutorObservation> ObserveAsync(
            ExecutorObserveOptions? options = null,
            CancellationToken cancellationToken = default
        ) => _inner.ObserveAsync(options, cancellationToken);

        public override void AttachTranscript(string text) => _inner.AttachTranscript(text);

        public override void AttachTurns(IReadOnlyList<StepTurn> turns) => _inner.AttachTurns(turns);

        public override Task<string> AttachScreenshotAsync(
            ExecutorPixels pixels,
            string label,
            CancellationToken cancellationToken = default
        ) => _inner.AttachScreenshotAsync(pixels, label, cancellationToken);
    }

    private static object Call(string tool, object? args = null) => new { call = tool, args = args ?? new { } };

    /// <summary>A schema nested <paramref name="depth"/> times too deep to mask: each level wraps the inner schema.</summary>
    private static JsonObject DeepSchema(int depth)
    {
        var schema = new JsonObject { ["type"] = "string", ["description"] = "deep" };
        for (var i = 0; i < depth; i++)
        {
            var properties = new JsonObject();
            properties.Add("inner", schema);
            schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        }

        return schema;
    }

    private static object[] Turns(params object[][] turns) => turns;
}
