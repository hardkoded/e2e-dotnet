// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/actions/edit.rs</c>.</summary>
public sealed class EditTests
{
    [Fact]
    public void Reads_select_all_Copy_Cut_and_Paste_from_Command_alone()
    {
        static Edit? EditFor(char character, long modifiers) => Actions.EditFor((new Rune(character), modifiers));

        Assert.Equal(Edit.SelectAll, EditFor('a', 0));
        Assert.Equal(Edit.Copy, EditFor('c', 0));
        Assert.Equal(Edit.Cut, EditFor('x', 0));
        Assert.Equal(Edit.Paste, EditFor('v', 0));
        // Paste and Match Style, and other shortcuts on the same keys, are not these edits.
        Assert.Null(EditFor('v', Input.MenuShift | Input.MenuOption));
        Assert.Null(EditFor('c', Input.MenuControl));
        Assert.Null(EditFor('z', 0));
    }
}
