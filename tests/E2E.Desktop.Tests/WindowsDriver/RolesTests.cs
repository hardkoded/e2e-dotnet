// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/roles.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class RolesTests
{
    [WindowsOnlyFact]
    public void Reads_a_list_that_selects_as_a_list_box()
    {
        Assert.Equal("listbox", Win.Roles.Role(UiaIds.List, new Traits(Selects: true)));
        Assert.Equal("list", Win.Roles.Role(UiaIds.List, new Traits()));
        Assert.Equal("option", Win.Roles.Role(UiaIds.ListItem, new Traits()));
    }

    [WindowsOnlyFact]
    public void Reads_a_text_with_a_heading_level_as_a_heading()
    {
        // HeadingLevel1 and HeadingLevel_None.
        Assert.Equal(1, Win.Roles.HeadingLevel(80051));
        Assert.Null(Win.Roles.HeadingLevel(UiaIds.HeadingLevelNone));
        Assert.Equal("heading", Win.Roles.Role(UiaIds.TextControl, new Traits(Heading: 2)));
        Assert.Equal("statictext", Win.Roles.Role(UiaIds.TextControl, new Traits()));
    }

    [WindowsOnlyFact]
    public void Reads_an_edit_as_a_text_field()
    {
        Assert.Equal("textfield", Win.Roles.Role(UiaIds.Edit, new Traits()));
        Assert.Equal("unknown", Win.Roles.Role(UiaIds.Custom, new Traits()));
    }
}
