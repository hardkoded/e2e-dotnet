// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// <c>describe('replaying keyboard dismissal')</c> of <c>agent-change-wait.test.ts</c>.
/// </summary>
public sealed class ReplayingKeyboardDismissalTests
{
    private static async Task<(int Captures, double? TappedY)> DismissAndTapAsync(
        bool? initial,
        IReadOnlyList<bool?>? reports = null
    )
    {
        var engine = new KeyboardDismissalEngine(initial, reports);
        var save = new RecordedTarget { Role = "button", Name = "Save" };
        await ChangeWaitFixture.ReplayAndSaveAsync(
            engine.Engine,
            [new RecordedAction { Kind = "dismissKeyboard", Summary = "hide the keyboard" }],
            new RecordedAction
            {
                Kind = "tapAt",
                Summary = "tap Save",
                Point = new Point(50, 620),
                Viewport = new TraceViewport(1280, 720),
                Under = new RecordedPointPlace
                {
                    Target = save,
                    Fx = 0.5,
                    Fy = 0.5,
                },
            }
        );
        return (engine.Captures, engine.TappedY);
    }

    [Fact]
    public async Task Ends_the_wait_after_two_readings_when_the_keyboard_stays_hidden()
    {
        Assert.Equal(2, (await DismissAndTapAsync(false)).Captures);
    }

    public static TheoryData<string, bool?, bool?[]> WaitsForSaveToMoveCases =>
        new()
        {
            { "before true, then no reports", true, [] },
            { "before unknown, then no reports", null, [] },
            { "before false, then a visible report", false, [true] },
            { "before false, then hidden and unknown reports", false, [false, null] },
        };

    [Theory]
    [MemberData(nameof(WaitsForSaveToMoveCases))]
    public async Task Waits_for_save_to_move_after_dismissal_before_initial_then_reports(
        string _,
        bool? initial,
        bool?[] reports
    )
    {
        Assert.Equal(620, (await DismissAndTapAsync(initial, reports)).TappedY);
    }
}
