// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Helpers;

namespace E2E.Tests.TypeTool;

/// <summary>
/// The <c>describe('grammar type tool replace contract')</c> of upstream's <c>type-tool.test.ts</c> (e2e-inc/e2e#3249). The tools are
/// built from a fake executor context that declares the action kinds behind its verbs, upstream's <c>makeContext</c>.
/// </summary>
public sealed class GrammarTypeToolReplaceContractTests
{
    private readonly List<object?[]> _calls = [];
    private string _applicationId = "n1";
    private int _revision = 1;

    private SessionObservation Observe() =>
        new()
        {
            Kind = "semantic",
            Root = new NodeRef("root", "1"),
            Revision = _revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CapturedAt = "2026-01-01T00:00:00.000Z",
            Viewport = new ViewportSize { Width = 800, Height = 600 },
            Pixels = new ObservationPixels([1, 2, 3], "image/png", 800, 600, 1),
            Tree = new SemanticNode(
                new NodeRef("root", "1"),
                Role: "root",
                Children:
                [
                    new SemanticNode(new NodeRef("n772", "1"), Role: "textbox", Name: "Document"),
                    new SemanticNode(new NodeRef(_applicationId, "1"), Role: "application", Name: "Pad"),
                    new SemanticNode(new NodeRef("n5", "1"), Role: "gridcell", Name: "Cell", Value: "abc"),
                ]
            ),
        };

    private FakeExecutorContext Context(params ExecutorVerb[] verbs)
    {
        var declared =
            verbs.Length > 0 ? verbs : [ExecutorVerb.Tap, ExecutorVerb.Type, ExecutorVerb.TypeText, ExecutorVerb.TapAt];
        return FakeExecutorContext
            .Create(new HashSet<ExecutorVerb>(declared), observe: Observe)
            .On("TapAsync", args => Record("tap", ((ExecutorTarget)args[0]!).Id))
            .On("TypeAsync", args => Record("type", ((ExecutorTarget)args[0]!).Id, (string)args[1]!))
            .On("TypeTextAsync", args =>
                Record("typeText", (string)args[0]!, ((TypeTextOptions?)args[1])?.Replace == true)
            );
    }

    private Task Record(params object?[] call)
    {
        _calls.Add(call);
        return Task.CompletedTask;
    }

    private static IReadOnlyList<ToolLoopTool> Tools(FakeExecutorContext context) =>
        AgentTools.CreateGrammarTools(context.Context);

    private static ToolLoopTool Tool(IReadOnlyList<ToolLoopTool> tools, string name) =>
        tools.Single(tool => tool.Definition.Name == name);

    private static Task<ToolLoopResult> CallAsync(IReadOnlyList<ToolLoopTool> tools, string name, object input) =>
        Tool(tools, name)
            .ExecuteAsync(
                new ModelToolCall
                {
                    Id = "type-test",
                    Name = name,
                    Arguments = JsonSerializer.SerializeToElement(input),
                },
                CancellationToken.None
            );

    private void AssertCalls(params object?[][] expected) => Assert.Equal(expected, _calls);

    private static TestException NotFillable(string refusal = "the node is not an input") =>
        new(
            "ACTION_FAILED",
            "fill failed",
            new EngineException(EngineErrorCodes.NotActionable, refusal, retryable: false)
        );

    [Fact]
    public async Task Focuses_the_target_and_inserts_at_the_caret_when_target_and_replace_false_are_passed()
    {
        var tools = Tools(Context());
        var result = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n772",
                value = " + append",
                replace = false,
            }
        );
        AssertCalls(["tap", "n772"], ["typeText", " + append", false]);
        Assert.StartsWith("Typed into #n772.", result.Content, StringComparison.Ordinal);
        Assert.False(global::E2E.LoopGuards.IsFailedResult("type", result.Content));
    }

    [Fact]
    public async Task Calls_fill_when_target_is_passed_with_replace_true_or_replace_omitted()
    {
        var tools = Tools(Context());
        await CallAsync(
            tools,
            "type",
            new
            {
                target = "n772",
                value = "fresh",
                replace = true,
            }
        );
        await CallAsync(tools, "type", new { target = "n772", value = "default" });
        AssertCalls(["type", "n772", "fresh"], ["type", "n772", "default"]);
    }

    [Fact]
    public async Task Inserts_or_clears_the_focused_field_when_target_is_omitted()
    {
        var tools = Tools(Context());
        await CallAsync(tools, "type", new { value = "omitted" });
        await CallAsync(tools, "type", new { value = "false", replace = false });
        await CallAsync(tools, "type", new { value = "true", replace = true });
        AssertCalls(["typeText", "omitted", false], ["typeText", "false", false], ["typeText", "true", true]);
    }

    [Fact]
    public async Task Rejects_replace_in_the_schema_when_the_engine_lacks_typeText()
    {
        var tools = Tools(Context(ExecutorVerb.Tap, ExecutorVerb.Type));
        var accepted = await CallAsync(tools, "type", new { target = "n772", value = "ok" });
        Assert.False(accepted.Failed);
        var rejected = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n772",
                value = "ok",
                replace = false,
            }
        );
        Assert.True(rejected.Failed);
        Assert.Contains("unrecognized_keys", rejected.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_cleanly_instead_of_calling_fill_when_target_plus_replace_false_runs_on_an_engine_without_tap()
    {
        var tools = Tools(Context(ExecutorVerb.Type, ExecutorVerb.TypeText));
        var result = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n772",
                value = " + append",
                replace = false,
            }
        );
        AssertCalls();
        Assert.StartsWith("type #n772 failed: UNSUPPORTED_CAPABILITY:", result.Content, StringComparison.Ordinal);
        Assert.True(global::E2E.LoopGuards.IsFailedResult("type", result.Content));
    }

    [Fact]
    public async Task Preserves_non_fillable_keyboard_fallback_with_replace_false_even_when_replace_true_is_passed()
    {
        var context = Context().On("TypeAsync", _ => Task.FromException(NotFillable()));
        var tools = Tools(context);
        var omitted = await CallAsync(tools, "type", new { target = "n1", value = "a" });
        var explicitTrue = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n1",
                value = "b",
                replace = true,
            }
        );
        const string Recovered = "is not an input; tapped it to focus it and typed through the keyboard";
        Assert.Contains(Recovered, omitted.Content, StringComparison.Ordinal);
        Assert.Contains(Recovered, explicitTrue.Content, StringComparison.Ordinal);
        AssertCalls(["tap", "n1"], ["typeText", "a", false], ["tap", "n1"], ["typeText", "b", false]);
    }

    [Fact]
    public async Task Keeps_expectChange_false_without_the_non_input_lead_for_listed_non_input_targets_and_re_resolved_ids()
    {
        var tools = Tools(Context());
        await CallAsync(tools, "observe", new { });
        var pad = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n1",
                value = "X",
                replace = false,
            }
        );
        var cell = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n5",
                value = "X",
                replace = false,
            }
        );
        var input = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n772",
                value = "X",
                replace = false,
            }
        );
        Assert.StartsWith("Typed into #n1.", pad.Content, StringComparison.Ordinal);
        Assert.False(ActTools.TypedThroughKeyboard(pad.Content));
        Assert.False(ScreenPresenter.ReportsNoEffect(pad.Content));
        Assert.StartsWith("Typed into #n5.", cell.Content, StringComparison.Ordinal);
        Assert.False(ActTools.TypedThroughKeyboard(cell.Content));
        Assert.True(ScreenPresenter.ReportsNoEffect(cell.Content));
        Assert.False(ActTools.TypedThroughKeyboard(input.Content));
        Assert.True(ScreenPresenter.ReportsNoEffect(input.Content));

        _revision = 2;
        _applicationId = "n192";
        await CallAsync(tools, "observe", new { });
        var remounted = await CallAsync(
            tools,
            "type",
            new
            {
                target = "n1",
                value = "Y",
                replace = false,
            }
        );
        Assert.StartsWith("Typed into #n1.", remounted.Content, StringComparison.Ordinal);
        Assert.False(ActTools.TypedThroughKeyboard(remounted.Content));
        Assert.False(ScreenPresenter.ReportsNoEffect(remounted.Content));
        AssertCalls(
            ["tap", "n1"],
            ["typeText", "X", false],
            ["tap", "n5"],
            ["typeText", "X", false],
            ["tap", "n772"],
            ["typeText", "X", false],
            // Upstream's fake actions get the asked id (n1): its dispatcher relocates a remounted node, where the port's tools do
            // before they dispatch.
            ["tap", "n192"],
            ["typeText", "Y", false]
        );
    }

    [Fact]
    public async Task Honors_replace_false_for_type_at_on_a_listed_control_without_calling_fill()
    {
        var context = Context()
            .Answers("HitTestAsync", args =>
                Task.FromResult(new PointHit((Point)args[0]!, new ExecutorTarget("n772"), null, "#n772"))
            );
        var tools = Tools(context);
        await CallAsync(tools, "screenshot", new { });
        await CallAsync(
            tools,
            "type_at",
            new
            {
                x = 10,
                y = 20,
                value = " + append",
                replace = false,
            }
        );
        await CallAsync(
            tools,
            "type_at",
            new
            {
                x = 10,
                y = 20,
                value = "fresh",
                replace = true,
            }
        );
        await CallAsync(
            tools,
            "type_at",
            new
            {
                x = 10,
                y = 20,
                value = "default",
            }
        );
        AssertCalls(
            ["tap", "n772"],
            ["typeText", " + append", false],
            ["type", "n772", "fresh"],
            ["type", "n772", "default"]
        );
    }

    [Theory]
    [InlineData("the engine lacks tap", false, "the node is not an input")]
    [InlineData(
        "the node is a native select",
        true,
        "Element is not an <input>, <textarea> or [contenteditable] element: it is a <select>, so select one of its options instead"
    )]
    public async Task Rethrows_the_original_not_fillable_error_without_calling_tap_when(
        string reason,
        bool tap,
        string refusal
    )
    {
        var context = Context(
                tap
                    ? [ExecutorVerb.Tap, ExecutorVerb.Type, ExecutorVerb.TypeText]
                    : [ExecutorVerb.Type, ExecutorVerb.TypeText]
            )
            .On("TypeAsync", _ => Task.FromException(NotFillable(refusal)));
        var result = await CallAsync(Tools(context), "type", new { target = "n1", value = "a" });
        AssertCalls();
        Assert.StartsWith("type #n1 failed: ACTION_FAILED: fill failed", result.Content, StringComparison.Ordinal);
        Assert.True(global::E2E.LoopGuards.IsFailedResult("type", result.Content), reason);
    }

    [Fact]
    public void Mentions_tap_at_exact_caret_placement_only_when_the_engine_declares_tapAt()
    {
        var withTapAt = Tools(Context());
        var withoutTapAt = Tools(Context(ExecutorVerb.Tap, ExecutorVerb.Type, ExecutorVerb.TypeText));
        Assert.Contains(
            "call tap_at then type without target for exact placement",
            Tool(withTapAt, "type").Definition.Description,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "call tap_at then type without target",
            Tool(withoutTapAt, "type").Definition.Description,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "use tap_at then type without target",
            Tool(withTapAt, "type_at").Definition.Description,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "use tap_at then type without target",
            Tool(withoutTapAt, "type_at").Definition.Description,
            StringComparison.Ordinal
        );
    }
}
