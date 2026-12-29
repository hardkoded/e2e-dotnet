// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineDevice.EngineDeviceHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>describe('a control under the keyboard')</c> under <c>describe('context device members')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-device.test.ts</c>.
/// </summary>
public sealed class ContextDeviceMembersAControlUnderTheKeyboardTests : HarnessTestBase
{
    private static readonly Rect KeyboardFrame = new(0, 583, 390, 261);

    private static readonly IReadOnlyList<Node> FormNodes =
    [
        new("application")
        {
            Depth = 0,
            Label = "Order",
            Rect = new Rect(0, 0, 390, 844),
        },
        new("scroll-view") { Depth = 1, Rect = new Rect(0, 100, 390, 744) },
        new("text-field")
        {
            Depth = 2,
            Label = "Notes",
            Rect = new Rect(20, 150, 350, 44),
        },
        new("other")
        {
            Depth = 2,
            Value = "checkbox, unchecked",
            Label = "Cheese",
            Rect = new Rect(20, 400, 350, 44),
        },
    ];

    private static ScreenFixture KeyboardUp(IReadOnlyList<Node> nodes) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
            Keyboard = new KeyboardInfo.Visible(KeyboardFrame),
        };

    private static ScreenFixture KeyboardGone(IReadOnlyList<Node> nodes) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
            Keyboard = new KeyboardInfo.Absent(),
        };

    private static LocatorExpression ByRole(string role, string name) =>
        new()
        {
            Kind = "role",
            Role = role,
            Value = TextMatch.FromString(name),
            Exact = true,
        };

    private static LocatorExpression ByText(string value) =>
        new()
        {
            Kind = "text",
            Value = TextMatch.FromString(value),
            Exact = true,
        };

    [Fact]
    public async Task Reports_a_field_under_a_measured_keyboard_or_keyboard_element_as_hidden_and_visible_once_the_producer_sees_it_gone()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        IReadOnlyList<Node> below =
        [
            .. FormNodes,
            new("text-field")
            {
                Depth = 2,
                Label = "Brand",
                Rect = new Rect(20, 650, 350, 44),
            },
        ];
        var brand = ByRole("textbox", "Brand");
        var brandByText = ByText("Brand");
        h.Fake.Respond("snapshot", () => KeyboardUp(below));
        Assert.Empty(await h.Handle.Locate!(brand, Harness.Operation()));
        var hidden = (await h.Handle.Locate!(brandByText, Harness.Operation()))[0];
        Assert.True(hidden.States?.Hidden);
        h.Fake.Respond("snapshot", () => KeyboardGone(below));
        var shown = (await h.Handle.Locate!(brand, Harness.Operation()))[0];
        Assert.Null(shown.States?.Hidden);

        var keyboard = new Node("Keyboard")
        {
            Depth = 1,
            OnKeyboard = true,
            Rect = new Rect(0, 600, 390, 216),
        };
        IReadOnlyList<Node> underDock =
        [
            .. FormNodes,
            new("text-field")
            {
                Depth = 2,
                Label = "Brand",
                Rect = new Rect(20, 820, 350, 20),
            },
            keyboard,
        ];
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Unknown(),
                Nodes = underDock,
            }
        );
        var docked = (await h.Handle.Locate!(brandByText, Harness.Operation()))[0];
        Assert.True(docked.States?.Hidden);
        h.Fake.Respond("snapshot", () => KeyboardGone(underDock) with { Viewport = ScreenHelpers.Phone });
        var settled = (await h.Handle.Locate!(brandByText, Harness.Operation()))[0];
        Assert.Null(settled.States?.Hidden);
    }

    [Fact]
    public async Task Counts_the_suggestion_strip_XCTest_lists_beside_the_keyboard_as_the_keyboard_and_keeps_its_own_buttons()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        IReadOnlyList<Node> nodes =
        [
            .. FormNodes,
            new("text-field")
            {
                Depth = 2,
                Label = "Phone",
                Rect = new Rect(20, 560, 350, 30),
            },
            new("other")
            {
                Depth = 1,
                Identifier = "SystemInputAssistantView",
                OnKeyboard = true,
                Rect = new Rect(0, 546, 390, 44),
            },
            new("button")
            {
                Depth = 2,
                Label = "Suggestion",
                OnKeyboard = true,
                Rect = new Rect(0, 546, 130, 44),
            },
            new("Keyboard")
            {
                Depth = 1,
                OnKeyboard = true,
                Rect = new Rect(0, 590, 390, 216),
            },
        ];
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Unknown(),
                Nodes = nodes,
            }
        );
        var phone = (await h.Handle.Locate!(ByText("Phone"), Harness.Operation()))[0];
        Assert.True(phone.States?.Hidden);
        var suggestion = (await h.Handle.Locate!(ByText("Suggestion"), Harness.Operation()))[0];
        Assert.Null(suggestion.States?.Hidden);
    }
}
