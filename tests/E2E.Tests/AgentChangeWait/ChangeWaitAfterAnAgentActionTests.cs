// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// <c>describe('the change wait after an agent action')</c> of <c>agent-change-wait.test.ts</c>. The tab-switch tests (<c>tabReplay</c>) are
/// not ported: the port's observation feed has no target-tab wait (<c>targetTab</c>).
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
    private static async Task ReplayAndSaveAsync(LateRenderingEngine engine, params RecordedAction[] actions)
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

    /// <summary>Runs one live step that observes, acts once, and observes again; returns the second look (upstream's <c>liveLookAfter</c>).</summary>
    private static async Task<ExecutorObservation> LiveLookAfterAsync(
        LateRenderingEngine engine,
        Func<IExecutorActions, Task> act
    )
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
        LateRenderingEngine engine,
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
