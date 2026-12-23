// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using EngineEvaluation = E2E.Engine.Evaluation;

namespace E2E.Tests.Evaluation;

/// <summary>
/// An evaluation result nests as deep as the page allows, like upstream's JSON, so reading it into a
/// <see cref="JsonElement"/> is not limited to 64 levels (issue #4300). A typed target is bounded at
/// <see cref="EngineEvaluation.MaxTypedDepth"/>, because a .NET stack overflow cannot be caught.
/// </summary>
public sealed class EvaluateResultDepthTests
{
    [Fact]
    public void Result_options_read_a_result_without_a_depth_limit()
    {
        Assert.Equal(int.MaxValue, EngineEvaluation.ResultOptions.MaxDepth);
    }

    [Fact]
    public void A_result_nested_past_64_levels_reads_as_a_JsonElement()
    {
        var element = NestedJson(100);
        var result = element.Deserialize<JsonElement>(EngineEvaluation.ResultOptions);
        Assert.True(result.ValueKind == JsonValueKind.Object);
    }

    [Fact]
    public void Options_for_a_JsonElement_target_uses_the_unlimited_options()
    {
        Assert.Same(EngineEvaluation.ResultOptions, EngineEvaluation.OptionsFor(typeof(JsonElement)));
    }

    [Fact]
    public void Options_for_a_typed_target_uses_the_bounded_options()
    {
        Assert.Same(EngineEvaluation.TypedResultOptions, EngineEvaluation.OptionsFor(typeof(Nested)));
    }

    [Fact]
    public void A_typed_target_reads_a_result_nested_within_MaxTypedDepth()
    {
        var element = NestedJson(100);
        var result = element.Deserialize<Nested>(EngineEvaluation.OptionsFor(typeof(Nested)));
        Assert.NotNull(result);
    }

    [Fact]
    public void A_typed_target_refuses_a_result_nested_past_MaxTypedDepth()
    {
        var element = NestedJson(600);
        Assert.Throws<JsonException>(() => element.Deserialize<Nested>(EngineEvaluation.OptionsFor(typeof(Nested))));
    }

    // The JSON of a result nested <paramref name="levels"/> levels, as objects with one "child" property.
    private static JsonElement NestedJson(int levels)
    {
        var text = new StringBuilder();
        for (var level = 0; level < levels; level++)
        {
            text.Append("{\"child\":");
        }

        text.Append("{}");
        for (var level = 0; level < levels; level++)
        {
            text.Append("}");
        }

        using var document = JsonDocument.Parse(text.ToString(), new JsonDocumentOptions { MaxDepth = int.MaxValue });
        return document.RootElement.Clone();
    }

    private sealed class Nested
    {
        public Nested? child { get; set; }
    }
}
