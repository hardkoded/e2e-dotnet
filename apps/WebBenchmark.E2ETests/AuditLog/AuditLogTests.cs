// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.AuditLog;

/// <summary>Ported from <c>describe('audit log')</c> in upstream's <c>apps/web-benchmark/tests/audit-log.e2e.ts</c>.</summary>
public sealed class AuditLogTests : BenchmarkTest
{
    [SetUp]
    public async Task OpenTheAuditLog() => await Screen.NavigateAsync("/e/audit-log");

    [Test]
    public async Task Page_1_lists_the_ten_newest_events()
    {
        var rows = Screen.GetByRole("table", "Audit log").GetByRole("row");
        await Expect.That(rows).ToHaveCountAsync(11);
        await Expect.That(rows.Nth(1)).ToContainTextAsync("#47");
        await Expect.That(rows.Last()).ToContainTextAsync("#38");
        await Expect.That(Screen.GetByTestId("page-range")).ToHaveTextAsync("Showing 1-10 of 47 · page 1 of 5");
        await Expect.That(Screen.GetByRole("button", "Previous")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Page_2_starts_at_36_and_lists_nine_events_so_37_is_on_no_page_planted_bug()
    {
        var rows = Screen.GetByRole("table", "Audit log").GetByRole("row");
        await Screen.GetByRole("button", "Next").TapAsync();
        await Expect.That(Screen.GetByTestId("page-range")).ToHaveTextAsync("Showing 11-20 of 47 · page 2 of 5");
        await Expect.That(rows).ToHaveCountAsync(10);
        await Expect.That(rows.Nth(1)).ToContainTextAsync("#36");
        await Expect.That(rows.Last()).ToContainTextAsync("#28");
        await Expect.That(Screen.GetByTestId("event-37")).ToBeHiddenAsync();
    }

    [Test]
    public async Task The_other_pages_match_their_footers()
    {
        var rows = Screen.GetByRole("table", "Audit log").GetByRole("row");
        (int Page, string Range, string First, string Last, int Count)[] expected =
        [
            (3, "21-30", "#27", "#18", 11),
            (4, "31-40", "#17", "#8", 11),
            (5, "41-47", "#7", "#1", 8),
        ];
        await Screen.GetByRole("button", "Next").TapAsync();
        foreach (var (page, range, first, last, count) in expected)
        {
            await Screen.GetByRole("button", "Next").TapAsync();
            await Expect
                .That(Screen.GetByTestId("page-range"))
                .ToHaveTextAsync($"Showing {range} of 47 · page {page} of 5");
            await Expect.That(rows).ToHaveCountAsync(count);
            await Expect.That(rows.Nth(1)).ToContainTextAsync(first);
            await Expect.That(rows.Last()).ToContainTextAsync(last);
        }

        await Expect.That(Screen.GetByRole("button", "Next")).ToBeDisabledAsync();
    }
}
