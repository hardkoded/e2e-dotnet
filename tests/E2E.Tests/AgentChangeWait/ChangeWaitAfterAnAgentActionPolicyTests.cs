// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentChangeWait;

/// <summary>
/// The decision half of upstream's <c>agent-change-wait.test.ts</c> (<c>describe('the change wait after an agent action')</c>):
/// <c>changeWaitAfter</c> alone. The upstream tests also time a cached replay and a live step against a fake engine that renders a
/// delayed "Saved" status; the document engine cannot render late or leave a state unreported, so those parts are not ported.
/// </summary>
public sealed class ChangeWaitAfterAnAgentActionPolicyTests
{
    private static SemanticNode Field(
        string role = "textbox",
        bool focused = false,
        bool? expanded = null,
        bool? readOnly = null
    ) =>
        new(
            new NodeRef("editor", ""),
            Role: role,
            Text: "release approved",
            States: new SemanticNodeStates(
                Focused: focused ? true : null,
                Expanded: expanded,
                Readonly: readOnly
            )
        );

    private static TimeSpan? WaitAfterPress(SemanticNode node, string key, bool replaying) =>
        SettlePolicy.ChangeWaitAfter(new RecordedAction { Kind = "press", Key = key }, node, replaying);

    [Theory]
    [InlineData("Shift+End")]
    [InlineData("ArrowLeft")]
    [InlineData("Control+Shift+ArrowLeft")]
    [InlineData("Home")]
    [InlineData("Control+a")]
    [InlineData("Meta+a")]
    public void Arms_none_during_replay_after_a_caret_key_on_the_focused_text_field(string key) =>
        Assert.Null(WaitAfterPress(Field(focused: true), key, replaying: true));

    [Fact]
    public void Arms_none_during_replay_after_a_caret_key_on_a_focused_search_field() =>
        Assert.Null(WaitAfterPress(Field("searchbox", focused: true), "End", replaying: true));

    [Fact]
    public void Still_arms_the_change_wait_during_replay_after_a_tap_on_a_button() =>
        Assert.NotNull(
            SettlePolicy.ChangeWaitAfter(
                new RecordedAction { Kind = "tap" },
                new SemanticNode(new NodeRef("save", ""), Role: "button", Name: "Save"),
                replaying: true
            )
        );

    [Theory]
    [InlineData("a submit key on the focused field", "textbox", true, null, null, "Enter")]
    [InlineData("a key that moves through suggestions", "textbox", true, null, null, "ArrowDown")]
    [InlineData("a key with Alt held, a browser's back", "textbox", true, null, null, "Alt+ArrowLeft")]
    [InlineData("select all with Shift held", "textbox", true, null, null, "Control+Shift+a")]
    [InlineData("a caret key on a field without focus", "textbox", false, null, null, "ArrowLeft")]
    [InlineData("a caret key on a combobox", "combobox", true, null, null, "ArrowLeft")]
    [InlineData("a caret key on a field that reports an expand state", "textbox", true, false, null, "ArrowLeft")]
    [InlineData("a caret key on a read-only field", "textbox", true, null, true, "ArrowLeft")]
    public void Still_arms_the_change_wait_during_replay_after(
        string _,
        string role,
        bool focused,
        bool? expanded,
        bool? readOnly,
        string key
    ) => Assert.NotNull(WaitAfterPress(Field(role, focused, expanded, readOnly), key, replaying: true));

    [Theory]
    [InlineData("ArrowRight")]
    [InlineData("Shift+ArrowRight")]
    [InlineData("Shift+End")]
    public void Still_arms_the_change_wait_in_a_live_agent_step_after_a_caret_key(string key) =>
        Assert.NotNull(WaitAfterPress(Field(focused: true), key, replaying: false));

    [Fact]
    public void Still_arms_the_change_wait_during_replay_after_a_tap_on_the_focused_field() =>
        Assert.NotNull(
            SettlePolicy.ChangeWaitAfter(new RecordedAction { Kind = "tap" }, Field(focused: true), replaying: true)
        );
}
