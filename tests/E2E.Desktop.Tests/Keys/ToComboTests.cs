// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Desktop.Tests.Keys;

/// <summary>Ported from <c>describe('toCombo')</c> and <c>describe('toCombo on Windows')</c> in upstream's <c>packages/desktop/tests/unit/keys.test.ts</c>.</summary>
public sealed class ToComboTests
{
    [Fact]
    public void Names_the_contract_keys_the_way_the_driver_takes_them()
    {
        Assert.Equal("return", DesktopKeys.ToCombo("Enter"));
        Assert.Equal("escape", DesktopKeys.ToCombo("Escape"));
        Assert.Equal("backspace", DesktopKeys.ToCombo("Backspace"));
        Assert.Equal("forwarddelete", DesktopKeys.ToCombo("Delete"));
        Assert.Equal("down", DesktopKeys.ToCombo("ArrowDown"));
        Assert.Equal("pageup", DesktopKeys.ToCombo("PageUp"));
        Assert.Equal("f5", DesktopKeys.ToCombo("F5"));
        Assert.Equal("space", DesktopKeys.ToCombo("Space"));
        Assert.Equal("space", DesktopKeys.ToCombo(" "));
    }

    [Fact]
    public void Maps_modifiers_ControlOrMeta_to_Command()
    {
        Assert.Equal("shift+tab", DesktopKeys.ToCombo("Shift+Tab"));
        Assert.Equal("cmd+a", DesktopKeys.ToCombo("ControlOrMeta+a"));
        Assert.Equal("cmd+alt+tab", DesktopKeys.ToCombo("Meta+Alt+Tab"));
        Assert.Equal("ctrl+c", DesktopKeys.ToCombo("Control+c"));
    }

    [Fact]
    public void Keeps_a_lone_capital_letter_capital_and_reads_one_under_a_modifier_as_its_key_as_the_web_does()
    {
        Assert.Equal("A", DesktopKeys.ToCombo("A"));
        Assert.Equal("shift+A", DesktopKeys.ToCombo("Shift+A"));
        Assert.Equal("ctrl+A", DesktopKeys.ToCombo("Control+A"));
        Assert.Equal("cmd+A", DesktopKeys.ToCombo("ControlOrMeta+A"));
    }

    [Fact]
    public void Refuses_what_the_driver_cannot_press()
    {
        var insert = Assert.Throws<EngineException>(() => DesktopKeys.ToCombo("Insert"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", insert.Code);
        Assert.Contains("the desktop engine cannot press \"Insert\"", insert.Message);
        Assert.Equal("UNSUPPORTED_CAPABILITY", Assert.Throws<EngineException>(() => DesktopKeys.ToCombo("+")).Code);
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            Assert.Throws<EngineException>(() => DesktopKeys.ToCombo("Hyper+a")).Code
        );
        // No key of their own in the driver's macOS key map.
        foreach (var key in new[] { "!", "é", "?", "ControlOrMeta+é" })
        {
            Assert.Equal("UNSUPPORTED_CAPABILITY", Assert.Throws<EngineException>(() => DesktopKeys.ToCombo(key)).Code);
        }
    }

    [Fact]
    public void Refuses_the_shortcuts_that_quit_log_out_force_quit_or_lock_with_every_modifier_added()
    {
        foreach (
            var key in new[]
            {
                "Meta+q",
                "ControlOrMeta+Q",
                "Meta+Shift+q",
                "Control+Meta+q",
                "Meta+Alt+Escape",
                "Meta+Shift+Backspace",
                "Meta+Alt+Shift+Escape",
            }
        )
        {
            var refused = Assert.Throws<EngineException>(() => DesktopKeys.ToCombo(key));
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
            Assert.Matches(@"the desktop engine refuses to press.*desktop\.closeApp\(\)", refused.Message);
        }

        Assert.Equal("ctrl+q", DesktopKeys.ToCombo("Control+q"));
        Assert.Equal("cmd+escape", DesktopKeys.ToCombo("Meta+Escape"));
        Assert.Equal("cmd+backspace", DesktopKeys.ToCombo("Meta+Backspace"));
    }

    [Fact]
    public void Presses_the_punctuation_the_driver_has_keys_for()
    {
        foreach (var key in new[] { ",", ".", "/", ";", "'", "[", "]", "\\", "-", "=", "`" })
        {
            Assert.Equal(key, DesktopKeys.ToCombo(key));
        }

        Assert.Equal("cmd+,", DesktopKeys.ToCombo("ControlOrMeta+,"));
        Assert.Equal("7", DesktopKeys.ToCombo("7"));
    }

    [Fact]
    public void On_Windows_maps_ControlOrMeta_to_Control_and_Meta_to_the_Windows_key()
    {
        Assert.Equal("ctrl+a", DesktopKeys.ToCombo("ControlOrMeta+a", "windows"));
        Assert.Equal("ctrl+A", DesktopKeys.ToCombo("ControlOrMeta+A", "windows"));
        Assert.Equal("shift+tab", DesktopKeys.ToCombo("Shift+Tab", "windows"));
    }

    [Fact]
    public void On_Windows_presses_Insert_which_a_Windows_keyboard_has()
    {
        Assert.Equal("insert", DesktopKeys.ToCombo("Insert", "windows"));
        Assert.Equal("forwarddelete", DesktopKeys.ToCombo("Delete", "windows"));
    }

    [Fact]
    public void On_Windows_refuses_the_shortcuts_that_close_the_app_lock_the_session_open_the_security_screen_or_switch_away_and_leaves_the_Mac_ones_alone()
    {
        foreach (
            var key in new[]
            {
                "Alt+F4",
                "Alt+Shift+F4",
                "Control+Alt+Delete",
                "ControlOrMeta+Alt+Shift+Delete",
                "Alt+Tab",
                "Alt+Shift+Tab",
                "Alt+Escape",
                "Control+Shift+Escape",
            }
        )
        {
            var refused = Assert.Throws<EngineException>(() => DesktopKeys.ToCombo(key, "windows"));
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
            Assert.Matches("the desktop engine refuses to press", refused.Message);
        }

        Assert.Equal("ctrl+f4", DesktopKeys.ToCombo("Control+F4", "windows"));
        Assert.Equal("ctrl+tab", DesktopKeys.ToCombo("Control+Tab", "windows"));
        Assert.Equal("ctrl+escape", DesktopKeys.ToCombo("Control+Escape", "windows"));
    }

    [Fact]
    public void On_Windows_refuses_every_shortcut_with_the_Windows_key_which_are_Windows_own()
    {
        foreach (
            var key in new[] { "Meta+l", "Meta+L", "Meta+d", "Meta+r", "Meta+m", "Meta+e", "Meta+q", "Meta+Shift+s" }
        )
        {
            var refused = Assert.Throws<EngineException>(() => DesktopKeys.ToCombo(key, "windows"));
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
            Assert.Matches("Windows key", refused.Message);
        }

        Assert.Equal("cmd+e", DesktopKeys.ToCombo("Meta+e", "macos"));
    }

    [Fact]
    public void On_Windows_names_Windows_in_what_it_cannot_press()
    {
        var refused = Assert.Throws<EngineException>(() => DesktopKeys.ToCombo("é", "windows"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Matches("cannot press \"é\" on Windows", refused.Message);
    }
}
