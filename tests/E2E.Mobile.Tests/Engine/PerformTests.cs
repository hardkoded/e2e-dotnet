// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.Engine;

public sealed class PerformTests
{
    [Fact]
    public async Task Maps_every_supported_action_onto_one_agent_device_command()
    {
        var h = Harness.Create();
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => airplane.Snapshot());
        h.Fake.Respond(DeviceMethods.InteractionsPress, airplane.Press);
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var (about, toggle, search, scroller, back) = (
            Named(root, "About"),
            Named(root, "Airplane Mode"),
            Named(root, "Search"),
            Named(root, "Scroller"),
            Named(root, "Back")
        );
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.DoubleTap(), CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.MultiTap(3), CancellationToken.None);
        await session.PerformAsync(
            about,
            new LocatorAction.LongPress(TimeSpan.FromMilliseconds(900)),
            CancellationToken.None
        );
        await session.PerformAsync(about, new LocatorAction.LongPress(), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Focus(), CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.Hover(), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Fill("blue"), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Clear(), CancellationToken.None);
        await session.PerformAsync(toggle, new LocatorAction.Uncheck(), CancellationToken.None);
        await session.PerformAsync(toggle, new LocatorAction.Check(), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Press("Enter"), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Press("a"), CancellationToken.None);
        await session.PerformAsync(search, new LocatorAction.Press("Space"), CancellationToken.None);
        await session.PerformAsync(
            scroller,
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await session.SwipeAsync(
            root,
            new LocatorAction.Swipe(ScrollDirection.Up, 0.65, TimeSpan.FromMilliseconds(150))
        );
        await session.PerformAsync(about, new LocatorAction.DragTo(back.Ref), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e4","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e4","count":2,"settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e4","count":3,"settle":true,"settleQuietMs":150}"""),
            ("interactions.longPress", """{"ref":"@e4","settle":true,"settleQuietMs":150,"durationMs":900}"""),
            // No duration named: the engine's one-second hold, past a Pressable's delayLongPress.
            ("interactions.longPress", """{"ref":"@e4","settle":true,"settleQuietMs":150,"durationMs":1000}"""),
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("interactions.hover", """{"ref":"@e4"}"""),
            // A fill or clear reads the field again before typing into it.
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            ("interactions.fill", """{"ref":"@e7","text":"blue","settle":true,"settleQuietMs":150}"""),
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            ("interactions.fill", """{"ref":"@e7","text":"","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e6","settle":true,"settleQuietMs":150}"""),
            // A check reads the toggle back to confirm it took the new state.
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            // Enter reaches the field through the soft keyboard, so the unfocused field is tapped first.
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("command.keyboard", """{"action":"status"}"""),
            ("command.keyboard", """{"action":"enter"}"""),
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("interactions.type", """{"text":"a"}"""),
            // Space is typed like a character, the unfocused field tapped first.
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("interactions.type", """{"text":" "}"""),
            // The node swipe re-reads the screen for the keyboard-aware region.
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            (
                "interactions.pan",
                """{"x":195,"y":620,"dx":0,"dy":-200,"durationMs":400,"settle":true,"settleQuietMs":150}"""
            ),
            // The root swipe drags the screen, since no scroll container sits under its center, settled like a tap.
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            (
                "interactions.pan",
                """{"x":195,"y":211,"dx":0,"dy":548.6,"durationMs":150,"settle":true,"settleQuietMs":150}"""
            ),
            ("interactions.drag", """{"source":"@e4","destination":"@e3"}""")
        );
        JsonAssert.PressesCarryASignal(h.Fake);
    }

    [Fact]
    public async Task Performs_the_locator_long_press_hover_and_drag_actions_as_the_session_calls_do()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var (about, back) = (Named(root, "About"), Named(root, "Back"));
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(
            about,
            new LocatorAction.LongPress(TimeSpan.FromMilliseconds(900)),
            CancellationToken.None
        );
        await session.PerformAsync(about, new LocatorAction.LongPress(), CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.Hover(), CancellationToken.None);
        await session.PerformAsync(about, new LocatorAction.DragTo(back.Ref), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.longPress", """{"ref":"@e4","settle":true,"settleQuietMs":150,"durationMs":900}"""),
            ("interactions.longPress", """{"ref":"@e4","settle":true,"settleQuietMs":150,"durationMs":1000}"""),
            ("interactions.hover", """{"ref":"@e4"}"""),
            ("interactions.drag", """{"source":"@e4","destination":"@e3"}""")
        );
    }

    [Fact]
    public async Task Refuses_a_multiTap_above_agent_devices_200_presses_before_any_wait_or_device_call_and_sends_200()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var about = Named(await RootOf(session), "About");
        var before = h.Fake.Calls.Count;

        // A test step waits for the node to settle and steady before it presses; the refusal comes before those waits, so no snapshot and no press.
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.MultiTap(201), OperationContext.Test, CancellationToken.None)
        );

        Assert.Equal(EngineErrorCodes.UnsupportedCapability, error.Code);
        Assert.Contains("at most 200", error.Message);
        Assert.Empty(h.Fake.Calls.Skip(before));
        await session.PerformAsync(about, new LocatorAction.MultiTap(200), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e4","count":200,"settle":true,"settleQuietMs":150}""")
        );
    }

    [Fact]
    public async Task Refuses_a_secondary_tap_because_a_touch_surface_has_none()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var about = Named(await RootOf(session), "About");
        await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.SecondaryTap(), CancellationToken.None)
        );
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("a")]
    public async Task Sends_a_key_to_a_focused_field_without_tapping_it_first(string key)
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                [
                    .. RawNodes.SettingsNodes.Select(node =>
                        node.Label == "Search" ? node with { Focused = true } : node
                    ),
                ],
                ("keyboard", ShownKeyboard())
            )
        );
        var session = await OpenAttempt(h);
        var search = await Observed(session, "Search");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(search, new LocatorAction.Press(key), CancellationToken.None);
        Assert.Equal(["interactions.type"], h.Fake.Calls.Skip(before).Select(call => call.Method));
    }

    [Theory]
    [InlineData("an unnamed button", null, null, null, new[] { "Sort", "Export", null }, "@e6")]
    [InlineData("a named button", "Clear", null, null, new[] { "Sort", "Export", "Clear", null }, "@e4")]
    [InlineData("a button with an identifier", null, "clear", null, new[] { "Sort", "Export", null, null }, "@e4")]
    [InlineData("an unnamed button without a ref", null, null, "", new[] { "Sort", "Export", null }, "@e4")]
    public async Task Taps_the_second_SwiftUI_menu_on_a_screen_with_nested_inside(
        string nested,
        string? label,
        string? identifier,
        string? innerRef,
        string?[] names,
        string pressed
    )
    {
        Assert.NotEmpty(nested);
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "PopUpButton",
                label: "Sort",
                rect: new Rect(16, 45, 370, 52)
            ),
            N("e3", index: 2, parentIndex: 1, depth: 2, type: "Button", rect: new Rect(32, 61, 32, 20)),
            N(
                "e4",
                index: 3,
                parentIndex: 0,
                depth: 1,
                type: "PopUpButton",
                label: "Export",
                rect: new Rect(16, 97, 370, 52)
            ),
            N("e5", index: 4, parentIndex: 3, depth: 2, type: "Image", rect: new Rect(340, 113, 20, 20)),
            N(
                innerRef ?? "e6",
                index: 5,
                parentIndex: 3,
                depth: 2,
                type: "Button",
                label: label,
                identifier: identifier,
                rect: new Rect(32, 113, 47, 20)
            ),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "Button", rect: new Rect(16, 200, 40, 40))
        );
        var buttons = await session.LocateAsync(
            LocatorExpression.ForRole("button", null, new RoleOptions()),
            TimeSpan.FromSeconds(30),
            CancellationToken.None
        );
        Assert.Equal(names, buttons.Select(node => string.IsNullOrEmpty(node.Name) ? null : node.Name));
        await session.PerformAsync(buttons[1], new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal(
            [pressed],
            h.Fake.Calls.Where(call => call.Method == "interactions.press").Select(call => (string)call.Args!["ref"]!)
        );
    }

    private static JsonObject ShownKeyboard() =>
        new()
        {
            ["kind"] = "visible",
            ["frame"] = new JsonObject
            {
                ["x"] = 0,
                ["y"] = 550,
                ["width"] = 390,
                ["height"] = 294,
            },
        };

    private static async Task<(Harness H, MobileSurface Session)> Opened(params RawNode[] nodes)
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(nodes));
        return (h, await OpenAttempt(h));
    }

    private static async Task<(Harness H, MobileSurface Session)> OpenedWithKeyboard(params RawNode[] nodes)
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(nodes, ("keyboard", ShownKeyboard()))
        );
        return (h, await OpenAttempt(h));
    }

    private static async Task<(Harness H, MobileSurface Session)> OpenedOnAndroid(params RawNode[] nodes)
    {
        var h = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(nodes));
        return (h, await OpenAttempt(h));
    }

    private static string[] MethodsSince(Harness h, int before) =>
        [.. h.Fake.Calls.Skip(before).Select(call => call.Method)];

    [Fact]
    public async Task Presses_Backspace_on_a_field_as_the_delete_key_agent_device_types_for_b_tapping_an_unfocused_field_first()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var search = await Observed(session, "Search");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(search, new LocatorAction.Press("Backspace"), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("interactions.type", """{"text":"\b"}""")
        );
    }

    [Fact]
    public async Task Refuses_Backspace_on_a_control_that_is_not_a_text_field_so_it_cannot_delete_from_the_field_that_kept_focus()
    {
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "Search",
                value: "abc",
                focused: true
            ),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "Button", label: "Done")
        );
        var done = await Observed(session, "Done");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(done, new LocatorAction.Press("Backspace"), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(
            "only press Backspace on an enabled, editable field",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("interactions.type", MethodsSince(h, before));
    }

    [Theory]
    [InlineData("a disabled textbox", "TextField", false, null)]
    [InlineData("a read-only textbox", "android.widget.EditText", null, false)]
    public async Task Refuses_Backspace_on_a_disabled_or_read_only_textbox_which_a_tap_cannot_focus(
        string name,
        string type,
        bool? enabled,
        bool? editable
    )
    {
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "Search",
                value: "abc",
                focused: true
            ),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: type,
                label: "Code",
                value: "42",
                enabled: enabled,
                editable: editable
            )
        );
        var code = await Observed(session, "Code");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(code, new LocatorAction.Press("Backspace"), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains($"is {name}", failure.Message, StringComparison.Ordinal);
        Assert.Empty(MethodsSince(h, before));
    }

    [Theory]
    [InlineData("iOS", "TextField", null)]
    [InlineData("Android", "android.widget.EditText", null)]
    [InlineData("unclassified iOS", "Other", "Grace")]
    public async Task Refuses_a_character_Space_and_Enter_on_a_disabled_field_without_focus_so_none_reaches_the_field_that_kept_focus(
        string platform,
        string type,
        string? value
    )
    {
        Assert.NotNull(platform);
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "Search",
                value: "abc",
                focused: true
            ),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: type, label: "Code", value: value ?? "42", enabled: false)
        );
        var code = await Observed(session, "Code");
        var before = h.Fake.Calls.Count;
        foreach (var key in new[] { "a", "Enter", "Space" })
        {
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(code, new LocatorAction.Press(key), CancellationToken.None)
            );
            Assert.Equal("NOT_ACTIONABLE", failure.Code);
            Assert.Contains(", which a tap does not focus", failure.Message, StringComparison.Ordinal);
        }

        Assert.Empty(MethodsSince(h, before));
    }

    [Fact]
    public async Task Sends_Enter_on_a_disabled_button_to_the_focused_field_as_before_since_it_is_no_field()
    {
        var (h, session) = await OpenedWithKeyboard(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "Search",
                value: "abc",
                focused: true
            ),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "Button", label: "Done", enabled: false)
        );
        var done = await Observed(session, "Done");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(done, new LocatorAction.Press("Enter"), CancellationToken.None);
        Assert.Equal(["interactions.type"], MethodsSince(h, before));
    }

    [Fact]
    public async Task Taps_a_read_only_Android_field_before_Enter_since_the_tap_may_focus_it()
    {
        var (h, session) = await OpenedOnAndroid(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "Code",
                value: "42",
                editable: false
            )
        );
        var code = await Observed(session, "Code");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(code, new LocatorAction.Press("Enter"), CancellationToken.None);
        Assert.Equal(["interactions.press", "command.keyboard"], MethodsSince(h, before));
    }

    [Fact]
    public async Task Sends_Enter_to_a_disabled_field_that_already_holds_focus_as_before()
    {
        var (h, session) = await OpenedWithKeyboard(
            N("e1", index: 0, depth: 0, type: "Application"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "Code",
                value: "42",
                enabled: false,
                focused: true
            )
        );
        var code = await Observed(session, "Code");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(code, new LocatorAction.Press("Enter"), CancellationToken.None);
        Assert.Equal(["interactions.type"], MethodsSince(h, before));
    }

    [Theory]
    [InlineData("a searchbox", "searchbox")]
    [InlineData("an editable combobox", "android.widget.Spinner")]
    public async Task Taps_a_searchbox_or_an_editable_combobox_before_Backspace_as_it_does_a_textbox(
        string name,
        string type
    )
    {
        Assert.NotEmpty(name);
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: type, label: "Find", value: "abc", editable: true)
        );
        var find = await Observed(session, "Find");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(find, new LocatorAction.Press("Backspace"), CancellationToken.None);
        Assert.Equal(["interactions.press", "interactions.type"], MethodsSince(h, before));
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
        RawNode[] inside = placeholder
            ? [N("e3", index: 2, parentIndex: 1, depth: 2, type: "StaticText", label: "Ada Lovelace")]
            : [];
        var (h, session) = await Opened([
            N("e1", index: 0, depth: 0, type: "Application"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "Other", label: "Account", value: value),
            .. inside,
        ]);
        var account = await Observed(session, "Account");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(account, new LocatorAction.Press("Enter"), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e2","settle":true,"settleQuietMs":150}"""),
            ("command.keyboard", """{"action":"status"}"""),
            ("command.keyboard", """{"action":"enter"}""")
        );

        // It may be a container of text, where a tap leaves focus in another field.
        before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(account, new LocatorAction.Press("Backspace"), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains("use fill() or clear()", failure.Message, StringComparison.Ordinal);
        Assert.Empty(MethodsSince(h, before));
    }

    [Fact]
    public async Task Refuses_Backspace_on_an_unclassified_iOS_element_that_fill_refuses_without_tapping_it()
    {
        var (h, session) = await Opened(
            N("e1", index: 0, depth: 0, type: "Application"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "Other", label: "Account")
        );
        var account = await Observed(session, "Account");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(account, new LocatorAction.Press("Backspace"), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Empty(MethodsSince(h, before));
    }

    private static RawNode Picker() =>
        N("e2", index: 1, parentIndex: 0, depth: 1, type: "android.widget.Spinner", label: "Country", value: "Poland");

    [Fact]
    public async Task Presses_Enter_on_a_picker_combobox_where_focus_already_is_without_tapping_it_open()
    {
        var (h, session) = await OpenedOnAndroid(N("e1", index: 0, depth: 0, type: "Application"), Picker());
        var country = await Observed(session, "Country");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(country, new LocatorAction.Press("Enter"), CancellationToken.None);
        Assert.Equal(["command.keyboard"], MethodsSince(h, before));
    }

    [Fact]
    public async Task Refuses_Backspace_on_a_picker_combobox_which_takes_no_text_without_tapping_it()
    {
        var (h, session) = await Opened(N("e1", index: 0, depth: 0, type: "Application"), Picker());
        var country = await Observed(session, "Country");
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(country, new LocatorAction.Press("Backspace"), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Empty(MethodsSince(h, before));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Backspace")]
    [InlineData("Space")]
    [InlineData("a")]
    public async Task Presses_a_key_on_the_focused_field(string key)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.PressAsync(key, CancellationToken.None);
        (string Method, string Args)[] expected = key switch
        {
            "Enter" =>
            [
                ("command.keyboard", """{"action":"status"}"""),
                ("command.keyboard", """{"action":"enter"}"""),
            ],
            "Backspace" => [("interactions.type", """{"text":"\b"}""")],
            "Space" => [("interactions.type", """{"text":" "}""")],
            _ => [("interactions.type", """{"text":"a"}""")],
        };
        JsonAssert.Calls(h.Fake.Calls, before, expected);
    }

    [Theory]
    [InlineData("Tab")]
    [InlineData("Escape")]
    [InlineData("Delete")]
    [InlineData("ArrowLeft")]
    [InlineData("Shift+Backspace")]
    public async Task Refuses_a_key_on_the_focused_field_before_any_device_call(string key)
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.PressAsync(key, CancellationToken.None));
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Theory]
    [InlineData("e2")]
    [InlineData("")]
    public async Task Presses_the_innermost_control_even_when_the_row_ref_is(string rowRef)
    {
        var h = Harness.Create();
        var switches = Toggling(
            [
                N("e1", index: 0, depth: 0, type: "Application"),
                N(rowRef, index: 1, parentIndex: 0, depth: 1, type: "Switch", label: "Haptic Feedback", value: "1"),
                N("e3", index: 2, parentIndex: 1, depth: 2, type: "Button", label: "Haptic Feedback"),
                N("e4", index: 3, parentIndex: 1, depth: 2, type: "Switch", value: "1"),
                N("e5", index: 4, parentIndex: 0, depth: 1, type: "Switch", label: "Sound", value: "0"),
            ],
            new Dictionary<string, int[]> { ["@e4"] = [1, 3], ["@e5"] = [4] }
        );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => switches.Snapshot());
        h.Fake.Respond(DeviceMethods.InteractionsPress, switches.Press);
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var haptic = Named(root, "Haptic Feedback");
        var sound = Named(root, "Sound");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(haptic, new LocatorAction.Uncheck(), CancellationToken.None);
        await session.PerformAsync(haptic, new LocatorAction.Tap(), CancellationToken.None);
        await session.PerformAsync(sound, new LocatorAction.Check(), CancellationToken.None);
        await session.PerformAsync(haptic, new LocatorAction.Check(), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls.Skip(before).Where(call => call.Method == "interactions.press"),
            0,
            ("interactions.press", """{"ref":"@e4","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e4","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e5","settle":true,"settleQuietMs":150}""")
        );
    }

    private static OperationContext WithTimeout(int milliseconds, bool test = false) =>
        (test ? OperationContext.Test : OperationContext.Agent) with
        {
            Timeout = TimeSpan.FromMilliseconds(milliseconds),
        };

    private static RawNode[] WithoutAirplane() => [.. SettingsNodes.Where(node => node.Label != "Airplane Mode")];

    private static RawNode SwitchRow(
        string @ref,
        int index,
        string label,
        double y,
        string value,
        string? identifier = null
    ) =>
        N(
            @ref,
            index: index,
            parentIndex: 0,
            depth: 1,
            type: "switch",
            label: label,
            value: value,
            identifier: identifier,
            rect: R(0, y, 390, 44)
        );

    private static SemanticNode FirstSwitch(SemanticNode root) => Walk(root).First(node => node.Role == "switch");

    private static AgentDeviceError InsufficientContent() =>
        new(
            "COMMAND_FAILED",
            "Android snapshot helper returned insufficient foreground app content",
            new Dictionary<string, object?> { ["androidSnapshotHelperFailureReason"] = "content-poor-app-window" }
        );

    [Fact]
    public async Task Refuses_to_uncheck_a_checked_radio_without_pressing_it_and_checks_it_as_any_toggle()
    {
        var h = Harness.Create();
        // React Native spells a radio's state into the iOS accessibility value.
        var medium = "unchecked";
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                N("e1", index: 0, depth: 0, type: "Application"),
                N(
                    "e2",
                    index: 1,
                    parentIndex: 0,
                    depth: 1,
                    type: "Other",
                    label: "Small",
                    value: "radio button, checked",
                    rect: R(0, 100, 100, 44)
                ),
                N(
                    "e3",
                    index: 2,
                    parentIndex: 0,
                    depth: 1,
                    type: "Other",
                    label: "Medium",
                    value: $"radio button, {medium}",
                    rect: R(100, 100, 100, 44)
                ),
            ])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            medium = "checked";
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(Named(root, "Small"), new LocatorAction.Uncheck(), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Contains("uncheck cannot clear a radio button", refused.Message);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        // An unchecked radio is already in the wanted state: nothing is sent.
        await session.PerformAsync(Named(root, "Medium"), new LocatorAction.Uncheck(), CancellationToken.None);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await session.PerformAsync(Named(root, "Medium"), new LocatorAction.Check(), CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls.Where(call => call.Method == "interactions.press"),
            0,
            ("interactions.press", """{"ref":"@e3","settle":true,"settleQuietMs":150}""")
        );
    }

    [Fact]
    public async Task Fails_a_check_whose_press_the_toggle_ignores_once_the_budget_ends_without_pressing_again()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(50));
            return FakeDeviceClient.SettingsSnapshot();
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(400), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("its checked state did not change", failure.Message);
        Assert.Single(h.Fake.Methods(), method => method == "interactions.press");
        Assert.True(h.Fake.Methods().Count(method => method == "capture.snapshot") > 2);
    }

    [Fact]
    public async Task Stops_reading_a_toggle_once_another_read_as_long_as_the_last_no_longer_fits_failing_it_as_unchanged()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(150));
            return FakeDeviceClient.SettingsSnapshot();
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(600), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message);
    }

    [Fact]
    public async Task Reads_once_more_in_the_last_stretch_of_the_budget_so_a_toggle_that_flips_late_still_counts_as_checked()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        var pressedAt = (long?)null;
        var flipped = false;
        // 40 ms reads in a 300 ms budget: the poll at ~180 ms leaves 120 ms, enough for one more read only when the sleep is cut short.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (pressedAt is not { } at)
            {
                return airplane.Snapshot();
            }

            h.Clock.Spend(TimeSpan.FromMilliseconds(40));
            if (!flipped && TimeSpan.FromTicks(h.Clock.GetTimestamp() - at) >= TimeSpan.FromMilliseconds(225))
            {
                flipped = true;
                airplane.Press(new JsonObject { ["ref"] = "@e6" });
            }

            return airplane.Snapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressedAt = h.Clock.GetTimestamp();
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(300), CancellationToken.None);
    }

    [Fact]
    public async Task Checks_from_a_test_without_settling_the_tap_then_reads_the_toggle_back()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => airplane.Snapshot());
        h.Fake.Respond(DeviceMethods.InteractionsPress, airplane.Press);
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(toggle, new LocatorAction.Check(), OperationContext.Test, CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e6"}"""),
            ("capture.snapshot", """{"interactiveOnly":false}""")
        );
    }

    [Fact]
    public async Task Counts_a_check_that_fails_as_unchanged_as_an_action_so_the_next_control_waits_out_the_transition_from_its_tap()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 5_000 });
        h.SpendOnWaits();
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        // The launch's transition is long over when the tap goes out.
        h.Clock.Advance(TimeSpan.FromSeconds(6));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(50));
            return FakeDeviceClient.SettingsSnapshot();
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(300), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshotWith(Submit()));
        var delays = h.Delays.Count;
        var submit = await Observed(session, "Submit");
        await session.PerformAsync(submit, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);
        Assert.True(h.Delays.Skip(delays).Sum(delay => delay.TotalMilliseconds) >= 4_000);
    }

    [Fact]
    public async Task Does_not_read_a_truncated_capture_without_the_toggle_as_the_control_being_replaced()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return FakeDeviceClient.SettingsSnapshot();
            }

            reads++;
            // The first read after the tap is cut and lacks the toggle; the second, whole, shows it still unset.
            return reads == 1
                ? FakeDeviceClient.SnapshotOf(WithoutAirplane(), ("truncated", JsonValue.Create(true)))
                : FakeDeviceClient.SettingsSnapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None)
        );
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
        var h = Harness.Create();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return FakeDeviceClient.SettingsSnapshot();
            }

            reads++;
            return reads > readsBeforeGone
                ? FakeDeviceClient.SnapshotOf(WithoutAirplane())
                : FakeDeviceClient.SettingsSnapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), CancellationToken.None);
    }

    [Fact]
    public async Task Follows_the_toggle_that_was_tapped_not_a_sibling_that_still_carries_the_old_label()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        RawNode[] Rows(bool first) =>
            [
                .. WithoutAirplane(),
                SwitchRow("@e6", 6, first ? "On" : "Off", 170, first ? "1" : "0"),
                SwitchRow("@e11", 11, "Off", 700, "0"),
            ];
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SnapshotOf(Rows(pressed)));
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        await session.PerformAsync(first, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
        Assert.Single(h.Fake.Methods(), method => method == "interactions.press");
    }

    [Fact]
    public async Task Follows_a_toggle_that_reads_the_new_label_while_another_toggle_already_shows_it()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. WithoutAirplane(),
                SwitchRow("@e6", 6, pressed ? "On" : "Off", 170, pressed ? "1" : "0"),
                SwitchRow("@e7", 7, "On", 400, "1"),
                SwitchRow("@e8", 8, "Off", 700, "0"),
            ])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        await session.PerformAsync(first, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("reordered")]
    public async Task Does_not_read_a_sibling_that_moved_into_the_tapped_switchs_bounds_as_the_control(string name)
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        // The first row's tap removes it and lifts the rows below it one slot; or it checks it and the app moves it below its
        // unchecked sibling.
        RawNode[] after =
            name == "removed"
                ? [SwitchRow("@e7", 7, "Bluetooth", 170, "0"), SwitchRow("@e8", 8, "Cellular", 214, "0")]
                : [SwitchRow("@e7", 7, "Bluetooth", 170, "0"), SwitchRow("@e6", 6, "Wi-Fi", 214, "1")];
        RawNode[] first =
        [
            SwitchRow("@e6", 6, "Wi-Fi", 170, "0"),
            SwitchRow("@e7", 7, "Bluetooth", 214, "0"),
            SwitchRow("@e8", 8, "Cellular", 258, "0"),
        ];
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([.. WithoutAirplane(), .. pressed ? after : first])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Wi-Fi");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Fact]
    public async Task Reports_an_unchanged_toggle_when_the_deadline_cuts_off_a_later_read()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, async (_, token) =>
        {
            if (!pressed)
            {
                return FakeDeviceClient.SettingsSnapshot();
            }

            if (++reads == 1)
            {
                return FakeDeviceClient.SettingsSnapshot();
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            return FakeDeviceClient.SettingsSnapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                toggle,
                new LocatorAction.Check(),
                WithTimeout(400, test: true),
                CancellationToken.None
            )
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", Assert.IsType<EngineException>(failure.InnerException).Code);
    }

    [Fact]
    public async Task Passes_a_tapped_switch_the_tap_removed_while_another_one_with_its_name_stays()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. WithoutAirplane(),
                SwitchRow("@e6", 6, "Complete", 170, "0"),
                .. pressed ? [] : new[] { SwitchRow("@e7", 7, "Complete", 214, "0") },
            ])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var second = Walk(await RootOf(session)).Where(node => node.Role == "switch").ElementAt(1);
        await session.PerformAsync(second, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Fact]
    public async Task Fails_a_switch_that_ignores_the_tap_after_a_lookalike_left_during_the_transition_before_it()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 500 });
        h.SpendOnWaits();
        var collapsed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. WithoutAirplane(),
                SwitchRow("@e6", 6, "Complete", 170, "0"),
                .. collapsed ? [] : new[] { SwitchRow("@e7", 7, "Complete", 214, "0") },
            ])
        );
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        collapsed = true;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                first,
                new LocatorAction.Check(),
                WithTimeout(1_500, test: true),
                CancellationToken.None
            )
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message);
        JsonAssert.Calls(
            h.Fake.Calls.Where(call => call.Method == "interactions.press"),
            0,
            ("interactions.press", """{"ref":"@e6"}""")
        );
    }

    [Fact]
    public async Task Follows_a_toggle_with_a_test_id_whose_label_and_bounds_change_with_its_state()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (pressed)
            {
                reads++;
            }

            return FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    node.Label == "Airplane Mode"
                        ? node with
                        {
                            Identifier = "airplane",
                            Label = pressed && reads > 1 ? "On" : node.Label,
                            Value = pressed && reads > 1 ? "1" : node.Value,
                            Rect = pressed && reads > 1 ? R(0, 100, 80, 44) : node.Rect,
                        }
                        : node
                )
            );
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
        Assert.True(reads > 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("done-row")]
    public async Task Passes_when_the_first_of_two_same_named_rows_is_removed_and_the_second_moves_up_into_its_bounds(
        string? identifier
    )
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. WithoutAirplane(),
                .. pressed
                    ? new[] { SwitchRow("@e7", 7, "Done", 170, "0", identifier) }
                    :
                    [
                        SwitchRow("@e6", 6, "Done", 170, "0", identifier),
                        SwitchRow("@e7", 7, "Done", 214, "0", identifier),
                    ],
            ])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        await session.PerformAsync(first, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Theory]
    [InlineData("reordered")]
    [InlineData("refilled")]
    public async Task Passes_when_same_named_rows_reorder_or_a_list_refills_since_lookalikes_confirm_nothing(
        string name
    )
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        RawNode[] initial =
        [
            SwitchRow("@e6", 6, "Done", 170, "0"),
            SwitchRow("@e7", 7, "Done", 214, "0"),
            SwitchRow("@e8", 8, "Done", 258, "0"),
        ];
        RawNode[] after =
            name == "reordered"
                ? [SwitchRow("@e6", 6, "Done", 170, "0"), SwitchRow("@e7", 7, "Done", 214, "1")]
                : initial;
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([.. WithoutAirplane(), .. pressed ? after : initial])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        await session.PerformAsync(first, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Fact]
    public async Task Passes_a_test_id_that_turns_up_twice_after_the_tap_since_the_first_copy_may_be_another_row()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var nodes = SettingsNodes
                .Select(node => node.Label == "Airplane Mode" ? node with { Identifier = "airplane" } : node)
                .ToList();
            if (pressed)
            {
                nodes.Add(nodes.First(node => node.Identifier == "airplane") with { Ref = "@e40", Index = 40 });
            }

            return FakeDeviceClient.SnapshotOf(nodes);
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Theory]
    [InlineData("refilled")]
    [InlineData("navigated")]
    public async Task Passes_a_lone_switch_that_moves_while_a_same_named_one_appears_at_its_old_bounds_or_that_a_tap_navigates_away_from(
        string name
    )
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        static RawNode Row(string @ref, double y, bool on = false) =>
            N(
                @ref,
                index: 6,
                parentIndex: 0,
                depth: 1,
                type: "switch",
                label: "Done",
                value: on ? "1" : "0",
                rect: R(0, y, 390, 44)
            );
        RawNode[] after = name == "refilled" ? [Row("@e6", 400, true), Row("@e7", 170)] : [Row("@e6", 300)];
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([.. WithoutAirplane(), .. pressed ? after : [Row("@e6", 170)]])
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Done");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
    }

    [Fact]
    public async Task Keeps_reading_after_a_slow_first_read_until_the_budget_is_spent()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return airplane.Snapshot();
            }

            reads++;
            if (reads == 1)
            {
                h.Clock.Spend(TimeSpan.FromMilliseconds(320));
                return FakeDeviceClient.SettingsSnapshot();
            }

            return airplane.Snapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, options =>
        {
            pressed = true;
            return airplane.Press(options);
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(600), CancellationToken.None);
    }

    [Fact]
    public async Task Reads_a_toggle_with_a_test_id_that_was_renamed_but_stayed_off_as_unchanged_not_as_already_replaced()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes.Select(node =>
                    node.Label == "Airplane Mode"
                        ? node with
                        {
                            Identifier = "airplane",
                            Label = pressed ? "Airplane Mode (connecting)" : node.Label,
                        }
                        : node
                )
            )
        );
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(500), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("its checked state did not change", failure.Message);
        Assert.True(h.Fake.Methods().Count(method => method == "capture.snapshot") > 2);
    }

    [Fact]
    public async Task Passes_a_toggle_with_a_test_id_whose_label_spells_its_state_when_the_stale_read_comes_first()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var tagged = SettingsNodes
                .Select(node => node.Label == "Airplane Mode" ? node with { Identifier = "airplane" } : node)
                .ToList();
            if (!pressed)
            {
                return FakeDeviceClient.SnapshotOf(tagged);
            }

            reads++;
            if (reads == 1)
            {
                return FakeDeviceClient.SnapshotOf(tagged);
            }

            return FakeDeviceClient.SnapshotOf(
                tagged.Select(node =>
                    node.Label == "Airplane Mode" ? node with { Label = "Airplane Mode On", Value = "1" } : node
                )
            );
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), CancellationToken.None);
        Assert.Equal(2, reads);
    }

    /// <summary>A device whose first capture after the tap takes <paramref name="readMs"/> and is unreadable, then answers at once; the toggle is on by then.</summary>
    private static async Task<(Task Result, Func<int> Reads)> UnreadableAfterSlowRead(int readMs, int timeoutMs)
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return airplane.Snapshot();
            }

            reads++;
            if (reads > 1)
            {
                return airplane.Snapshot();
            }

            h.Clock.Spend(TimeSpan.FromMilliseconds(readMs));
            throw InsufficientContent();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, options =>
        {
            pressed = true;
            return airplane.Press(options);
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        return (
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(timeoutMs), CancellationToken.None),
            () => reads
        );
    }

    [Fact]
    public async Task Reads_again_after_an_unreadable_capture_while_any_budget_is_left_even_less_than_the_read_took()
    {
        var run = await UnreadableAfterSlowRead(200, 425);
        await run.Result;
        Assert.Equal(2, run.Reads());
    }

    [Fact]
    public async Task Keeps_reading_when_the_first_capture_after_the_tap_is_still_unreadable()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var airplane = Toggling(SettingsNodes, new Dictionary<string, int[]> { ["@e6"] = [6] });
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return airplane.Snapshot();
            }

            reads++;
            return reads == 1 ? throw InsufficientContent() : airplane.Snapshot();
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, options =>
        {
            pressed = true;
            return airplane.Press(options);
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), CancellationToken.None);
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task Counts_a_toggle_gone_after_a_truncated_first_read_as_replaced_since_it_was_never_seen_in_its_old_state()
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (!pressed)
            {
                return FakeDeviceClient.SettingsSnapshot();
            }

            reads++;
            return FakeDeviceClient.SnapshotOf(WithoutAirplane(), ("truncated", JsonValue.Create(reads == 1)));
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        await session.PerformAsync(toggle, new LocatorAction.Check(), CancellationToken.None);
        Assert.Equal(2, reads);
    }

    /// <summary>Checks Airplane Mode on a device whose press changes nothing it reports and whose every capture after it is <paramref name="afterPress"/>.</summary>
    private static async Task<(Task Result, Harness H, Func<int> Reads)> CheckWithReads(
        Func<Harness, int, CancellationToken, Task<JsonNode?>> afterPress,
        int timeoutMs = 400
    )
    {
        var h = Harness.Create();
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, token) =>
        {
            if (!pressed)
            {
                return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
            }

            reads++;
            return afterPress(h, reads, token);
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var toggle = await Observed(session, "Airplane Mode");
        return (
            session.PerformAsync(toggle, new LocatorAction.Check(), WithTimeout(timeoutMs), CancellationToken.None),
            h,
            () => reads
        );
    }

    private static Task<JsonNode?> Unchanged() => Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_when_every_capture_after_the_tap_is_truncated_and_lacks_the_toggle()
    {
        var run = await CheckWithReads(
            (_, _, _) =>
                Task.FromResult<JsonNode?>(
                    FakeDeviceClient.SnapshotOf(WithoutAirplane(), ("truncated", JsonValue.Create(true)))
                )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("no read after the tap showed its checked state", failure.Message);
        Assert.Null(failure.InnerException);
        Assert.True(run.Reads() > 1);
        Assert.Single(run.H.Fake.Methods(), method => method == "interactions.press");
    }

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_keeping_the_cause_when_every_capture_after_the_tap_is_unreadable()
    {
        var run = await CheckWithReads((_, _, _) => throw InsufficientContent());
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("ENGINE_FAILURE", cause.Code);
        Assert.Contains("insufficient foreground app content", cause.Message);
        Assert.True(run.Reads() > 1);
        Assert.Single(run.H.Fake.Methods(), method => method == "interactions.press");
    }

    [Fact]
    public async Task Fails_a_check_as_possibly_committed_keeping_the_cause_when_the_first_capture_after_the_tap_throws()
    {
        var run = await CheckWithReads(
            (_, _, _) => throw new AgentDeviceError("COMMAND_FAILED", "the device stopped answering")
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("ENGINE_FAILURE", cause.Code);
        Assert.Contains("the device stopped answering", cause.Message);
        Assert.Equal(1, run.Reads());
    }

    [Fact]
    public async Task Reports_a_possibly_committed_check_when_the_session_disappears_on_the_first_read_after_the_tap()
    {
        var missing = new AgentDeviceError("SESSION_NOT_FOUND", "no such session");
        var run = await CheckWithReads((_, _, _) => throw missing);
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(failure.Retryable);
        var cause = Assert.IsType<EngineException>(failure.InnerException);
        Assert.Equal("INVALID_STATE", cause.Code);
        Assert.Same(missing, cause.InnerException);
        Assert.Equal(1, run.Reads());
    }

    [Fact]
    public async Task Reports_a_possibly_committed_check_when_the_deadline_cuts_off_the_first_read_after_the_tap()
    {
        var run = await CheckWithReads(
            async (_, _, token) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), token);
                return FakeDeviceClient.SettingsSnapshot();
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", Assert.IsType<EngineException>(failure.InnerException).Code);
    }

    [Fact]
    public async Task Preserves_cancellation_of_the_first_read_after_the_tap()
    {
        var run = await CheckWithReads((_, _, _) => throw new OperationCanceledException("snapshot cancelled"));
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("CANCELLED", failure.Code);
    }

    [Fact]
    public async Task Passes_a_check_of_one_of_two_same_named_switches_while_every_capture_after_the_tap_is_truncated()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 0 });
        h.SpendOnWaits();
        var pressed = false;
        var reads = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            if (pressed)
            {
                reads++;
            }

            return FakeDeviceClient.SnapshotOf(
                [
                    .. WithoutAirplane(),
                    SwitchRow("@e6", 6, "Done", 170, pressed ? "1" : "0"),
                    SwitchRow("@e7", 7, "Done", 214, "0"),
                ],
                ("truncated", JsonValue.Create(pressed))
            );
        });
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            pressed = true;
            return new JsonObject();
        });
        var session = await OpenAttempt(h);
        var first = FirstSwitch(await RootOf(session));
        await session.PerformAsync(first, new LocatorAction.Check(), WithTimeout(1_000), CancellationToken.None);
        Assert.Equal(0, reads);
    }

    [Fact]
    public async Task Ends_a_check_with_the_margin_failure_not_the_raw_capture_error_when_an_unreadable_capture_finds_no_time_left()
    {
        var run = await CheckWithReads(
            (h, read, _) =>
            {
                if (read == 1)
                {
                    return Unchanged();
                }

                h.Clock.Spend(TimeSpan.FromMilliseconds(400));
                throw InsufficientContent();
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("checked state did not change", failure.Message);
    }

    [Fact]
    public async Task Keeps_a_capture_failure_as_it_is_once_a_read_after_the_tap_showed_the_toggle_unchanged()
    {
        var run = await CheckWithReads(
            (_, read, _) =>
                read == 1 ? Unchanged() : throw new AgentDeviceError("COMMAND_FAILED", "the device stopped answering")
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => run.Result);
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("the device stopped answering", failure.Message);
        Assert.Equal(2, run.Reads());
    }

    [Fact]
    public async Task Refuses_what_a_device_surface_cannot_express_and_reports_daemon_ref_misses_as_retryable()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        var about = Named(root, "About");
        LocatorAction[] refused =
        [
            new LocatorAction.Select("x"),
            new LocatorAction.SetInputFiles(["/tmp/x"]),
            new LocatorAction.SetInputFilePayloads([new FilePayload("x", "text/plain", "x"u8.ToArray())]),
            // Named keys other than Enter, Space, and Backspace, and every modifier, have no soft-keyboard equivalent.
            new LocatorAction.Press("Escape"),
            new LocatorAction.Press("Tab"),
            new LocatorAction.Press("Delete"),
            new LocatorAction.Press("Control+a"),
            new LocatorAction.Press("Shift+Enter"),
            // A tap would activate the row. Focus is for editable fields only.
            new LocatorAction.Focus(),
            // The row-level cell exposes no checked state. A blind flip could undo a correct one.
            new LocatorAction.Check(),
        ];
        foreach (var action in refused)
        {
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(about, action, CancellationToken.None)
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        }

        // The root takes swipe only.
        var rootTap = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(root, new LocatorAction.Tap(), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", rootTap.Code);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());

        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "Ref @e4 not found",
                new Dictionary<string, object?> { ["reason"] = "ref_not_found", ["dispatched"] = "no" }
            )
        );
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None)
        );
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);

        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "XCTest lost the runner")
        );
        var lost = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", lost.Code);
        Assert.False(lost.Retryable);
    }
}
