// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: select')</c> in upstream's <c>packages/desktop/tests/unit/surface-input.test.ts</c>.</summary>
public sealed class DesktopSurfaceSelectTests : SurfaceTestBase
{
    [Fact]
    public async Task Selects_an_option_by_its_label_through_the_driver()
    {
        var (surface, fake, byTestId) = await Launched();
        await surface.PerformAsync(byTestId("plan"), new LocatorAction.Select("- None -"), Operation());
        await surface.PerformAsync(
            byTestId("plan"),
            new LocatorAction.Select(new SelectOption { Value = "Team" }),
            Operation()
        );
        var acts = fake.Of("act").Select(call => (ActRequest)call.Args[0]!).ToArray();
        Assert.Equal(
            [("select", "- None -"), ("select", "Team")],
            acts.Select(act => (act.Action, act.Value)).ToArray()
        );
        await Rejects(
            surface.PerformAsync(
                byTestId("plan"),
                new LocatorAction.Select(new SelectOption { Index = 1 }),
                Operation()
            ),
            "UNSUPPORTED_CAPABILITY"
        );
    }

    [Fact]
    public async Task Translates_select_failures_into_missing_option_stuck_open_menu_or_possibly_committed()
    {
        var (surface, fake, byTestId) = await Launched(
            new Scenario
            {
                ["act"] =
                [
                    Failure("ELEMENT_NOT_FOUND", "not_delivered"),
                    Failure(
                        "ELEMENT_NOT_FOUND",
                        "not_delivered",
                        "the list has no option \"Arial\" (available: \"Helvetica\", \"Times\", \"Menlo\")"
                    ),
                    Failure(
                        "ELEMENT_NOT_FOUND",
                        "delivered_unverified",
                        "the list has no option \"Enterprise\", and its menu did not close",
                        new Dictionary<string, object?> { ["menu"] = "open" }
                    ),
                    Failure("ACTION_FAILED", "delivered_unverified"),
                    Failure("ELEMENT_NOT_FOUND", "delivered_unverified"),
                ],
            }
        );
        Task Select(string value) =>
            surface.PerformAsync(byTestId("plan"), new LocatorAction.Select(value), Operation());

        await Rejects(Select("Team"), "NOT_ACTIONABLE", "no option \"Team\"");
        var listed = await Rejects(Select("Arial"), "NOT_ACTIONABLE");
        Assert.Equal(
            "the list has no option \"Arial\" (available: \"Helvetica\", \"Times\", \"Menlo\")",
            listed.Message
        );
        await Rejects(Select("Enterprise"), "ACTION_MAY_HAVE_COMMITTED", "menu is still open", false);
        await Rejects(Select("Team"), "ACTION_MAY_HAVE_COMMITTED");
        var last = await Rejects(Select("Team"), "ACTION_MAY_HAVE_COMMITTED");
        Assert.DoesNotContain("menu is still open", last.Message);
        Assert.Equal(["select", "select", "select", "select", "select"], fake.Acted());
    }

    [Fact]
    public async Task Maps_a_select_the_driver_refused_by_its_code()
    {
        var refusals = new Dictionary<string, string>
        {
            ["ACTION_NOT_SUPPORTED"] = "UNSUPPORTED_CAPABILITY",
            ["POLICY_DENIED"] = "UNSUPPORTED_CAPABILITY",
            ["TIMEOUT"] = "NOT_ACTIONABLE",
            ["ACTION_FAILED"] = "NOT_ACTIONABLE",
            ["STALE_REF"] = "NODE_STALE",
        };
        foreach (var (refusal, code) in refusals)
        {
            var (surface, _, byTestId) = await Launched(new Scenario { ["act"] = [Failure(refusal, "not_delivered")] });
            await Rejects(surface.PerformAsync(byTestId("plan"), new LocatorAction.Select("Team"), Operation()), code);
        }
    }

    /// <summary>.NET-only: the macOS driver cannot choose a preset of an editable combo box yet (#5049).</summary>
    [Fact]
    public async Task Names_fill_when_the_macOS_driver_refuses_an_editable_combo_box()
    {
        var editable = Screen(
            "w-mine",
            new
            {
                name = "Form",
                children = new object[]
                {
                    new
                    {
                        role = "combobox",
                        name = "Font Size",
                        ref_id = "@s5:e1",
                        available_actions = new[] { "Click", "SetValue", "SetFocus" },
                    },
                },
            }
        );
        var (surface, _, _) = await Launched(
            new Scenario { ["snapshot"] = [editable], ["act"] = [Failure("ACTION_NOT_SUPPORTED", "not_delivered")] },
            new LaunchOptions { Observe = false }
        );
        var observed = await surface.ObserveAsync(Operation(), null);
        await Rejects(
            surface.PerformAsync(observed.Roots[0].Children![0].Ref.Id, new LocatorAction.Select("24"), Operation()),
            "UNSUPPORTED_CAPABILITY",
            @"editable.*fill\(\)"
        );
    }

    [Fact]
    public async Task Delegates_select_on_an_editable_combo_box_to_the_driver_and_surfaces_non_policy_errors_with_fill_guidance()
    {
        var editable = Screen(
            "w-mine",
            new
            {
                name = "Form",
                children = new object[]
                {
                    new
                    {
                        role = "combobox",
                        name = "Font Size",
                        ref_id = "@s5:e1",
                        available_actions = new[] { "Click", "SetValue", "Select", "SetFocus" },
                    },
                },
            }
        );
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["snapshot"] = [editable],
                ["act"] =
                [
                    Ok(new { }),
                    Failure(
                        "ELEMENT_NOT_FOUND",
                        "not_delivered",
                        "the list has no option \"15\" (available: \"9\", \"12\", \"18\", \"24\"); use fill() to enter a custom value"
                    ),
                    Failure(
                        "ACTION_FAILED",
                        "not_delivered",
                        "this combo box has no dropdown list of options to select; use fill() to set its value"
                    ),
                ],
            },
            new LaunchOptions { Observe = false }
        );
        var observed = await surface.ObserveAsync(Operation(), null);
        var id = observed.Roots[0].Children![0].Ref.Id;
        Task Select(string value) => surface.PerformAsync(id, new LocatorAction.Select(value), Operation());

        await Select("24");
        var missing = await Rejects(Select("15"), "NOT_ACTIONABLE");
        Assert.Equal(
            "the list has no option \"15\" (available: \"9\", \"12\", \"18\", \"24\"); use fill() to enter a custom value",
            missing.Message
        );
        await Rejects(Select("15"), "NOT_ACTIONABLE", @"use fill\(\)");
        Assert.Equal(["select", "select", "select"], fake.Acted());
    }

    [Fact]
    public async Task Taps_a_toolbar_menu_button_and_then_taps_a_surfaced_menu_item()
    {
        var closed = Screen(
            "w-mine",
            new
            {
                name = "Calculator",
                children = new object[]
                {
                    new
                    {
                        role = "toolbar",
                        children = new object[]
                        {
                            new
                            {
                                role = "menubutton",
                                name = "Mode",
                                ref_id = "@s1:e1",
                                available_actions = new[] { "Click", "RightClick", "Expand", "Collapse" },
                            },
                        },
                    },
                },
            }
        );
        var opened = Screen(
            "w-mine",
            new
            {
                name = "Calculator",
                children = new object[]
                {
                    new
                    {
                        role = "toolbar",
                        children = new object[]
                        {
                            new
                            {
                                role = "menubutton",
                                name = "Mode",
                                ref_id = "@s2:e1",
                                states = new[] { "expanded" },
                                available_actions = new[] { "Click", "RightClick", "Expand", "Collapse" },
                                children = new object[]
                                {
                                    new
                                    {
                                        role = "menu",
                                        children = new object[]
                                        {
                                            new
                                            {
                                                role = "menuitem",
                                                name = "Basic",
                                                ref_id = "@s2:e2",
                                                available_actions = new[] { "Click" },
                                            },
                                            new
                                            {
                                                role = "menuitem",
                                                name = "Scientific",
                                                ref_id = "@s2:e3",
                                                available_actions = new[] { "Click" },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
            }
        );
        var (surface, fake, _) = await Launched(
            new Scenario { ["snapshot"] = [closed, closed, opened] },
            new LaunchOptions { Observe = false }
        );
        static IEnumerable<SemanticNode> All(SemanticNode root) => (root.Children ?? []).SelectMany(All).Prepend(root);

        var first = await surface.ObserveAsync(Operation(), null);
        var mode = All(first.Roots[0]).First(node => node is { Role: "button", Name: "Mode" });
        Assert.False(mode.States?.Expanded);
        await surface.PerformAsync(mode.Ref.Id, new LocatorAction.Tap(), Operation());
        var second = await surface.ObserveAsync(Operation(), null);
        var modeOpen = All(second.Roots[0]).First(node => node is { Role: "button", Name: "Mode" });
        Assert.True(modeOpen.States?.Expanded);
        var scientific = All(second.Roots[0]).First(node => node is { Role: "menuitem", Name: "Scientific" });
        await surface.PerformAsync(scientific.Ref.Id, new LocatorAction.Tap(), Operation());
        Assert.Equal(
            [("@s1:e1", "click"), ("@s2:e3", "click")],
            fake.Of("act").Select(call => (ActRequest)call.Args[0]!).Select(act => (act.Ref, act.Action)).ToArray()
        );
    }
}
