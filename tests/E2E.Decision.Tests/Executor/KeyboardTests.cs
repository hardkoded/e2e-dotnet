// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Decision.Tests.Executor.ExecutorActHelpers;
using static E2E.Decision.Tests.Helpers;

namespace E2E.Decision.Tests.Executor;

/// <summary>Upstream's <c>describe('keyboard')</c> of <c>executor.test.ts</c>.</summary>
public sealed class KeyboardTests
{
    private static ExecutorNode Reps() =>
        new()
        {
            Id = "reps",
            Role = "textbox",
            Name = "Reps",
            Value = "8",
        };

    [Fact]
    public async Task Dismisses_an_on_screen_keyboard_through_the_runners_action()
    {
        var (model, requests) = ScriptedDecision(Script(call => call == 0 ? "dismiss_keyboard" : "done"));
        var fixture = Context(
            new FixtureOptions
            {
                Tree =
                [
                    Reps(),
                    new ExecutorNode
                    {
                        Id = "k1",
                        Role = "key",
                        Name = "1",
                    },
                ],
            }
        );

        var verdict = await RunAsync(model, fixture);

        AssertVerdict(verdict, StepVerdictStatus.Passed);
        Assert.Equal(1, fixture.Actions.Count("dismissKeyboard"));
        Assert.Contains("dismiss_keyboard", requests[0].Questions["operation"].Keys);
        Assert.Equal(["dismiss the keyboard"], fixture.Turns[0].Calls);
    }

    [Fact]
    public async Task Keeps_offering_dismissal_for_a_measured_keyboard_after_the_device_refuses_the_gesture()
    {
        var operations = InTurn(["dismiss_keyboard"], "blocked");
        var (model, requests) = ScriptedDecision(Script(_ => operations()));
        var fixture = Context(
            new FixtureOptions { Tree = [Reps()], Observation = o => o with { KeyboardVisible = true } }
        );
        fixture.Actions.Fail = (verb, nth) =>
            verb == "dismissKeyboard" && nth == 0
                ? new EngineException("UNSUPPORTED_CAPABILITY", "No safe drag start", retryable: false)
                : null;

        await RunAsync(model, fixture);

        Assert.Contains("dismiss_keyboard", requests[0].Questions["operation"].Keys);
        Assert.Equal(1, fixture.Actions.Count("dismissKeyboard"));
        Assert.Contains("dismiss_keyboard", requests[1].Questions["operation"].Keys);
    }

    [Theory]
    [InlineData("replay")]
    [InlineData("live")]
    public async Task Withholds_another_dismissal_after_an_uncertain_gesture_until_the_keyboard_closes(string source)
    {
        var live = source == "live";
        const string summary = "dismiss the keyboard";
        string[] recovery = ["scroll_down", "scroll_up"];
        var operations = InTurn(live ? ["dismiss_keyboard", .. recovery] : recovery, "blocked");
        var (model, requests) = ScriptedDecision(Script(_ => operations()));
        bool[] visibility = live ? [true, true, false, true] : [true, false, true];
        var fixture = Context(
            new FixtureOptions
            {
                Tree = Buttons,
                ReplayedPrefix = live ? null : new ReplayedPrefix([], 1, ReplayHandOffReason.ActionUncertain, summary),
            }
        );
        var look = 0;
        var observe = fixture.ObserveWith;
        fixture.ObserveWith = index => observe(index) with { KeyboardVisible = visibility[look++] };
        fixture.Actions.Fail = (verb, nth) =>
            verb == "dismissKeyboard" && nth == 0
                ? new EngineException(
                    "ENGINE_FAILURE",
                    "Capture failed",
                    retryable: false,
                    new EngineException("ACTION_MAY_HAVE_COMMITTED", "Swipe sent", retryable: false)
                )
                : null;

        await RunAsync(model, fixture);

        var retry = requests[live ? 1 : 0];
        Assert.DoesNotContain("dismiss_keyboard", retry.Questions["operation"].Keys);
        Assert.Contains(retry.State.GetProperty("recentActions").EnumerateArray(), entry =>
            entry.GetProperty("action").GetString() == summary
            && entry.TryGetProperty("uncertain", out var uncertain)
            && uncertain.GetBoolean()
        );
        Assert.Contains("dismiss_keyboard", requests[^1].Questions["operation"].Keys);
        Assert.Equal(live ? 1 : 0, fixture.Actions.Count("dismissKeyboard"));
    }
}
