// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>describe('screen.keyboard.isShown')</c> under <c>describe('context device members')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-device.test.ts</c>.
/// </summary>
public sealed class ContextDeviceMembersScreenKeyboardIsShownTests : HarnessTestBase
{
    private static readonly Node KeyboardNode = new("Keyboard")
    {
        Depth = 1,
        OnKeyboard = true,
        Rect = new Rect(0, 583, 390, 261),
    };

    [Fact]
    public async Task Reads_the_measured_keyboard_state_then_the_keys_on_the_screen_without_mutating_the_device()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var keys = EngineHelpers.KeyboardOn(h.Handle);
        var frame = KeyboardNode.Rect!.Value;
        var before = h.Fake.Calls.Count;
        (KeyboardInfo Keyboard, IReadOnlyList<Node> Nodes, bool Shown)[] cases =
        [
            (new KeyboardInfo.Visible(frame), ScreenHelpers.SettingsNodes, true),
            (new KeyboardInfo.Absent(), [.. ScreenHelpers.SettingsNodes, KeyboardNode], false),
            (new KeyboardInfo.Unknown(), [.. ScreenHelpers.SettingsNodes, KeyboardNode], true),
        ];
        foreach (var (keyboard, nodes, shown) in cases)
        {
            h.Fake.Respond("snapshot", () =>
                ScreenHelpers.SettingsSnapshot with
                {
                    Nodes = nodes,
                    Keyboard = keyboard,
                }
            );
            Assert.Equal(shown, await keys.IsShownAsync());
        }

        Assert.Equal(cases.Select(_ => "snapshot"), h.Fake.Methods(before));
    }

    [Fact]
    public async Task Captures_again_while_the_keyboard_state_is_unknown_and_no_key_is_drawn_on_screen_and_fails_if_that_lasts()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var keys = EngineHelpers.KeyboardOn(h.Handle);
        var moving = ScreenHelpers.SettingsSnapshot with
        {
            Nodes = ScreenHelpers.SettingsNodes,
            Keyboard = new KeyboardInfo.Unknown(),
        };
        var taken = 0;
        h.Fake.Respond("snapshot", () =>
            Interlocked.Increment(ref taken) <= 2
                ? moving
                : ScreenHelpers.SettingsSnapshot with
                {
                    Keyboard = new KeyboardInfo.Visible(KeyboardNode.Rect!.Value),
                }
        );
        Assert.True(await EngineDeviceHelpers.DrivenAsync(keys.IsShownAsync(), clock));
        Assert.Equal(3, taken);

        var offScreen = KeyboardNode with { Rect = new Rect(0, 900, 390, 261) };
        IReadOnlyList<Node>[] cases = [ScreenHelpers.SettingsNodes, [.. ScreenHelpers.SettingsNodes, offScreen]];
        foreach (var nodes in cases)
        {
            taken = 0;
            h.Fake.Respond("snapshot", () =>
            {
                Interlocked.Increment(ref taken);
                return moving with { Nodes = nodes };
            });
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                EngineDeviceHelpers.DrivenAsync(keys.IsShownAsync(), clock)
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.False(error.Retryable);
            Assert.Contains("cannot tell whether the keyboard is shown", error.Message, StringComparison.Ordinal);
            Assert.Equal(4, taken);
        }
    }
}
