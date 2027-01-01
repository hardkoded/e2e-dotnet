// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.Tests.Driver;

/// <summary>Ported from the <c>#[cfg(test)]</c> module of upstream's <c>crates/e2e-desktop-napi/src/failure.rs</c>.</summary>
public sealed class FailureTests
{
    [Fact]
    public void Formats_missing_option_without_available_list_when_empty_or_blank()
    {
        Assert.Equal(
            "the list has no option \"Arial\"",
            E2E.Desktop.Failure.MissingOptionMessage("the list", "Arial", [])
        );
        Assert.Equal(
            "the list has no option \"Arial\"",
            E2E.Desktop.Failure.MissingOptionMessage("the list", "Arial", ["", "   "])
        );
    }

    [Fact]
    public void Deduplicates_and_preserves_order_of_available_options()
    {
        string[] options = ["Helvetica", "", "Times", "Helvetica", "   ", "Menlo"];
        Assert.Equal(
            "the list has no option \"Arial\" (available: \"Helvetica\", \"Times\", \"Menlo\")",
            E2E.Desktop.Failure.MissingOptionMessage("the list", "Arial", options)
        );
    }

    [Fact]
    public void Bounds_available_options_at_max_listed_options()
    {
        const int max = E2E.Desktop.Failure.MaxListedOptions;
        var exact = Enumerable.Range(1, max).Select(index => $"Opt {index}").ToArray();
        var exactMessage = E2E.Desktop.Failure.MissingOptionMessage("the list", "Missing", exact);
        Assert.Contains("\"Opt 1\"", exactMessage);
        Assert.Contains($"\"Opt {max}\"", exactMessage);
        Assert.DoesNotContain("more)", exactMessage);

        var overflow = Enumerable.Range(1, max + 5).Select(index => $"Opt {index}").ToArray();
        var overflowMessage = E2E.Desktop.Failure.MissingOptionMessage("the list", "Missing", overflow);
        Assert.Contains($"\"Opt {max}\", and 5 more)", overflowMessage);
        Assert.DoesNotContain($"\"Opt {max + 1}\"", overflowMessage);
    }

    [Fact]
    public void Truncates_overlong_option_labels_at_char_boundary()
    {
        // Each takes two UTF-16 units, so a cut that counted units would split one.
        var longLabel = string.Concat(Enumerable.Repeat("😀", E2E.Desktop.Failure.MaxListedOptionChars + 10));
        var expected = string.Concat(Enumerable.Repeat("😀", E2E.Desktop.Failure.MaxListedOptionChars));
        Assert.Equal(
            $"the list has no option \"Missing\" (available: \"{expected}…\")",
            E2E.Desktop.Failure.MissingOptionMessage("the list", "Missing", [longLabel])
        );
    }
}
