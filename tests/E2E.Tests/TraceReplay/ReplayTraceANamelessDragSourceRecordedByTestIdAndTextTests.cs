// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;
using static E2E.Tests.TraceReplayPoints.PointFixtures;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('a nameless drag source recorded by test id and text')</c> inside <c>describe('replayTrace: the recorded control is gone and a twin
/// is left')</c> of <c>trace-replay.test.ts</c>. The strict tier of a nameless target ignores its text and the semantic tier compares it, so
/// neither tier contains the other.
/// </summary>
public sealed class ReplayTraceANamelessDragSourceRecordedByTestIdAndTextTests
{
    private static readonly RecordedAction Drag = new()
    {
        Kind = "drag",
        Summary = "drag",
        Role = "button",
        TestId = "card",
        Text = "Ready",
        Destination = new RecordedTarget { Role = "textbox", Name = "Email" },
    };

    private static SemanticNode Card(string id, string text, string? testId = null) =>
        Node(id, "button", null, text: text, testId: testId);

    [Fact]
    public async Task Stops_on_two_controls_with_the_test_id_after_a_look_found_one_without_it_as_main_does_and_never_drags_a_later_look_alike()
    {
        var host = Waiting();
        host.Capture = () =>
            Screen(
                host.Looks.Count == 1 ? [Card("other", "Ready")]
                : host.Looks.Count == 2 ? [Card("a", "Loading", "card"), Card("b", "Loading", "card")]
                : [Card("other", "Ready"), Email]
            );

        var outcome = await Replay.ReplayTrace(host, [Drag]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task Drags_the_control_with_the_test_id_after_a_look_found_one_without_it_whatever_its_text_now_says()
    {
        var drops = new List<object?>();
        var host = Waiting(Collect(drops, "drag"));
        host.Capture = () =>
            Screen(host.Looks.Count == 1 ? [Card("other", "Ready")] : [Card("a", "Loading", "card"), Email]);

        var outcome = await Replay.ReplayTrace(host, [Drag]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(new object?[] { ("a", "n2") }, drops);
    }
}
