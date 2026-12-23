// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSelectorDetection;

/// <summary>
/// .NET-only: which locators <c>ReadSelector.FiltersNativeState</c> keeps out of the page's main world. Upstream's Chromium engine matches
/// raw selectors itself, so no upstream test covers it.
/// </summary>
public sealed class ReadSelectorTests
{
    [Theory]
    [InlineData("role=checkbox[checked=true]", true)]
    [InlineData("internal:role=option[selected]", true)]
    [InlineData(" role =checkbox[checked]", true)]
    [InlineData("*role=checkbox[checked=true]", true)]
    [InlineData("text=Don't >> role=checkbox[checked=true]", true)]
    [InlineData("role=button[name=\"[checked=true]\"]", false)]
    [InlineData("role=button[name=/[selected]/]", false)]
    [InlineData("role=button[name=\"a\"][checked=true]", true)]
    [InlineData("[role=option][selected]", false)]
    [InlineData("css=input[data-role=toggle][checked]", false)]
    public void Detects_a_raw_role_state_filter(string selector, bool expected)
    {
        Assert.Equal(expected, ReadSelector.FiltersNativeState(WebLocators.SelectorNode(selector)));
    }
}
