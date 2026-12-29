// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePerform.EnginePerformHelpers;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EnginePerform;

/// <summary>
/// Upstream's <c>describe('perform')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-perform.test.ts</c>.
/// </summary>
public sealed class PerformTests : HarnessTestBase
{
    private static Node TextField(string label, string value, bool focused, double y, bool? enabled = null)
    {
        return new("TextField")
        {
            Depth = 1,
            Label = label,
            Value = value,
            Focused = focused,
            Enabled = enabled,
            Rect = new Rect(0, y, 390, 44),
        };
    }

    [Fact]
    public async Task Maps_every_supported_action_onto_one_agent_device_command()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        h.Fake.Respond("snapshot", () => airplane.Snapshot);
        h.Fake.Respond("tap", args =>
        {
            airplane.Press(args);
            return null;
        });
        await h.OpenHandleAsync();
        var op = Harness.Operation();
        var snapshot = await h.Handle.Observe!(null, op);
        var root = snapshot.Root;
        var about = EngineHelpers.Named(root, "About");
        var toggle = EngineHelpers.Named(root, "Airplane Mode");
        var search = EngineHelpers.Named(root, "Search");
        var scroller = EngineHelpers.Named(root, "Scroller");
        var back = EngineHelpers.Named(root, "Back");
        var before = h.Fake.Calls.Count;
        async Task Run(SemanticNode node, LocatorAction action) =>
            await clock.DriveAsync(h.Handle.Perform!(node.Ref, action, op));
        await Run(about, new LocatorAction.Tap());
        await Run(about, new LocatorAction.DoubleTap());
        await Run(about, new LocatorAction.MultiTap(3));
        await Run(about, new LocatorAction.LongPress(TimeSpan.FromMilliseconds(900)));
        await Run(about, new LocatorAction.LongPress());
        await Run(search, new LocatorAction.Focus());
        await Run(about, new LocatorAction.Hover());
        await Run(search, new LocatorAction.Fill("blue"));
        await Run(search, new LocatorAction.Clear());
        await Run(toggle, new LocatorAction.Uncheck());
        await Run(toggle, new LocatorAction.Check());
        await Run(search, new LocatorAction.Press("Enter"));
        await Run(search, new LocatorAction.Press("a"));
        await Run(search, new LocatorAction.Press("Space"));
        await Run(scroller, new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)));
        await clock.DriveAsync(
            h.Handle.Perform!(
                root.Ref,
                new LocatorAction.Swipe(ScrollDirection.Up, 0.65, TimeSpan.FromMilliseconds(150)),
                op
            )
        );
        await Run(about, new LocatorAction.DragTo(back.Ref));
        AssertSent(
            h.Fake,
            before,
            """
            [
              ["tap","About"],
              ["multiTap","About",{"count":2}],
              ["multiTap","About",{"count":3}],
              ["longPress","About",{"durationMs":900}],
              ["longPress","About",{"durationMs":1000}],
              ["tap","Search"],
              ["hover",{"x":195,"y":142}],
              ["fill","Search",{"text":"blue","sensitive":false}],
              ["fill","Search",{"text":"","sensitive":false}],
              ["tap","Airplane Mode"],
              ["tap","Search"],
              ["pressKey",{"key":"Enter"}],
              ["tap","Search"],
              ["typeText",{"text":"a","sensitive":false}],
              ["tap","Search"],
              ["typeText",{"text":" ","sensitive":false}],
              ["swipe",{"from":{"x":195,"y":620},"to":{"x":195,"y":420},"durationMs":400}],
              ["swipe",{"from":{"x":195,"y":211},"to":{"x":195,"y":759.6},"durationMs":150}],
              ["drag","About",{"from":{"x":195,"y":142},"to":{"x":195,"y":69},"holdMs":600,"durationMs":500}]
            ]
            """
        );
        var tap = Assert.IsType<TapParams>(h.Fake.Of("tap", before)[0][0]);
        Assert.Equal(new Point(195, 142), tap.Point);
        Assert.Equal("Cell", tap.Target!.Role);
        Assert.Equal("ABOUT", tap.Target.Identifier);
        Assert.Equal("About", tap.Target.Label);
        Assert.Equal(new Rect(0, 120, 390, 44), tap.Target.Rect);
        Assert.NotEmpty(h.Fake.Of("settle", before));
        Assert.All(h.Fake.Calls.Skip(before), call => Assert.True(call.Signal.CanBeCanceled));
    }

    [Fact]
    public async Task Refuses_a_multiTap_above_agent_devices_200_presses_before_any_wait_or_device_call_and_sends_200()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        var before = h.Fake.Calls.Count;
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.MultiTap(201), Harness.TestCall()))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains("at most 200", error.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Calls.Skip(before));
        await clock.DriveAsync(Perform(h, about, new LocatorAction.MultiTap(200), Harness.Operation()));
        AssertSent(h.Fake, before, """[["multiTap","About",{"count":200}]]""");
    }

    [Theory]
    [InlineData("Enter", "pressKey")]
    [InlineData("a", "typeText")]
    public async Task Sends_a_key_to_a_focused_field_without_tapping_it_first(string key, string method)
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Label == "Search" ? node with { Focused = true } : node
                    ),
                ],
            }
        );
        await h.OpenHandleAsync();
        var search = await EngineHelpers.Observed(h, "Search");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, search, new LocatorAction.Press(key), Harness.Operation()));
        Assert.Equal([method], h.Fake.Steps(before));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sends_no_Backspace_to_one_that_was_never_focused_or_one_an_earlier_read_showed_focused_when_a_tap_leaves_the_focus_on_another_field(
        bool wasFocused
    )
    {
        var clock = new FakeClock();
        var focused = wasFocused ? "Code" : "Search";
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () =>
            Snapshot([
                new("Application") { Depth = 0 },
                TextField("Search", "abc", focused == "Search", 100),
                TextField("Code", "abc", focused == "Code", 160),
            ])
        );
        await h.OpenHandleAsync();
        var code = await EngineHelpers.Observed(h, "Code");
        focused = "Search";
        clock.Advance(1_000);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, code, new LocatorAction.Press("Backspace"), Harness.Operation()))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("another field has it, so the key was not sent", failure.Message, StringComparison.Ordinal);
        AssertSent(h.Fake, before, """[["tap","Code"]]""");

        h.Fake.Respond("tap", _ =>
        {
            focused = "Code";
            return null;
        });
        await clock.DriveAsync(Perform(h, code, new LocatorAction.Press("Backspace"), Harness.Operation()));
        var sent = SentJson(h.Fake, before);
        Assert.True(
            System.Text.Json.Nodes.JsonNode.DeepEquals(
                System.Text.Json.Nodes.JsonNode.Parse(sent),
                System.Text.Json.Nodes.JsonNode.Parse(
                    """[["tap","Code"],["tap","Code"],["pressKey",{"key":"Backspace"}]]"""
                )
            ),
            sent
        );
    }

    [Fact]
    public async Task Refuses_Backspace_on_a_control_that_is_not_a_text_field_so_it_cannot_delete_from_the_field_that_kept_focus()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () =>
            Snapshot([
                new("Application") { Depth = 0 },
                TextField("Search", "abc", true, 100),
                new("Button") { Depth = 1, Label = "Done" },
            ])
        );
        await h.OpenHandleAsync();
        var done = await EngineHelpers.Observed(h, "Done");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, done, new LocatorAction.Press("Backspace"), Harness.Operation()))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains("Backspace needs an enabled, editable field", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("typeText", h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("a disabled textbox", "TextField", false, null)]
    [InlineData("a read-only textbox", "android.widget.EditText", null, false)]
    public async Task Refuses_Backspace_on_a_disabled_or_read_only_textbox_which_a_tap_cannot_focus(
        string name,
        string role,
        bool? enabled,
        bool? editable
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                TextField("Search", "abc", true, 100),
                new(role)
                {
                    Depth = 1,
                    Label = "Code",
                    Value = "42",
                    Enabled = enabled,
                    Editable = editable,
                },
            ]));
        await h.OpenHandleAsync();
        var code = await EngineHelpers.Observed(h, "Code");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, code, new LocatorAction.Press("Backspace"), Harness.Operation()))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains($"is {name}", failure.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("a searchbox", "searchbox")]
    [InlineData("an editable combobox", "android.widget.Spinner")]
    public async Task Taps_a_searchbox_or_an_editable_combobox_before_Backspace_as_it_does_a_textbox(
        string name,
        string role
    )
    {
        Assert.NotEmpty(name);
        var clock = new FakeClock();
        var focused = false;
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                new(role)
                {
                    Depth = 1,
                    Label = "Find",
                    Value = "abc",
                    Editable = true,
                    Focused = focused,
                },
            ]));
        h.Fake.Respond("tap", _ =>
        {
            focused = true;
            return null;
        });
        await h.OpenHandleAsync();
        var find = await EngineHelpers.Observed(h, "Find");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, find, new LocatorAction.Press("Backspace"), Harness.Operation()));
        Assert.Equal(["tap", "snapshot", "pressKey"], h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("filled", "Grace", false)]
    [InlineData("empty, over its placeholder", null, true)]
    public async Task Taps_an_unclassified_iOS_element_that_fill_takes_before_Enter_and_refuses_Backspace_on_it(
        string name,
        string? value,
        bool placeholder
    )
    {
        Assert.NotEmpty(name);
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        IReadOnlyList<Node> nodes = placeholder
            ?
            [
                new("Application") { Depth = 0 },
                new("Other")
                {
                    Depth = 1,
                    Label = "Account",
                    Value = value,
                },
                new("StaticText") { Depth = 2, Label = "Ada Lovelace" },
            ]
            :
            [
                new("Application") { Depth = 0 },
                new("Other")
                {
                    Depth = 1,
                    Label = "Account",
                    Value = value,
                },
            ];
        h.Fake.Respond("snapshot", () => Snapshot(nodes));
        await h.OpenHandleAsync();
        var account = await EngineHelpers.Observed(h, "Account");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, account, new LocatorAction.Press("Enter"), Harness.Operation()));
        Assert.Equal(["tap", "snapshot", "pressKey"], h.Fake.Steps(before));
        before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, account, new LocatorAction.Press("Backspace"), Harness.Operation()))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains("use fill() or clear()", failure.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Steps(before));
    }

    [Fact]
    public async Task Presses_Enter_on_a_picker_combobox_where_focus_already_is_without_tapping_it_open()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                new("android.widget.Spinner")
                {
                    Depth = 1,
                    Label = "Country",
                    Value = "Poland",
                },
            ]));
        await h.OpenHandleAsync();
        var country = await EngineHelpers.Observed(h, "Country");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, country, new LocatorAction.Press("Enter"), Harness.Operation()));
        Assert.Equal(["pressKey"], h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("Android", "android.widget.EditText", null)]
    [InlineData("unclassified iOS", "Other", "Grace")]
    public async Task Refuses_a_character_Space_and_Enter_on_a_disabled_field_without_focus_so_none_reaches_the_field_that_kept_focus(
        string platform,
        string role,
        string? value
    )
    {
        Assert.NotEmpty(platform);
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                TextField("Search", "abc", true, 100),
                new(role)
                {
                    Depth = 1,
                    Label = "Code",
                    Value = value ?? "42",
                    Enabled = false,
                },
            ]));
        await h.OpenHandleAsync();
        var code = await EngineHelpers.Observed(h, "Code");
        var before = h.Fake.Calls.Count;
        foreach (var key in new[] { "a", "Enter", "Space" })
        {
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                clock.DriveAsync(Perform(h, code, new LocatorAction.Press(key), Harness.Operation()))
            );
            Assert.Equal("NOT_ACTIONABLE", failure.Code);
            Assert.Contains(", which a tap does not focus", failure.Message, StringComparison.Ordinal);
        }
        Assert.Empty(h.Fake.Steps(before));
    }

    [Fact]
    public async Task Sends_Enter_on_a_disabled_button_to_the_focused_field_as_before_since_it_is_no_field()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                TextField("Search", "abc", true, 100),
                new("Button")
                {
                    Depth = 1,
                    Label = "Done",
                    Enabled = false,
                },
            ]));
        await h.OpenHandleAsync();
        var done = await EngineHelpers.Observed(h, "Done");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, done, new LocatorAction.Press("Enter"), Harness.Operation()));
        Assert.Equal(["pressKey"], h.Fake.Steps(before));
    }

    [Fact]
    public async Task Sends_Enter_to_a_disabled_field_that_already_holds_focus_as_before()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                new("TextField")
                {
                    Depth = 1,
                    Label = "Code",
                    Value = "42",
                    Enabled = false,
                    Focused = true,
                },
            ]));
        await h.OpenHandleAsync();
        var code = await EngineHelpers.Observed(h, "Code");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, code, new LocatorAction.Press("Enter"), Harness.Operation()));
        Assert.Equal(["pressKey"], h.Fake.Steps(before));
    }

    [Theory]
    [InlineData("Enter", "pressKey", """{"key":"Enter"}""")]
    [InlineData("Backspace", "pressKey", """{"key":"Backspace"}""")]
    [InlineData("Space", "typeText", """{"text":" ","sensitive":false}""")]
    [InlineData("a", "typeText", """{"text":"a","sensitive":false}""")]
    public async Task Presses_a_key_on_the_focused_field_through_the_method_agent_device_takes_for_it(
        string key,
        string method,
        string args
    )
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await h.Handle.Keyboard!.Press!(new EnginePressOptions(key), Harness.Operation());
        AssertSent(h.Fake, before, $"[[\"{method}\",{args}]]");
    }

    [Theory]
    [InlineData("ArrowLeft")]
    [InlineData("Shift+Backspace")]
    public async Task Refuses_a_key_on_the_focused_field_before_any_device_call(string key)
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Keyboard!.Press!(new EnginePressOptions(key), Harness.Operation())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Presses_the_innermost_control_even_when_the_row_ref_is()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var switches = new Toggling(
            [
                new("Application") { Depth = 0 },
                new("Switch")
                {
                    Depth = 1,
                    Label = "Haptic Feedback",
                    Value = "1",
                },
                new("Button") { Depth = 2, Label = "Haptic Feedback" },
                new("Switch") { Depth = 2, Value = "1" },
                new("Switch")
                {
                    Depth = 1,
                    Label = "Sound",
                    Value = "0",
                },
            ],
            new Dictionary<string, int[]> { ["Switch"] = [1, 3], ["Sound"] = [4] }
        );
        h.Fake.Respond("snapshot", () => switches.Snapshot);
        h.Fake.Respond("tap", args =>
        {
            switches.Press(args);
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var haptic = EngineHelpers.Named(snapshot.Root, "Haptic Feedback");
        var sound = EngineHelpers.Named(snapshot.Root, "Sound");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, haptic, new LocatorAction.Uncheck()));
        await clock.DriveAsync(Perform(h, haptic, new LocatorAction.Tap()));
        await clock.DriveAsync(Perform(h, sound, new LocatorAction.Check()));
        await clock.DriveAsync(Perform(h, haptic, new LocatorAction.Check()));
        var located = await h.Handle.Locate!(
            new LocatorExpression
            {
                Kind = "role",
                Role = "switch",
                Value = TextMatch.FromString("Haptic Feedback"),
                Exact = true,
            },
            Harness.Operation()
        );
        await clock.DriveAsync(Perform(h, located[0], new LocatorAction.Uncheck()));
        Assert.Equal(["Switch", "Switch", "Sound", "Switch"], TapTargets(h, before));
    }

    [Fact]
    public async Task Refuses_to_uncheck_a_checked_radio_without_pressing_it_and_checks_it_as_any_toggle()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var medium = false;
        h.Fake.Respond("snapshot", () => Snapshot([
                new("Application") { Depth = 0 },
                new("Other")
                {
                    Depth = 1,
                    Label = "Small",
                    Value = "radio button, checked",
                    RoleDescription = "radio button",
                    Checked = Checked.True,
                    Rect = new Rect(0, 100, 100, 44),
                },
                new("Other")
                {
                    Depth = 1,
                    Label = "Medium",
                    Value = $"radio button, {(medium ? "checked" : "unchecked")}",
                    RoleDescription = "radio button",
                    Checked = medium ? Checked.True : Checked.False,
                    Rect = new Rect(100, 100, 100, 44),
                },
            ]));
        h.Fake.Respond("tap", _ =>
        {
            medium = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, EngineHelpers.Named(snapshot.Root, "Small"), new LocatorAction.Uncheck()))
        );
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Contains("uncheck cannot clear a radio button", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("tap", h.Fake.Methods());
        await clock.DriveAsync(Perform(h, EngineHelpers.Named(snapshot.Root, "Medium"), new LocatorAction.Uncheck()));
        Assert.DoesNotContain("tap", h.Fake.Methods());
        await clock.DriveAsync(Perform(h, EngineHelpers.Named(snapshot.Root, "Medium"), new LocatorAction.Check()));
        Assert.Equal(["Medium"], TapTargets(h));
    }

    [Theory]
    [InlineData("test")]
    [InlineData("agent")]
    public async Task Unchecks_and_checks_again_through_the_ref_an_earlier_test_or_agent_action_already_flipped(
        string origin
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        h.Fake.Respond("snapshot", () => airplane.Snapshot);
        h.Fake.Respond("tap", args =>
        {
            airplane.Press(args);
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var given = origin == "agent" ? Harness.Operation() : Harness.TestCall();
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), given));
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), given));
        Assert.Single(h.Fake.Of("tap"));
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Uncheck(), given));
        Assert.Equal(2, h.Fake.Of("tap").Count);
        Assert.Equal("0", airplane.Nodes[6].Value);
    }

    [Fact]
    public async Task Fails_a_check_whose_press_the_toggle_ignores_once_the_budget_ends_without_pressing_again()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(400)))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("its checked state did not change", failure.Message, StringComparison.Ordinal);
        Assert.Single(h.Fake.Of("tap"));
        Assert.True(h.Fake.Of("snapshot").Count > 2);
    }

    [Fact]
    public async Task Reads_once_more_in_the_last_stretch_of_the_budget_so_a_toggle_that_flips_late_still_counts_as_checked()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        var pressed = false;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            if (!pressed)
            {
                return airplane.Snapshot;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(40), clock, CancellationToken.None);
            return airplane.Snapshot;
        });
        h.Fake.Respond("tap", args =>
        {
            pressed = true;
            _ = FlipLaterAsync();
            return null;
        });
        async Task FlipLaterAsync()
        {
            await Task.Delay(TimeSpan.FromMilliseconds(225), clock, CancellationToken.None);
            airplane.Press(
                new TapParams
                {
                    Point = new Point(0, 0),
                    Target = new NodeTarget
                    {
                        Role = "Switch",
                        Label = "Airplane Mode",
                        Rect = new Rect(0, 0, 0, 0),
                    },
                }
            );
        }
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(300)));
    }

    [Fact]
    public async Task Checks_from_a_test_without_settling_the_tap_then_reads_the_toggle_back()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        h.Fake.Respond("snapshot", () => airplane.Snapshot);
        h.Fake.Respond("tap", args =>
        {
            airplane.Press(args);
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var before = h.Fake.Calls.Count;
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Harness.TestCall()));
        Assert.Equal(["tap", "snapshot"], h.Fake.Methods(before));
    }

    [Fact]
    public async Task Counts_a_check_that_fails_as_unchanged_as_an_action_so_the_next_control_waits_out_the_transition_from_its_tap()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 5_000, Time = clock });
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        clock.Advance(6_000);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(300)))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        h.Fake.Respond("snapshot", () =>
            Settings([.. ScreenHelpers.SettingsNodes, EngineDevice.EngineDeviceHelpers.Submit()])
        );
        var startedAt = clock.GetUtcNow();
        var submit = await EngineHelpers.Observed(h, "Submit");
        await clock.DriveAsync(Perform(h, submit, new LocatorAction.Tap(), Harness.TestCall()));
        Assert.True(clock.GetUtcNow() - startedAt >= TimeSpan.FromMilliseconds(4_000));
    }

    [Fact]
    public async Task Does_not_read_a_truncated_capture_without_the_toggle_as_the_control_being_replaced()
    {
        var clock = new FakeClock();
        var withoutAirplane = WithoutAirplane();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        var pressed = false;
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            if (!pressed)
            {
                return airplane.Snapshot;
            }

            reads++;
            return reads == 1 ? Settings(withoutAirplane, truncated: true) : Settings(ScreenHelpers.SettingsNodes);
        });
        h.Fake.Respond("tap", args =>
        {
            pressed = true;
            airplane.Press(args);
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var performed = Perform(h, toggle, new LocatorAction.Check(), Operation(1_000));
        var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(performed));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.True(reads > 1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Counts_a_toggle_gone_at_any_read_after_the_press_as_done_since_nothing_can_confirm_it(
        int readsBeforeGone
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            if (!pressed)
            {
                return ScreenHelpers.SettingsSnapshot;
            }

            reads++;
            return reads > readsBeforeGone ? Settings(WithoutAirplane()) : ScreenHelpers.SettingsSnapshot;
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Harness.Operation()));
    }

    [Fact]
    public async Task Follows_the_toggle_that_was_tapped_not_a_sibling_that_still_carries_the_old_label()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        IReadOnlyList<Node> Rows(bool first) =>
            [.. WithoutAirplane(), SwitchRow(first ? "On" : "Off", 170, first ? "1" : "0"), SwitchRow("Off", 700, "0")];
        var pressed = false;
        h.Fake.Respond("snapshot", () => Settings(Rows(pressed)));
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        await clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), Operation(1_000)));
        Assert.Single(h.Fake.Of("tap"));
    }

    [Fact]
    public async Task Follows_a_toggle_that_reads_the_new_label_while_another_toggle_already_shows_it()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. WithoutAirplane(),
                SwitchRow(pressed ? "On" : "Off", 170, pressed ? "1" : "0"),
                SwitchRow("On", 400, "1"),
                SwitchRow("Off", 700, "0"),
            ])
        );
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        await clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), Operation(1_000)));
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("reordered")]
    public async Task Does_not_read_a_sibling_that_moved_into_the_tapped_switchs_bounds_as_the_control(string name)
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        IReadOnlyList<Node> after =
            name == "removed"
                ? [SwitchRow("Bluetooth", 170, "0"), SwitchRow("Cellular", 214, "0")]
                : [SwitchRow("Bluetooth", 170, "0"), SwitchRow("Wi-Fi", 214, "1")];
        IReadOnlyList<Node> first =
        [
            SwitchRow("Wi-Fi", 170, "0"),
            SwitchRow("Bluetooth", 214, "0"),
            SwitchRow("Cellular", 258, "0"),
        ];
        var pressed = false;
        h.Fake.Respond("snapshot", () => Settings([.. WithoutAirplane(), .. pressed ? after : first]));
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Wi-Fi");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(1_000)));
    }

    [Fact]
    public async Task Reports_an_unchanged_toggle_when_the_deadline_cuts_off_a_later_read()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            if (!pressed)
            {
                return ScreenHelpers.SettingsSnapshot;
            }

            if (++reads == 1)
            {
                return ScreenHelpers.SettingsSnapshot;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), clock, CancellationToken.None);
            return ScreenHelpers.SettingsSnapshot;
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), TestCall(400)))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message, StringComparison.Ordinal);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", cause.Code);
    }

    [Fact]
    public async Task Passes_a_tapped_switch_the_tap_removed_while_another_one_with_its_name_stays()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. WithoutAirplane(),
                SwitchRow("Complete", 170, "0"),
                .. pressed ? [] : new[] { SwitchRow("Complete", 214, "0") },
            ])
        );
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var second = EngineHelpers.Walk(snapshot.Root).Where(node => node.Role == "switch").ElementAt(1);
        await clock.DriveAsync(Perform(h, second, new LocatorAction.Check(), Operation(1_000)));
    }

    [Fact]
    public async Task Fails_a_switch_that_ignores_the_tap_after_a_lookalike_left_during_the_transition_before_it()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 500, Time = clock });
        var collapsed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. WithoutAirplane(),
                SwitchRow("Complete", 170, "0"),
                .. collapsed ? [] : new[] { SwitchRow("Complete", 214, "0") },
            ])
        );
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        collapsed = true;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), TestCall(1_500)))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["Complete"], TapTargets(h));
    }

    [Fact]
    public async Task Follows_a_toggle_with_a_test_id_whose_label_and_bounds_change_with_its_state()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            if (pressed)
            {
                reads++;
            }

            return Settings([
                .. ScreenHelpers.SettingsNodes.Select(node =>
                {
                    if (node.Label != "Airplane Mode")
                    {
                        return node;
                    }

                    var tagged = node with { Identifier = "airplane" };
                    return pressed && reads > 1
                        ? tagged with
                        {
                            Label = "On",
                            Value = "1",
                            Rect = new Rect(0, 100, 80, 44),
                        }
                        : tagged;
                }),
            ]);
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(1_000)));
        Assert.True(reads > 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("done-row")]
    public async Task Passes_when_the_first_of_two_same_named_rows_is_removed_and_the_second_moves_up_into_its_bounds(
        string? identifier
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. WithoutAirplane(),
                .. pressed
                    ? new[] { SwitchRow("Done", 170, "0", identifier) }
                    : new[] { SwitchRow("Done", 170, "0", identifier), SwitchRow("Done", 214, "0", identifier) },
            ])
        );
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        await clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), Operation(1_000)));
    }

    [Theory]
    [InlineData("reordered")]
    [InlineData("refilled")]
    public async Task Passes_when_same_named_rows_reorder_or_a_list_refills_since_lookalikes_confirm_nothing(
        string name
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        IReadOnlyList<Node> initial =
        [
            SwitchRow("Done", 170, "0"),
            SwitchRow("Done", 214, "0"),
            SwitchRow("Done", 258, "0"),
        ];
        IReadOnlyList<Node> after =
            name == "reordered" ? [SwitchRow("Done", 170, "0"), SwitchRow("Done", 214, "1")] : initial;
        var pressed = false;
        h.Fake.Respond("snapshot", () => Settings([.. WithoutAirplane(), .. pressed ? after : initial]));
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        await clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), Operation(1_000)));
    }

    [Fact]
    public async Task Passes_a_test_id_that_turns_up_twice_after_the_tap_since_the_first_copy_may_be_another_row()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
        {
            var nodes = ScreenHelpers
                .SettingsNodes.Select(node =>
                    node.Label == "Airplane Mode" ? node with { Identifier = "airplane" } : node
                )
                .ToList();
            if (pressed)
            {
                nodes.Add(nodes.First(node => node.Identifier == "airplane"));
            }

            return Settings(nodes);
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(1_000)));
    }

    [Theory]
    [InlineData("refilled")]
    [InlineData("navigated")]
    public async Task Passes_a_lone_switch_that_moves_while_a_same_named_one_appears_at_its_old_bounds_or_that_a_tap_navigates_away_from(
        string name
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        IReadOnlyList<Node> after =
            name == "refilled"
                ? [SwitchRow("Done", 400, "1"), SwitchRow("Done", 170, "0")]
                : [SwitchRow("Done", 300, "0")];
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([.. WithoutAirplane(), .. pressed ? after : new[] { SwitchRow("Done", 170, "0") }])
        );
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Done");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(1_000)));
    }

    [Fact]
    public async Task Reads_a_toggle_with_a_test_id_that_was_renamed_but_stayed_off_as_unchanged_not_as_already_replaced()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var pressed = false;
        h.Fake.Respond("snapshot", () =>
            Settings([
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Label == "Airplane Mode"
                        ? node with
                        {
                            Identifier = "airplane",
                            Label = pressed ? "Airplane Mode (connecting)" : node.Label,
                        }
                        : node
                ),
            ])
        );
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Operation(500)))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message, StringComparison.Ordinal);
        Assert.True(h.Fake.Of("snapshot").Count > 2);
    }

    private async Task<(Task Result, FakeClock Clock, Func<int> Reads)> UnreadableAfterSlowRead(
        int readMs,
        int timeoutMs
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var airplane = new Toggling(
            ScreenHelpers.SettingsNodes,
            new Dictionary<string, int[]> { ["Airplane Mode"] = [6] }
        );
        var pressed = false;
        var reads = 0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            if (!pressed)
            {
                return airplane.Snapshot;
            }

            reads++;
            if (reads > 1)
            {
                return airplane.Snapshot;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(readMs), clock, CancellationToken.None);
            throw FakeDriver.Unreadable();
        });
        RespondTap(h, args =>
        {
            pressed = true;
            airplane.Press(args);
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var result = h.Handle.Perform!(toggle.Ref, new LocatorAction.Check(), Operation(timeoutMs));
        return (result, clock, () => reads);
    }

    [Fact]
    public async Task Reads_again_after_an_unreadable_capture_while_any_budget_is_left_even_less_than_the_read_took()
    {
        var run = await UnreadableAfterSlowRead(200, 425);
        await run.Clock.DriveAsync(run.Result);
        Assert.Equal(2, run.Reads());
    }

    [Fact]
    public async Task Counts_a_toggle_gone_after_a_truncated_first_read_as_replaced_since_it_was_never_seen_in_its_old_state()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            if (!pressed)
            {
                return ScreenHelpers.SettingsSnapshot;
            }

            reads++;
            return Settings(WithoutAirplane(), truncated: reads == 1);
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        await clock.DriveAsync(Perform(h, toggle, new LocatorAction.Check(), Harness.Operation()));
        Assert.Equal(2, reads);
    }

    private async Task<(Task Result, Harness H, FakeClock Clock, Func<int> Reads)> CheckWithReads(
        Func<FakeClock, int, Task<ScreenFixture>> afterPress,
        int timeoutMs = 400
    )
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            if (!pressed)
            {
                return ScreenHelpers.SettingsSnapshot;
            }

            reads++;
            return await afterPress(clock, reads).ConfigureAwait(false);
        });
        RespondTap(h, _ => pressed = true);
        await h.OpenHandleAsync();
        var toggle = await EngineHelpers.Observed(h, "Airplane Mode");
        var result = h.Handle.Perform!(toggle.Ref, new LocatorAction.Check(), Operation(timeoutMs));
        return (result, h, clock, () => reads);
    }

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_when_every_capture_after_the_tap_is_truncated_and_lacks_the_toggle()
    {
        var run = await CheckWithReads((_, _) => Task.FromResult(Settings(WithoutAirplane(), truncated: true)));
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("no read after the tap showed its checked state", failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
        Assert.True(run.Reads() > 1);
        Assert.Single(run.H.Fake.Of("tap"));
    }

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_keeping_the_cause_when_every_capture_after_the_tap_is_unreadable()
    {
        var run = await CheckWithReads((_, _) => Task.FromException<ScreenFixture>(FakeDriver.Unreadable()));
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("ENGINE_FAILURE", cause.Code);
        Assert.Contains("no content to read yet", cause.Message, StringComparison.Ordinal);
        Assert.True(run.Reads() > 1);
        Assert.Single(run.H.Fake.Of("tap"));
    }

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_keeping_the_cause_when_the_first_capture_after_the_tap_throws()
    {
        var run = await CheckWithReads(
            (_, _) =>
                Task.FromException<ScreenFixture>(
                    new Refusal(DriverErrorCode.EngineFailure, "the device stopped answering")
                )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("ENGINE_FAILURE", cause.Code);
        Assert.Contains("the device stopped answering", cause.Message, StringComparison.Ordinal);
        Assert.Equal(1, run.Reads());
    }

    [Fact]
    public async Task Reports_a_possibly_committed_check_when_the_session_disappears_on_the_first_read_after_the_tap()
    {
        var run = await CheckWithReads(
            (_, _) => Task.FromException<ScreenFixture>(new Refusal(DriverErrorCode.AppNotOpen, "no such session"))
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("INVALID_STATE", cause.Code);
        Assert.Contains("no such session", cause.Message, StringComparison.Ordinal);
        Assert.Equal(1, run.Reads());
    }

    [Fact]
    public async Task Reports_a_possibly_committed_check_when_the_deadline_cuts_off_the_first_read_after_the_tap()
    {
        var run = await CheckWithReads(
            async (clock, _) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), clock, CancellationToken.None);
                return ScreenHelpers.SettingsSnapshot;
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", Assert.IsType<EngineException>(failure.InnerException).Code);
    }

    [Fact]
    public async Task Preserves_cancellation_of_the_first_read_after_the_tap()
    {
        var run = await CheckWithReads(
            (_, _) =>
                Task.FromException<ScreenFixture>(new Refusal(DriverErrorCode.Cancelled, "the snapshot was cancelled"))
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("CANCELLED", failure.Code);
    }

    [Fact]
    public async Task Passes_a_check_of_one_of_two_same_named_switches_while_every_capture_after_the_tap_is_truncated()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            if (pressed)
            {
                reads++;
            }

            return Settings(
                [.. WithoutAirplane(), SwitchRow("Done", 170, pressed ? "1" : "0"), SwitchRow("Done", 214, "0")],
                truncated: pressed
            );
        });
        h.Fake.Respond("tap", _ =>
        {
            pressed = true;
            return null;
        });
        await h.OpenHandleAsync();
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        var first = FirstSwitch(snapshot.Root);
        await clock.DriveAsync(Perform(h, first, new LocatorAction.Check(), Operation(1_000)));
        Assert.Equal(0, reads);
    }

    [Fact]
    public async Task Ends_a_check_with_the_margin_failure_not_the_raw_capture_error_when_an_unreadable_capture_finds_no_time_left()
    {
        var run = await CheckWithReads(
            (clock, read) =>
            {
                if (read == 1)
                {
                    return Task.FromResult(ScreenHelpers.SettingsSnapshot);
                }

                clock.Jump(TimeSpan.FromMilliseconds(400));
                return Task.FromException<ScreenFixture>(FakeDriver.Unreadable());
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("checked state did not change", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_a_capture_failure_as_it_is_once_a_read_after_the_tap_showed_the_toggle_unchanged()
    {
        var run = await CheckWithReads(
            (_, read) =>
                read == 1
                    ? Task.FromResult(ScreenHelpers.SettingsSnapshot)
                    : Task.FromException<ScreenFixture>(
                        new Refusal(DriverErrorCode.EngineFailure, "the device stopped answering")
                    )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Clock.DriveAsync(run.Result));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("the device stopped answering", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, run.Reads());
    }

    [Fact]
    public async Task Refuses_what_a_device_surface_cannot_express_and_reports_daemon_ref_misses_as_retryable()
    {
        var clock = new FakeClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        LocatorAction[] refused =
        [
            new LocatorAction.Select("x"),
            new LocatorAction.SetInputFiles(["/tmp/x"]),
            new LocatorAction.SetInputFilePayloads([new FilePayload("x", "text/plain", [120])]),
            new LocatorAction.Press("Escape"),
            new LocatorAction.Press("Tab"),
            new LocatorAction.Press("Delete"),
            new LocatorAction.Press("Control+a"),
            new LocatorAction.Press("Shift+Enter"),
            new LocatorAction.Focus(),
            new LocatorAction.Check(),
        ];
        foreach (var action in refused)
        {
            var failure = await Assert.ThrowsAsync<EngineException>(() => clock.DriveAsync(Perform(h, about, action)));
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        }

        var rootTap = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, new NodeRef("root", ""), new LocatorAction.Tap()))
        );
        Assert.Equal("NOT_ACTIONABLE", rootTap.Code);
        Assert.Empty(h.Fake.Of("tap"));

        h.Fake.Respond("tap", () =>
            throw new Refusal(DriverErrorCode.ElementNotFound, "About is no longer on the screen")
        );
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.Tap()))
        );
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);

        h.Fake.Respond("tap", () => throw new Refusal(DriverErrorCode.EngineFailure, "XCTest lost the runner"));
        var lost = await Assert.ThrowsAsync<EngineException>(() =>
            clock.DriveAsync(Perform(h, about, new LocatorAction.Tap()))
        );
        Assert.Equal("ENGINE_FAILURE", lost.Code);
        Assert.False(lost.Retryable);
    }
}
