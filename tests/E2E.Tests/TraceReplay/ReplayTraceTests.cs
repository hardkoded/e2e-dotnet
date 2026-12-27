// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('replayTrace')</c> of <c>trace-replay.test.ts</c>, against <c>Replay.ReplayTrace</c> and a <see cref="TestHost"/>.
/// Replay relocates a target with <c>Relocate.RelocateDescriptor</c> (upstream's <c>relocateDescriptor</c>), so "keeps looking
/// while a positioned target is ambiguous, since a form still rendering shows fewer twins" and "relocates by semantic identity
/// when a recorded test id churned" are ported here. "Names the rule behind a run-time value gap, so the report can cite it" is
/// ported too.
/// </summary>
public sealed class ReplayTraceTests
{
    internal static RecordedAction Scroll(string? role, string? name, string direction, int? times) =>
        new()
        {
            Kind = "scroll",
            Role = role,
            Name = name,
            Direction = direction,
            Times = times,
        };

    [Fact]
    public async Task Reads_the_start_capture_for_the_first_look_instead_of_observing_the_same_screen_again()
    {
        var host = MakeHost();

        var outcome = await Replay.ReplayTrace(
            host,
            [TapUpgrade],
            new ReplayOptions { Initial = Prepare(Screen([Upgrade, Email]), global::E2E.Internal.Redactor.None) }
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["tap"], host.Calls);
        Assert.Equal(0, host.Observations);
    }

    [Fact]
    public async Task Honors_an_edited_path_before_a_first_key_press()
    {
        var host = MakeHost();
        host.Remaining = 50;
        var recorded = new RecordedAction
        {
            Kind = "pressKey",
            Key = "Enter",
            Summary = "submit",
            OnPath = "/checkout",
        };

        var outcome = await Replay.ReplayTrace(
            host,
            [recorded],
            new ReplayOptions { Initial = Prepare(Screen([], route: "/other"), global::E2E.Internal.Redactor.None) }
        );

        Assert.False(outcome.Completed);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task Waits_through_a_redirect_and_only_acts_on_the_record_this_run_started_on()
    {
        var taps = new List<object?>();
        var host = MakeHost(
            onAction: (name, detail) =>
            {
                if (name == "tap")
                {
                    taps.Add(detail);
                }
            }
        );
        var tap = new RecordedAction
        {
            Kind = "tap",
            Summary = "tap button \"Upgrade\"",
            Role = "button",
            Name = "Upgrade",
            OnPath = "/accounts/41",
        };
        var current = Screen([Upgrade], route: "/accounts/42");
        var previous = Screen(
            [new SemanticNode(new NodeRef("other", ""), Role: "button", Name: "Upgrade")],
            route: "/accounts/41"
        );
        var screens = new Queue<Observation>([previous, current]);
        host.Capture = () => screens.Count > 0 ? screens.Dequeue() : current;
        var result = await Replay.ReplayTrace(
            host,
            [new RecordedAction { Kind = "back", Summary = "return to account" }, tap],
            new ReplayOptions
            {
                Initial = Prepare(current, global::E2E.Internal.Redactor.None),
                StartPath = "/accounts/41",
            }
        );
        Assert.True(result.Completed);
        Assert.Equal(new object?[] { "n1" }, taps);

        screens.Enqueue(current);
        screens.Enqueue(previous);
        var explicitActions = new RecordedAction[]
        {
            new()
            {
                Kind = "navigate",
                Summary = "open account 41",
                Url = "/accounts/41",
            },
            tap,
        };
        var redirected = await Replay.ReplayTrace(
            host,
            explicitActions,
            new ReplayOptions
            {
                Initial = Prepare(current, global::E2E.Internal.Redactor.None),
                StartPath = "/accounts/41",
            }
        );
        Assert.True(redirected.Completed);
        Assert.Equal(new object?[] { "n1", "other" }, taps);
    }

    [Fact]
    public async Task Settles_each_look_as_far_as_the_previous_actions_policy_asks_held_still_after_a_tap_after_the_change_after_a_fill()
    {
        var host = MakeHost();
        var typeText = new RecordedAction
        {
            Kind = "typeText",
            Value = "y",
            Replace = false,
        };
        var secret = new RecordedAction
        {
            Kind = "fill",
            Role = "textbox",
            Name = "Email",
            Value = "<secret:password>",
        };
        var select = new RecordedAction
        {
            Kind = "select",
            Role = "textbox",
            Name = "Email",
            Value = "Pro",
        };

        var outcome = await Replay.ReplayTrace(
            host,
            [TapUpgrade, TypeEmail, TapUpgrade, typeText, TapUpgrade, secret, TapUpgrade, select, TapUpgrade]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(9, outcome.Executed);
        // The first look holds still; so does the look after each tap or select. The look after a typed fill waits for its
        // value only, and a typeText takes no look of its own, so the tap after it is the one that reads the first post-change
        // capture. A secret fill is masked out of the tree, so the look after it holds still: there is no change to wait for.
        Assert.Equal(
            [
                SettleMode.HeldStill,
                SettleMode.HeldStill,
                SettleMode.AfterChange,
                SettleMode.HeldStill,
                SettleMode.AfterChange,
                SettleMode.HeldStill,
                SettleMode.HeldStill,
                SettleMode.HeldStill,
                SettleMode.HeldStill,
            ],
            host.Looks
        );
    }

    [Fact]
    public async Task Takes_one_look_per_repeat_of_a_folded_scroll_on_a_list()
    {
        var list = new SemanticNode(new NodeRef("g1", ""), Role: "group", Name: "Rows 1 to 12");
        var host = MakeHost([list, Email]);

        var outcome = await Replay.ReplayTrace(host, [Scroll("group", "Rows 1 to 12", "down", 3)]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["scroll", "scroll", "scroll"], host.Calls);
        Assert.Equal(3, host.Observations);
        Assert.Equal([SettleMode.HeldStill, SettleMode.HeldStill, SettleMode.HeldStill], host.Looks);
    }

    [Fact]
    public async Task Ends_the_prefix_at_a_gap_without_executing_it()
    {
        var host = MakeHost();

        var outcome = await Replay.ReplayTrace(host, [TapUpgrade, new RecordedAction { Kind = "tool" }, TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.Gap, outcome.StopReason);
        Assert.Null(outcome.Derived);
        Assert.Equal(["tap"], host.Calls);
    }

    [Fact]
    public async Task Names_the_rule_behind_a_run_time_value_gap_so_the_report_can_cite_it()
    {
        var outcome = await Replay.ReplayTrace(
            MakeHost(),
            [
                TapUpgrade,
                new RecordedAction
                {
                    Kind = "tool",
                    Text = "type (run-time value)",
                    Derived = DerivedReason.MintedToken,
                },
                TypeEmail,
            ]
        );

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.Gap, outcome.StopReason);
        Assert.Equal(DerivedReason.MintedToken, outcome.Derived);
    }

    [Fact]
    public async Task Hands_off_with_action_failed_when_the_look_before_the_second_action_throws_leaving_the_first_action_done()
    {
        var host = MakeHost();
        host.Capture = () => throw new EngineException("ACTION_FAILED", "the surface went away");

        var outcome = await Replay.ReplayTrace(
            host,
            [TapUpgrade, TypeEmail],
            new ReplayOptions { Initial = Prepare(Screen([Upgrade, Email]), global::E2E.Internal.Redactor.None) }
        );

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.ActionFailed, outcome.StopReason);
        Assert.Equal(["tap button \"Upgrade\""], outcome.Summaries);
        Assert.Equal(["tap"], host.Calls);
        // The first look was the start capture; the failed one was the fill's.
        Assert.Equal([SettleMode.HeldStill], host.Looks);
    }

    [Fact]
    public async Task Replays_every_node_verb_through_its_own_grammar_call_with_the_recorded_state_and_files()
    {
        var details = new List<object?>();
        var host = MakeHost(onAction: (_, detail) => details.Add(detail));
        var target = new RecordedAction { Role = "button", Name = "Upgrade" };

        var outcome = await Replay.ReplayTrace(
            host,
            [
                new RecordedAction
                {
                    Kind = "hover",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "doubleTap",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "longPress",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "secondaryTap",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "scrollTo",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "uncheck",
                    Role = target.Role,
                    Name = target.Name,
                },
                new RecordedAction
                {
                    Kind = "upload",
                    Role = target.Role,
                    Name = target.Name,
                    Paths = ["fixtures/a.txt"],
                },
                new RecordedAction { Kind = "back" },
                new RecordedAction { Kind = "resize", Size = new TraceViewport(390, 844) },
                new RecordedAction
                {
                    Kind = "switchTab",
                    Summary = "switch to tab 2",
                    Tab = 1,
                },
                new RecordedAction
                {
                    Kind = "closeTab",
                    Summary = "close tab 2",
                    Tab = 1,
                },
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal((11, 11), (outcome.Executed, outcome.Total));
        Assert.Equal(
            [
                "hover",
                "doubleTap",
                "longPress",
                "secondaryTap",
                "scrollTo",
                "check",
                "upload",
                "back",
                "resize",
                "switchTab",
                "closeTab",
            ],
            host.Calls
        );
        Assert.Equal(new TraceViewport(390, 844), details[8]);

        // The trace counts tabs from 0, the grammar from 1.
        Assert.Equal(2, details[9]);
        Assert.Equal(2, details[10]);
        Assert.Equal(("n1", false), details[5]);
        var (uploaded, paths) = ((string, IReadOnlyList<string>))details[6]!;
        Assert.Equal("n1", uploaded);
        Assert.Equal(["fixtures/a.txt"], paths);
    }

    [Fact]
    public async Task Re_finds_both_ends_of_a_drag_on_one_screen_before_dragging()
    {
        var details = new List<object?>();
        var host = MakeHost(onAction: (_, detail) => details.Add(detail));

        var outcome = await Replay.ReplayTrace(
            host,
            [
                new RecordedAction
                {
                    Kind = "drag",
                    Role = "button",
                    Name = "Upgrade",
                    Destination = new RecordedTarget { Role = "textbox", Name = "Email" },
                },
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["drag"], host.Calls);
        Assert.Equal(("n1", "n2"), details[0]);
        // The pair came from one look at the screen.
        Assert.Equal(1, host.Observations);
    }

    [Fact]
    public async Task Hands_a_drag_off_when_either_end_cannot_be_re_found_never_dragging_half_of_it()
    {
        var host = MakeHost([Upgrade]);

        var outcome = await Replay.ReplayTrace(
            host,
            [
                new RecordedAction
                {
                    Kind = "drag",
                    Role = "button",
                    Name = "Upgrade",
                    Destination = new RecordedTarget { Role = "textbox", Name = "Email" },
                },
            ]
        );

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, outcome.StopReason);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task Replays_a_bare_point_hover_through_hoverAt_on_the_recorded_viewport_only()
    {
        var host = MakeHost();
        var hoverAt = new RecordedAction
        {
            Kind = "hoverAt",
            Point = new Point(300, 60),
            Viewport = Viewport,
        };

        var outcome = await Replay.ReplayTrace(host, [hoverAt]);

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["hoverAt"], host.Calls);
        var other = MakeHost(viewport: new TraceViewport(800, 600));
        var changed = await Replay.ReplayTrace(other, [hoverAt]);
        Assert.False(changed.Completed);
        Assert.Equal(ReplayHandOffReason.ViewportChanged, changed.StopReason);
        Assert.Empty(other.Calls);
    }

    [Fact]
    public async Task Does_not_tap_a_target_first_seen_after_the_relocation_deadline()
    {
        var host = MakeHost();
        host.Capture = () =>
        {
            ((AutoAdvanceClock)host.Time).AdvanceBy(TimeSpan.FromMilliseconds(15_001));
            return Screen([Upgrade]);
        };

        var outcome = await Replay.ReplayTrace(host, [TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Empty(host.Calls);
    }

    [Fact]
    public async Task Diverges_with_target_not_found_when_relocation_never_matches()
    {
        var host = MakeHost([Email]);

        var outcome = await Replay.ReplayTrace(host, [TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, outcome.StopReason);
        // One look, then a retry after each backoff delay until the 15 s relocation deadline.
        Assert.Equal(32, host.Observations);
    }

    [Fact]
    public async Task Still_diverges_at_once_on_ambiguity_for_a_target_with_no_recorded_position()
    {
        var twin = new SemanticNode(new NodeRef("n9", ""), Role: "button", Name: "Upgrade");
        var host = MakeHost([Upgrade, twin, Email]);

        var outcome = await Replay.ReplayTrace(host, [TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetAmbiguous, outcome.StopReason);
        Assert.Empty(host.Calls);
        Assert.True(host.Observations < 3);
    }

    [Fact]
    public async Task Keeps_looking_while_a_positioned_target_is_ambiguous_since_a_form_still_rendering_shows_fewer_twins()
    {
        static SemanticNode Unnamed(string id) => new SemanticNode(new NodeRef(id, ""), Role: "textbox");
        // Unnamed twins are told apart by their place only inside a named container.
        static SemanticNode[] Row(params SemanticNode[] fields) =>
            [new SemanticNode(new NodeRef("row", ""), Role: "listitem", Name: "Shipping", Children: fields)];
        var host = MakeHost(Row(Unnamed("a")));
        // The form finishes rendering on the third look; the wait is generous so a loaded machine cannot run it out first.
        host.ReplayTimeout = TimeSpan.FromSeconds(30);
        var captures = 0;
        host.Capture = () =>
        {
            captures++;
            // The first look shows one unnamed textbox where the recording counted two; the form finishes rendering after that.
            return Screen(captures < 3 ? Row(Unnamed("a")) : Row(Unnamed("a"), Unnamed("b")));
        };

        var outcome = await Replay.ReplayTrace(
            host,
            [
                new RecordedAction
                {
                    Kind = "fill",
                    Role = "textbox",
                    Within = "Shipping",
                    Position = new TracePosition { Index = 1, Of = 2 },
                    Value = "x",
                },
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["type"], host.Calls);
        // The retries between the backoff delays read the screen raw.
        Assert.Equal([SettleMode.HeldStill, SettleMode.Raw, SettleMode.Raw], host.Looks);
    }

    [Fact]
    public async Task Relocates_by_semantic_identity_when_a_recorded_test_id_churned()
    {
        var churned = new SemanticNode(
            new NodeRef("n5", ""),
            Role: "button",
            Name: "Activate plan",
            TestId: "toggle-zz9-r4-0"
        );
        var host = MakeHost([churned, Email]);

        var outcome = await Replay.ReplayTrace(
            host,
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Role = "button",
                    Name = "Activate plan",
                    TestId = "toggle-aa1-r0-0",
                },
            ]
        );

        Assert.True(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(["tap"], host.Calls);
    }

    [Fact]
    public async Task Absorbs_an_action_failure_as_divergence_never_as_a_step_failure()
    {
        var host = MakeHost(
            onAction: (name, _) =>
            {
                if (name == "tap")
                {
                    throw new AgentException("ACTION_FAILED", "element detached");
                }
            }
        );

        var outcome = await Replay.ReplayTrace(host, [new RecordedAction { Kind = "navigate", Url = "/" }, TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.ActionFailed, outcome.StopReason);
    }

    [Fact]
    public async Task Surfaces_an_unknown_commit_state_as_action_uncertain_with_the_action_named()
    {
        var host = MakeHost(
            onAction: (name, _) =>
            {
                if (name is "tap" or "dismissKeyboard")
                {
                    throw new EngineException(
                        EngineErrorCodes.ActionMayHaveCommitted,
                        "input may have reached the app"
                    );
                }
            }
        );

        var outcome = await Replay.ReplayTrace(host, [new RecordedAction { Kind = "navigate", Url = "/" }, TapUpgrade]);

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.ActionUncertain, outcome.StopReason);
        Assert.Equal("tap button \"Upgrade\"", outcome.UncertainAction);

        var edited = await Replay.ReplayTrace(
            host,
            [new RecordedAction { Kind = "dismissKeyboard", Summary = "hide keyboard" }]
        );
        Assert.Equal(ReplayHandOffReason.ActionUncertain, edited.StopReason);
        Assert.Equal("dismiss the keyboard", edited.UncertainAction);
    }

    [Fact]
    public async Task Rethrows_runtime_hard_stops_untouched()
    {
        var host = MakeHost(onAction: (_, _) => throw new AgentException("STEP_BUDGET_EXHAUSTED", "out of actions"));

        var error = await Assert.ThrowsAsync<AgentException>(() => Replay.ReplayTrace(host, [TapUpgrade]));

        Assert.Equal("STEP_BUDGET_EXHAUSTED", error.Code);
    }
}
