// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using ToolOutputs = global::E2E.ToolOutput;

namespace E2E.Tests.ToolOutput;

/// <summary>Upstream's <c>describe('boundToolResult')</c> (<c>tool-output.test.ts</c>).</summary>
public sealed class BoundToolResultTests
{
    [Fact]
    public void Keeps_a_structured_result_that_fits_as_it_is()
    {
        var result = new { rows = new[] { new { id = 1, name = "Ada" } } };
        Assert.Same(result, ToolOutputs.BoundToolResult(result));
    }

    [Fact]
    public void Sends_a_structured_result_past_the_byte_limit_as_its_JSON_cut_to_the_byte_limit_and_not_short_of_it()
    {
        var result = new { rows = Enumerable.Range(0, 2_000).Select(id => new { id, name = "row " + id }).ToArray() };
        var bound = Assert.IsType<string>(ToolOutputs.BoundToolResult(result));
        Assert.True(bound.Split('\n').Length <= ToolOutputs.MaxToolOutputLines);
        Assert.True(Encoding.UTF8.GetByteCount(bound) <= ToolOutputs.MaxToolOutputBytes);
        Assert.StartsWith("{\"rows\":[{\"id\":0,\"name\":\"row 0\"}", bound, StringComparison.Ordinal);
        Assert.Contains("[tool output truncated:", bound, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(bound) > ToolOutputs.MaxToolOutputBytes - 512);
    }
}
