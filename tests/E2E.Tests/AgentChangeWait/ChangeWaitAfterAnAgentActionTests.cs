// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// <c>describe('the change wait after an agent action')</c> of <c>agent-change-wait.test.ts</c>.
/// </summary>
public sealed class ChangeWaitAfterAnAgentActionTests
{
    private static RecordedTarget EditorTarget(Field field) => new() { Role = field.Role, Text = "release approved" };

    private static RecordedAction Press(Field field, string key) =>
        new()
        {
            Kind = "press",
            Summary = $"press \"{key}\"",
            Role = field.Role,
            Text = "release approved",
            Key = key,
        };

    /// <summary>Replays the actions followed by a tap on Save and verifies the Done anchor (upstream's <c>replayAndSave</c>).</summary>
    private static async Task ReplayAndSaveAsync(IEngine engine, params RecordedAction[] actions)
    {
        var entry = new CacheEntry
        {
            Route = LateRenderingEngine.EditorRoute,
            EndRoute = LateRenderingEngine.EditorRoute,
            Actions =
            [
                .. actions,
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap button \"Save\"",
                    Role = "button",
                    Name = "Save",
                },
            ],
            Appeared = [new RecordedTarget { Role = "status", Text = "Done" }],
            Summary = "done",
            RecordedBy = "test",
        };
        var executor = new TestExecutor("test", (_, _) =>
            throw new InvalidOperationException("expected cached replay to finish without invoking the live executor")
        );
        await using var session = await StartAsync(engine, executor, new ServedTraceCache(entry), CacheMode.ReadOnly);
        await session.Context.Agent.ActAsync("edit the document");
    }

    /// <summary>Replays <paramref name="first"/> followed by a tap on Save through the trace cache (upstream's <c>replayAfter</c>).</summary>
    private static async Task<(long BetweenMs, bool SawSaved)> ReplayAfterAsync(
        LateRenderingEngine fake,
        RecordedAction first
    )
    {
        await ReplayAndSaveAsync(fake, first);
        return (fake.BetweenMs, fake.SawSavedBeforeFollowUp);
    }

    /// <summary>The same Save button exists on every tab. Only the active tab tells them apart (upstream's <c>tabReplay</c>).</summary>
    private static async Task<int> TabReplayAsync(
        int? initial,
        IReadOnlyList<int?> observed,
        bool popup = false,
        bool live = false,
        IReadOnlyList<int>? counts = null,
        bool loading = false
    )
    {
        var engine = new TabReplayEngine(initial, observed, popup, counts, loading);
        if (live)
        {
            await LiveLookAfterAsync(engine, actions => actions.SwitchTabAsync(2));
        }
        else
        {
            List<RecordedAction> actions = [];
            if (popup)
            {
                actions.Add(
                    new RecordedAction
                    {
                        Kind = "tap",
                        Summary = "tap Open",
                        Role = "button",
                        Name = "Open",
                    }
                );
                actions.Add(
                    new RecordedAction
                    {
                        Kind = "switchTab",
                        Tab = 2,
                        Summary = "switch to tab 3",
                    }
                );
            }
            actions.Add(
                new RecordedAction
                {
                    Kind = "switchTab",
                    Tab = 1,
                    Summary = "switch to tab 2",
                }
            );
            await ReplayAndSaveAsync(engine, [.. actions]);
        }
        return engine.Captures;
    }

    /// <summary>Runs one live step that observes, acts once, and observes again; returns the second look (upstream's <c>liveLookAfter</c>).</summary>
    private static async Task<ExecutorObservation> LiveLookAfterAsync(IEngine engine, Func<IExecutorActions, Task> act)
    {
        ExecutorObservation? after = null;
        var executor = new TestExecutor("test", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            await act(context.Actions);
            after = await context.ObserveAsync(cancellationToken: token);
            return new StepVerdict(StepVerdictStatus.Passed, "done");
        });
        await using var session = await StartAsync(engine, executor, null, CacheMode.Off);
        await session.Context.Agent.ActAsync("edit the document");
        return after ?? throw new InvalidOperationException("the step never looked after its action");
    }

    private static async Task<E2ESession> StartAsync(
        IEngine engine,
        IStepExecutor executor,
        IStepCache? cache,
        CacheMode mode
    )
    {
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(engine),
                AgentExecutor = executor,
                BaseUrl = "https://fixture.test",
                Cache = cache,
                CacheMode = mode,
                CacheEnabled = cache is not null,
                TestTitle = "the change wait after an agent action",
            }
        );
        try
        {
            await session.Context.Screen.NavigateAsync(LateRenderingEngine.EditorRoute);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    [Fact]
    public async Task Ends_the_replay_wait_after_two_matching_captures_on_the_requested_tab_despite_an_unchanged_tree()
    {
        Assert.Equal(2, await TabReplayAsync(0, [1]));
    }

    [Fact]
    public async Task Preserves_a_pending_render_from_a_tap_across_a_popup_switch_and_return()
    {
        Assert.True(await TabReplayAsync(null, [1], popup: true) >= 6);
    }

    [Fact]
    public async Task Preserves_the_wait_for_an_earlier_action_even_across_a_switch_to_a_different_known_tab()
    {
        Assert.True(await TabReplayAsync(0, [1], popup: true) >= 6);
    }

    [Fact]
    public async Task Keeps_waiting_when_the_starting_tab_was_unknown()
    {
        Assert.True(await TabReplayAsync(null, [1]) >= 6);
    }

    [Fact]
    public async Task Keeps_waiting_after_a_live_tab_switch()
    {
        Assert.True(await TabReplayAsync(0, [1], live: true) >= 6);
    }

    [Fact]
    public async Task Requires_the_original_tab_count_to_hold_for_both_captures()
    {
        Assert.Equal(4, await TabReplayAsync(0, [1], counts: [2, 2, 3, 3]));
    }

    [Fact]
    public async Task Does_not_count_a_transitional_document_as_the_new_tab_settling()
    {
        Assert.Equal(4, await TabReplayAsync(0, [1], loading: true));
    }

    [Fact]
    public async Task Waits_for_the_requested_tab_to_hold_after_a_delayed_switch_and_a_transient_match()
    {
        Assert.Equal(5, await TabReplayAsync(0, [0, 1, 2, 1, 1]));
    }

    public static TheoryData<string, int?, int?> KeepsWaitingAfterCases =>
        new()
        {
            { "a no-op switch to the active tab", 1, 1 },
            { "a switch to a different tab than requested", 0, 2 },
            { "a missing tab report", 0, null },
        };

    [Theory]
    [MemberData(nameof(KeepsWaitingAfterCases))]
    public async Task Keeps_waiting_for_a_delayed_render_after(string _, int? initial, int? active)
    {
        Assert.True(await TabReplayAsync(initial, [active]) >= 6);
    }

    [Theory]
    [InlineData("Shift+End")]
    [InlineData("ArrowLeft")]
    [InlineData("Control+Shift+ArrowLeft")]
    [InlineData("Home")]
    [InlineData("Control+a")]
    [InlineData("Meta+a")]
    public async Task Arms_none_during_replay_after_a_key_on_the_focused_text_field_which_changed_nothing(string key)
    {
        var field = new Field(Focused: true);
        var (betweenMs, _) = await ReplayAfterAsync(new LateRenderingEngine(field, _ => false), Press(field, key));
        Assert.True(betweenMs < 1_000, $"the follow-up waited {betweenMs} ms");
    }

    [Fact]
    public async Task Arms_none_during_replay_after_a_caret_key_on_a_focused_search_field_which_changed_nothing()
    {
        var field = new Field("searchbox", Focused: true);
        var (betweenMs, _) = await ReplayAfterAsync(new LateRenderingEngine(field, _ => false), Press(field, "End"));
        Assert.True(betweenMs < 1_000, $"the follow-up waited {betweenMs} ms");
    }

    [Fact]
    public async Task Still_waits_during_replay_for_a_delayed_render_after_a_tap_on_a_button()
    {
        var (_, sawSaved) = await ReplayAfterAsync(
            new LateRenderingEngine(new Field(Focused: true), action => action is LocatorAction.Tap),
            new RecordedAction
            {
                Kind = "tap",
                Summary = "tap button \"Save\"",
                Role = "button",
                Name = "Save",
            }
        );
        Assert.True(sawSaved);
    }

    public static TheoryData<string, bool, string, bool?, bool, string> StillWaitsCases =>
        new()
        {
            { "a submit key on the focused field", true, "textbox", null, false, "Enter" },
            { "a key that moves through suggestions", true, "textbox", null, false, "ArrowDown" },
            { "a key with Alt held, a browser's back", true, "textbox", null, false, "Alt+ArrowLeft" },
            { "select all with Shift held", true, "textbox", null, false, "Control+Shift+a" },
            { "a caret key on a field without focus", false, "textbox", null, false, "ArrowLeft" },
            { "a caret key on a combobox", true, "combobox", null, false, "ArrowLeft" },
            { "a caret key on a field that reports an expand state", true, "textbox", false, false, "ArrowLeft" },
            { "a caret key on a read-only field", true, "textbox", null, true, "ArrowLeft" },
        };

    [Theory]
    [MemberData(nameof(StillWaitsCases))]
    public async Task Still_waits_during_replay_for_a_delayed_render_after(
        string _,
        bool focused,
        string role,
        bool? expanded,
        bool readOnly,
        string key
    )
    {
        var field = new Field(role, focused, expanded, readOnly);
        var (_, sawSaved) = await ReplayAfterAsync(
            new LateRenderingEngine(field, action => action is LocatorAction.Press),
            Press(field, key)
        );
        Assert.True(sawSaved);
    }

    [Fact]
    public async Task Still_waits_during_replay_for_a_delayed_render_after_a_tap_on_the_focused_field_where_a_device_may_open_its_edit_menu()
    {
        var field = new Field(Focused: true);
        var (_, sawSaved) = await ReplayAfterAsync(
            new LateRenderingEngine(field, action => action is LocatorAction.Tap),
            new RecordedAction
            {
                Kind = "tap",
                Summary = "tap editor",
                Role = field.Role,
                Text = "release approved",
            }
        );
        Assert.True(sawSaved);
    }

    [Theory]
    [InlineData("ArrowRight")]
    [InlineData("Shift+ArrowRight")]
    [InlineData("Shift+End")]
    public async Task Still_waits_in_a_live_agent_step_for_a_delayed_render_after_a_key_on_a_focused_text_field(
        string key
    )
    {
        var after = await LiveLookAfterAsync(
            new LateRenderingEngine(new Field(Focused: true), action => action is LocatorAction.Press),
            actions => actions.PressAsync(new ExecutorTarget("editor"), key)
        );
        Assert.Contains("Saved", after.Text);
    }

    [Fact]
    public async Task Still_waits_in_a_live_agent_step_for_a_delayed_render_after_a_tap_on_a_button()
    {
        var after = await LiveLookAfterAsync(
            new LateRenderingEngine(new Field(Focused: true), action => action is LocatorAction.Tap),
            actions => actions.TapAsync(new ExecutorTarget("save"))
        );
        Assert.Contains("Saved", after.Text);
    }
}
