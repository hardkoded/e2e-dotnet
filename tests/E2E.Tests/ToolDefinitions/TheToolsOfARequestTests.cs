// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Tests.ToolDefinitions.ToolDefinitionsHelpers;
using Masking = global::E2E.ToolDefinitions;

namespace E2E.Tests.ToolDefinitions;

/// <summary>
/// The "the tools of a request" describe of <c>tool-definitions.test.ts</c>. Not ported: "returns a provider-defined tool as it was", since a
/// <see cref="ModelTool"/> has no provider-defined form. The port's tool has no input examples or provider options, so the first test
/// checks its name and schema instead. "adds no description to a tool that has none" and "adds no schema to a tool that has none" are
/// ported as a tool whose description is empty, or whose schema is not an object, since both fields are required.
/// </summary>
public sealed class TheToolsOfARequestTests
{
    [Fact]
    public void Masks_a_function_tools_description_and_keeps_every_other_field_as_it_was()
    {
        var tool = new ModelTool
        {
            Name = Value,
            Description = $"Inspect {Value}",
            Parameters = Parse("""{"type":"object"}"""),
        };

        var sent = Masking.MaskToolDescriptions([tool], Redact)[0];

        Assert.Equal(Value, sent.Name);
        Assert.Equal("Inspect <secret:sample>", sent.Description);
        Assert.Equal(tool.Parameters, sent.Parameters);
    }

    [Fact]
    public void Returns_a_tool_with_nothing_to_mask_as_the_object_it_was_and_adds_no_key_to_it()
    {
        var bare = new ModelTool
        {
            Name = "inspect",
            Description = "",
            Parameters = default,
        };
        var described = new ModelTool
        {
            Name = "inspect",
            Description = "Public text.",
            Parameters = Parse("""{"type":"object","description":"Public text."}"""),
        };

        var sent = Masking.MaskToolDescriptions([bare, described], Redact);

        Assert.Same(bare, sent[0]);
        Assert.Same(described, sent[1]);
    }

    [Fact]
    public void Adds_no_description_to_a_tool_that_has_none_when_its_schema_is_masked()
    {
        var sent = Masking.MaskToolDescriptions(
            [
                new ModelTool
                {
                    Name = "inspect",
                    Description = "",
                    Parameters = Parse(Unmasked),
                },
            ],
            Redact
        )[0];

        Assert.Equal("", sent.Description);
        AssertJson(Masked, sent.Parameters);
    }

    [Fact]
    public void Adds_no_schema_to_a_tool_that_has_none_when_its_description_is_masked()
    {
        var sent = Masking.MaskToolDescriptions(
            [
                new ModelTool
                {
                    Name = "inspect",
                    Description = $"Inspect {Value}",
                    Parameters = default,
                },
            ],
            Redact
        )[0];

        Assert.Equal("Inspect <secret:sample>", sent.Description);
        Assert.Equal(JsonValueKind.Undefined, sent.Parameters.ValueKind);
    }
}
