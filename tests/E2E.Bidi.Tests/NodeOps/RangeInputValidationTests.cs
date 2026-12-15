// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.NodeOps;

/// <summary>Ported from <c>describe('range input validation')</c> in upstream's <c>packages/bidi/tests/unit/node-ops.test.ts</c>.</summary>
public sealed class RangeInputValidationTests
{
    [Fact]
    public void Rejects_non_numeric_empty_and_non_HTML_floating_point_values_on_range_inputs_without_mutating_the_element()
    {
        using var page = FakeDom.Open();
        page.Run(
            """
            globalThis.range = new FakeInput(doc);
            range.type = 'range';
            range.value = '25';
            """
        );
        foreach (var invalid in new[] { "not-a-range", "", "Infinity", "+25", "0x10", "5.", "1e500" })
        {
            Assert.Contains(
                "\"ok\":false",
                page.Json($"nodeOp(range, 'setValue', [{System.Text.Json.JsonSerializer.Serialize(invalid)}])"),
                StringComparison.Ordinal
            );
        }

        Assert.Equal("\"25\"", page.Json("range.value"));

        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(range, 'setValue', [' 75 '])"));
        Assert.Equal("\"75\"", page.Json("range.value"));
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(range, 'setValue', ['.5'])"));
        Assert.Equal("\".5\"", page.Json("range.value"));
        Assert.Equal("""{"ok":true}""", page.Json("nodeOp(range, 'setValue', ['-1.5e2'])"));
        Assert.Equal("\"-1.5e2\"", page.Json("range.value"));
    }
}
