// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.ReportStatus;

/// <summary>Upstream's <c>describe('step labels')</c> (<c>tests/unit/report-status.test.ts</c>).</summary>
public sealed class StepLabelsTests
{
    private static string ReportedLabel(string label) =>
        ReportWire.Step(
            new StepRecord
            {
                Id = "step-0",
                Index = 0,
                Kind = StepKind.Resource,
                Api = "request.get",
                Label = label,
                StartedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            }
        )["label"]!.GetValue<string>();

    [Fact]
    public void Keeps_a_label_of_8192_code_points_whole_though_a_character_outside_the_BMP_takes_two_UTF16_units()
    {
        var label = new string('x', 8191) + "😀";
        Assert.Equal(8193, label.Length);
        Assert.Equal(label, ReportedLabel(label));
    }

    [Fact]
    public void Cuts_a_longer_label_to_8192_code_points_the_last_an_ellipsis()
    {
        var cut = ReportedLabel(string.Concat(Enumerable.Repeat("😀", 8193)));
        Assert.Equal(8192, cut.EnumerateRunes().Count());
        Assert.EndsWith("😀…", cut, StringComparison.Ordinal);
    }
}
