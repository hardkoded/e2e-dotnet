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
    [InlineData("css=li >> internal:has=\"role=checkbox[checked]\"", true)]
    [InlineData("css=input >> internal:and=\"role=checkbox[checked]\"", true)]
    [InlineData("internal:or=\"role=option[selected]\"", true)]
    [InlineData("internal:chain=\"role=checkbox[checked]\"", true)]
    [InlineData("internal:has=\"role=option[selected]\"", true)]
    [InlineData("css=li >> internal:has=\"css=span >> role=checkbox[checked]\"", true)]
    [InlineData("role=button[name=\"role=checkbox[checked]\"]", false)]
    [InlineData("text=\"role=checkbox[checked=true]\"", false)]
    [InlineData("css=li >> internal:has=\"Hello\"", false)]
    public void Detects_a_raw_role_state_filter(string selector, bool expected)
    {
        Assert.Equal(expected, ReadSelector.FiltersNativeState(WebLocators.SelectorNode(selector)));
    }

    [Theory]
    [InlineData("role=checkbox[checked]", "role=checkbox >> e2e-state={\"checked\":true}")]
    [InlineData("role=checkbox[checked=mixed]", "role=checkbox >> e2e-state={\"checked\":\"mixed\"}")]
    [InlineData(
        "role=option[selected=false][name=\"[checked]\"] >> css=b",
        "role=option[name=\"[checked]\"] >> e2e-state={\"selected\":false} >> css=b"
    )]
    [InlineData("role=checkbox[\"checked\"=true]", "role=checkbox >> e2e-state={\"checked\":true}")]
    [InlineData(
        "role=checkbox[name=/[/][checked]/][checked=false]",
        "role=checkbox[name=/[/][checked]/] >> e2e-state={\"checked\":false}"
    )]
    [InlineData("role=button[name=\"checked\"]", "role=button[name=\"checked\"]")]
    // Playwright refuses these, so they stay as written.
    [InlineData("role=button[checked]", "role=button[checked]")]
    [InlineData("role=option[selected=mixed]", "role=option[selected=mixed]")]
    [InlineData("css=input[checked]", "css=input[checked]")]
    [InlineData(
        "css=li >> internal:has=\"role=checkbox[checked]\"",
        "css=li >> internal:has=\"role=checkbox >> e2e-state={\\\"checked\\\":true}\""
    )]
    [InlineData(
        "internal:has=\"role=option[selected]\"",
        "internal:has=\"role=option >> e2e-state={\\\"selected\\\":true}\""
    )]
    [InlineData(
        "css=li >> internal:has=\"css=span >> role=checkbox[checked]\"",
        "css=li >> internal:has=\"css=span >> role=checkbox >> e2e-state={\\\"checked\\\":true}\""
    )]
    [InlineData("css=li >> internal:has=\"Hello\"", "css=li >> internal:has=\"Hello\"")]
    [InlineData(
        "css=input >> internal:and=\"role=checkbox[checked]\"",
        "css=input >> internal:and=\"role=checkbox >> e2e-state={\\\"checked\\\":true}\""
    )]
    [InlineData(
        "internal:or=\"role=option[selected]\"",
        "internal:or=\"role=option >> e2e-state={\\\"selected\\\":true}\""
    )]
    [InlineData(
        "internal:chain=\"role=checkbox[checked]\"",
        "internal:chain=\"role=checkbox >> e2e-state={\\\"checked\\\":true}\""
    )]
    [InlineData("role=form[name=\"role=checkbox[checked=true]\"]", "role=form[name=\"role=checkbox[checked=true]\"]")]
    [InlineData("text=\"role=checkbox[checked=true]\"", "text=\"role=checkbox[checked=true]\"")]
    public void Moves_a_raw_role_state_filter_to_the_native_state_engine(string selector, string expected)
    {
        Assert.Equal(expected, ReadSelector.WithNativeState(selector));
    }

    [Theory]
    [InlineData(
        """role=button[name="Save"]""",
        """role=button >> e2e-role-name={"role":"button","value":"Save","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=button[name="Save"i]""",
        """role=button >> e2e-role-name={"role":"button","value":"Save","op":"=","caseSensitive":false,"includeHidden":false}"""
    )]
    [InlineData(
        """internal:role=button[name="Save"i]""",
        """internal:role=button >> e2e-role-name={"role":"button","value":"Save","op":"*=","caseSensitive":false,"includeHidden":false}"""
    )]
    [InlineData(
        """role=button[include-hidden=true][name="Help"]""",
        """role=button[include-hidden=true] >> e2e-role-name={"role":"button","value":"Help","op":"=","caseSensitive":true,"includeHidden":true}"""
    )]
    [InlineData(
        """role=button[name=/^Save$/i]""",
        """role=button >> e2e-role-name={"role":"button","patternSource":"^Save$","patternFlags":"i","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """css=li >> internal:has="role=button[name=\"Save\"]" """,
        """css=li >> internal:has="role=button >> e2e-role-name={\"role\":\"button\",\"value\":\"Save\",\"op\":\"=\",\"caseSensitive\":true,\"includeHidden\":false}" """
    )]
    [InlineData(
        """role=button[name="role=checkbox[checked=true]"]""",
        """role=button >> e2e-role-name={"role":"button","value":"role=checkbox[checked=true]","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name="Billing details"]""",
        """role=form >> e2e-role-name={"role":"form","value":"Billing details","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name="Billing" i]""",
        """role=form >> e2e-role-name={"role":"form","value":"Billing","op":"=","caseSensitive":false,"includeHidden":false}"""
    )]
    [InlineData(
        """internal:role=form[name="Billing" i]""",
        """internal:role=form >> e2e-role-name={"role":"form","value":"Billing","op":"*=","caseSensitive":false,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name=Billing]""",
        """role=form >> e2e-role-name={"role":"form","value":"Billing","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name=/^Billing/]""",
        """role=form >> e2e-role-name={"role":"form","patternSource":"^Billing","patternFlags":"","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name=/^[A-Z]\d+/iu]""",
        """role=form >> e2e-role-name={"role":"form","patternSource":"^[A-Z]\\d+","patternFlags":"iu","op":"=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        "internal:has=\"role=form[name=Billing]\"",
        "internal:has=\"role=form >> e2e-role-name={\\\"role\\\":\\\"form\\\",\\\"value\\\":\\\"Billing\\\",\\\"op\\\":\\\"=\\\",\\\"caseSensitive\\\":true,\\\"includeHidden\\\":false}\""
    )]
    [InlineData(
        """role=form[name^="Billing"]""",
        """role=form >> e2e-role-name={"role":"form","value":"Billing","op":"^=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData(
        """role=form[name~=Billing]""",
        """role=form >> e2e-role-name={"role":"form","value":"Billing","op":"~=","caseSensitive":true,"includeHidden":false}"""
    )]
    [InlineData("""role=form[name^=/Billing/]""", """role=form[name^=/Billing/]""")]
    [InlineData("""role=form[name=Billing details]""", """role=form[name=Billing details]""")]
    [InlineData("""role=form[name]""", """role=form[name]""")]
    [InlineData("""css=input[checked]""", """css=input[checked]""")]
    public void Moves_a_raw_role_name_filter_to_the_role_name_engine(string selector, string expected)
    {
        Assert.Equal(expected, ReadSelector.WithRoleName(selector));
    }
}
