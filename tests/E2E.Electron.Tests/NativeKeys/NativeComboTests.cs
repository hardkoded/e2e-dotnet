// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;

namespace E2E.Electron.Tests.NativeKeys;

/// <summary>Ported from <c>describe('nativeCombo')</c> in upstream's <c>packages/electron/tests/unit/native-keys.test.ts</c>.</summary>
public sealed class NativeComboTests
{
    private static string? Refused(string key)
    {
        try
        {
            _ = global::E2E.Electron.NativeKeys.NativeCombo(key);
            return null;
        }
        catch (EngineException error)
        {
            return error.Code;
        }
    }

    [Fact]
    public void Spells_a_press_key_as_the_desktop_driver_names_it()
    {
        Assert.Equal("cmd+shift+K", global::E2E.Electron.NativeKeys.NativeCombo("ControlOrMeta+Shift+K"));
        Assert.Equal("cmd+,", global::E2E.Electron.NativeKeys.NativeCombo("Meta+,"));
        Assert.Equal("ctrl+alt+f5", global::E2E.Electron.NativeKeys.NativeCombo("Control+Alt+F5"));
        Assert.Equal("forwarddelete", global::E2E.Electron.NativeKeys.NativeCombo("Delete"));
        Assert.Equal("backspace", global::E2E.Electron.NativeKeys.NativeCombo("Backspace"));
        Assert.Equal("return", global::E2E.Electron.NativeKeys.NativeCombo("Enter"));
        Assert.Equal("up", global::E2E.Electron.NativeKeys.NativeCombo("ArrowUp"));
        Assert.Equal("space", global::E2E.Electron.NativeKeys.NativeCombo(" "));
        // Meta and ControlOrMeta are both Command: one is enough.
        Assert.Equal("cmd+A", global::E2E.Electron.NativeKeys.NativeCombo("Meta+ControlOrMeta+A"));
    }

    [Fact]
    public void Adds_the_modifiers_held_by_keyboard_down_and_refuses_a_quit_they_complete()
    {
        Assert.Equal("cmd+shift+K", global::E2E.Electron.NativeKeys.NativeCombo("Shift+K", [Modifier.Meta]));
        Assert.Equal("shift+up", global::E2E.Electron.NativeKeys.NativeCombo("ArrowUp", [Modifier.Shift]));
        Assert.Equal("cmd+K", global::E2E.Electron.NativeKeys.NativeCombo("Meta+K", [Modifier.Meta]));
        Assert.Throws<EngineException>(() => global::E2E.Electron.NativeKeys.NativeCombo("Q", [Modifier.Meta]));
    }

    [Fact]
    public void Refuses_a_key_the_driver_has_no_name_for_and_a_shortcut_that_quits_or_ends_the_session()
    {
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("Insert"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("é"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("NotAKey"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("Meta+Q"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("Shift+ControlOrMeta+q"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("Meta+Alt+Escape"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", Refused("Meta+Shift+Backspace"));
        Assert.Null(Refused("Meta+Backspace"));
    }
}
