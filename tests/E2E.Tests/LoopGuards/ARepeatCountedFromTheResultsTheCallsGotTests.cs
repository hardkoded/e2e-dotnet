// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.LoopGuards.LoopGuardsHelpers;

namespace E2E.Tests.LoopGuards;

/// <summary>Upstream's "a repeat, counted from the results the calls got" describe (loop-guards.test.ts).</summary>
public sealed class ARepeatCountedFromTheResultsTheCallsGotTests
{
    private static ExecutorObservation Screen(int revision, string line) =>
        new(string.Join('\n', "#n1 document \"App\"", " #n3 button \"Go\"", line)) { Revision = "b" + revision };

    private static List<E2E.ModelMessage> Taps(int count, Func<int, string> page, Func<int, string>? lead = null)
    {
        lead ??= _ => "Tapped #n3.";
        var presenter = new ScreenPresenter();
        presenter.Open(Screen(0, page(0)));
        return Repeat(count, index =>
        {
            var shown = presenter.Present(
                Screen(index + 1, page(index + 1)),
                new ScreenUpdateOptions { Lead = lead(index + 1), ExpectChange = true }
            );
            return Turn("tap", shown.Text, """{"target":"n3"}""");
        });
    }

    private static string Counter(int index) => $" #n4 status \"Count: {index}\"";

    private static string? NoticeKey(List<E2E.ModelMessage> messages)
    {
        var guard = Verdict(messages);
        Assert.Equal(LoopGuardKind.Warn, guard.Kind);
        Assert.True(guard.Varied);
        return guard.Key;
    }

    [Fact]
    public void Gives_a_call_that_keeps_getting_new_results_one_notice_and_a_far_limit()
    {
        Assert.Equal(LoopGuardKind.Clear, Verdict(Taps(4, Counter)).Kind);
        Assert.Equal(NoticeKey(Taps(5, Counter)), NoticeKey(Taps(11, Counter)));
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(12, Counter)).Kind);
    }

    [Fact]
    public void Still_stops_a_call_that_gets_the_same_result_under_new_revision_and_node_ids()
    {
        static string Rejected(int index) => $" #n{index + 100} alert \"Invalid email\"";
        Assert.Equal(LoopGuardKind.Warn, Verdict(Taps(3, Rejected)).Kind);
        Assert.False(Verdict(Taps(3, Rejected)).Varied);
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(5, Rejected)).Kind);
        static string Remounted(int index) => $" #n{index + 100} button \"Save\"";
        static string Hit(int index) => $"Tapped the point (50, 50) inside {Remounted(index).Trim()}.";
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(5, Remounted, Hit)).Kind);
    }

    [Fact]
    public void Does_not_take_a_result_the_call_already_got_for_a_new_one()
    {
        static string Flipped(int index) => " #n4 switch \"Wi-Fi\"" + (index % 2 == 1 ? " [checked]" : "");
        Assert.Equal(LoopGuardKind.Warn, Verdict(Taps(4, Flipped)).Kind);
        Assert.False(Verdict(Taps(4, Flipped)).Varied);
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(6, Flipped)).Kind);
    }

    [Fact]
    public void Does_not_take_a_clock_that_ticks_beside_a_control_with_no_effect_for_progress()
    {
        static string Ticking(int index) => $" #n4 timer \"Resend in 0:{59 - index}\"";
        Assert.Equal(LoopGuardKind.Warn, Verdict(Taps(3, Ticking)).Kind);
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(5, Ticking)).Kind);
        int[] ticks = [0, 1, 1, 2, 3, 3, 4];
        string Uneven(int index) => $" #n4 text \"Updated {ticks[index]} seconds ago\"";
        Assert.False(Verdict(Taps(4, Uneven)).Varied);
        Assert.Equal(LoopGuardKind.Stop, Verdict(Taps(6, Uneven)).Kind);
    }

    [Fact]
    public void Reads_a_result_a_project_tool_returned_as_an_object()
    {
        static List<E2E.ModelMessage> Polls(int count, Func<int, int> progress) =>
            Repeat(count, index =>
                Turn(
                    "job_status",
                    new JsonObject { ["job"] = "#export", ["progress"] = progress(index) }.ToJsonString()
                )
            );
        var moving = Verdict(Polls(5, index => index * 10));
        Assert.Equal(LoopGuardKind.Warn, moving.Kind);
        Assert.True(moving.Varied);
        Assert.Equal(LoopGuardKind.Stop, Verdict(Polls(5, _ => 10)).Kind);
    }

    [Fact]
    public void Gives_a_callers_own_look_and_an_action_in_turn_the_same_room_while_each_look_shows_something_new()
    {
        static List<E2E.ModelMessage> Cycles(int count)
        {
            var tapped = Taps(count, Counter);
            return Repeat(count, index =>
                [.. Turn("read_screen", $"#n4 status \"Count: {index}\""), .. tapped.GetRange(index * 2, 2)]
            );
        }

        Assert.Equal(LoopGuardKind.Clear, Verdict(Cycles(2)).Kind);
        Assert.Equal(
            NoticeKey(Cycles(3)),
            NoticeKey([.. Cycles(3), .. Turn("read_screen", "#n4 status \"Count: 3\"")])
        );
        Assert.Equal(LoopGuardKind.Stop, Verdict(Cycles(6)).Kind);
    }
}
