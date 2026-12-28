// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreInput = E2E.MobileExperimental.Core.Android.Input;

namespace E2E.MobileExperimental.Tests.Core.Input;

/// <summary>Upstream's tests in <c>android/input.rs</c>.</summary>
public sealed class InputTests
{
    [Fact]
    public void A_text_is_split_between_characters_and_loses_none()
    {
        Assert.Equal(["za", "żó", "łć"], CoreInput.Runs("zażółć", 2));
        Assert.Equal(["héllo 👋"], CoreInput.Runs("héllo 👋", int.MaxValue));
        Assert.Empty(CoreInput.Runs("", 1));
    }

    /// <summary>From <c>android.view.KeyEvent</c>, whose codes never change.</summary>
    [Fact]
    public void Keys_have_the_codes_android_gives_them()
    {
        Key[] keys = [Key.Enter, Key.Backspace, Key.Delete, Key.Tab, Key.Escape];
        Assert.Equal([66, 67, 112, 61, 111], keys.Select(CoreInput.KeyCode));
        Key[] arrows = [Key.ArrowUp, Key.ArrowDown, Key.ArrowLeft, Key.ArrowRight];
        Assert.Equal([19, 20, 21, 22], arrows.Select(CoreInput.KeyCode));
        HardwareButton[] buttons = [HardwareButton.VolumeUp, HardwareButton.VolumeDown, HardwareButton.Power];
        Assert.Equal([24, 25, 26], buttons.Select(CoreInput.ButtonCode));
        RemoteKey[] remote =
        [
            RemoteKey.Select,
            RemoteKey.Back,
            RemoteKey.Menu,
            RemoteKey.Home,
            RemoteKey.Play,
            RemoteKey.Pause,
            RemoteKey.PlayPause,
        ];
        Assert.Equal([23, 4, 82, 3, 126, 127, 85], remote.Select(CoreInput.RemoteCode));
        RemoteKey[] media =
        [
            RemoteKey.Stop,
            RemoteKey.Rewind,
            RemoteKey.FastForward,
            RemoteKey.Next,
            RemoteKey.Previous,
        ];
        Assert.Equal([86, 89, 90, 87, 88], media.Select(CoreInput.RemoteCode));
    }

    [Fact]
    public void Keeping_old_text_only_passes_when_it_is_a_form_of_what_was_requested()
    {
        Assert.False(CoreInput.Took("123", "123", ""), "clearing a field that kept its old text must fail");
        Assert.True(
            CoreInput.Took("$0.00", "$12.50", ""),
            "clearing a masked currency field that resets to $0.00 passes"
        );
        Assert.False(CoreInput.Took("123", "123", "999"), "reverting a numeric fill to old digits must fail");
        Assert.True(CoreInput.Took("123-456", "123-456", "123456"), "keeping the same formatted value still passes");
        Assert.True(
            CoreInput.Took("5.00", "5.00", "5"),
            "refilling a field already showing a longer formatted value passes"
        );
        Assert.True(
            CoreInput.Took("+1 (555) 123-4567", "+1 (555) 123-4567", "5551234567"),
            "refilling a formatted phone number passes"
        );
    }
}
