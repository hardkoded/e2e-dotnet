// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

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
        await session.Surface.LongPressAsync(about, TimeSpan.FromMilliseconds(900));
        await session.Surface.LongPressAsync(about);
        await session.PerformAsync(search, new LocatorAction.Focus(), CancellationToken.None);
        await session.Surface.HoverAsync(about);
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
        await session.Surface.SwipeAsync(
            root,
            new LocatorAction.Swipe(ScrollDirection.Up, 0.65, TimeSpan.FromMilliseconds(150))
        );
        await session.Surface.DragToAsync(about, back);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("interactions.press", """{"ref":"@e4","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e4","count":2,"settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e4","count":3,"settle":true,"settleQuietMs":150}"""),
            ("interactions.longPress", """{"ref":"@e4","durationMs":900}"""),
            // No duration named: the engine's one-second hold, past a Pressable's delayLongPress.
            ("interactions.longPress", """{"ref":"@e4","durationMs":1000}"""),
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
            ("interactions.hover", """{"ref":"@e4"}"""),
            // A fill or clear reads the field again before typing into it.
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            ("interactions.fill", """{"ref":"@e7","text":"blue","settle":true,"settleQuietMs":150}"""),
            ("capture.snapshot", """{"interactiveOnly":false}"""),
            ("interactions.fill", """{"ref":"@e7","text":"","settle":true,"settleQuietMs":150}"""),
            ("interactions.press", """{"ref":"@e6","settle":true,"settleQuietMs":150}"""),
            // Enter reaches the field through the soft keyboard, so the unfocused field is tapped first.
            ("interactions.press", """{"ref":"@e7","settle":true,"settleQuietMs":150}"""),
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
    [InlineData("Enter", "command.keyboard")]
    [InlineData("a", "interactions.type")]
    public async Task Sends_a_key_to_a_focused_field_without_tapping_it_first(string key, string method)
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                .. RawNodes.SettingsNodes.Select(node => node.Label == "Search" ? node with { Focused = true } : node),
            ])
        );
        var session = await OpenAttempt(h);
        var search = await Observed(session, "Search");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(search, new LocatorAction.Press(key), CancellationToken.None);
        Assert.Equal([method], h.Fake.Calls.Skip(before).Select(call => call.Method));
    }

    private static async Task<(Harness H, DeviceSession Session)> Opened(params RawNode[] nodes)
    {
        var h = Harness.Create();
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
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "Button", label: "Done", enabled: false)
        );
        var done = await Observed(session, "Done");
        var before = h.Fake.Calls.Count;
        await session.PerformAsync(done, new LocatorAction.Press("Enter"), CancellationToken.None);
        Assert.Equal(["command.keyboard"], MethodsSince(h, before));
    }

    [Fact]
    public async Task Taps_a_read_only_Android_field_before_Enter_since_the_tap_may_focus_it()
    {
        var (h, session) = await Opened(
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
        var (h, session) = await Opened(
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
        Assert.Equal(["command.keyboard"], MethodsSince(h, before));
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
        Assert.Equal(["interactions.press", "command.keyboard"], MethodsSince(h, before));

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
        var (h, session) = await Opened(N("e1", index: 0, depth: 0, type: "Application"), Picker());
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
    [InlineData("Enter", "command.keyboard", """{"action":"enter"}""")]
    [InlineData("Backspace", "interactions.type", """{"text":"\b"}""")]
    [InlineData("Space", "interactions.type", """{"text":" "}""")]
    [InlineData("a", "interactions.type", """{"text":"a"}""")]
    public async Task Presses_a_key_on_the_focused_field_through_the_method_agent_device_takes_for_it(
        string key,
        string method,
        string args
    )
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.PressAsync(key, CancellationToken.None);
        JsonAssert.Calls(h.Fake.Calls, before, (method, args));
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
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf([
                N("e1", index: 0, depth: 0, type: "Application"),
                N(rowRef, index: 1, parentIndex: 0, depth: 1, type: "Switch", label: "Haptic Feedback", value: "1"),
                N("e3", index: 2, parentIndex: 1, depth: 2, type: "Button", label: "Haptic Feedback"),
                N("e4", index: 3, parentIndex: 1, depth: 2, type: "Switch", value: "1"),
                N("e5", index: 4, parentIndex: 0, depth: 1, type: "Switch", label: "Sound", value: "0"),
            ])
        );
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
