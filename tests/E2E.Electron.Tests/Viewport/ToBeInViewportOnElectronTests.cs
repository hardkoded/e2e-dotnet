// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Core = E2E;

namespace E2E.Electron.Tests.Viewport;

/// <summary>
/// Ported from <c>describe('toBeInViewport on Electron')</c> in upstream's <c>packages/electron/tests/integration/viewport.test.ts</c>:
/// <c>toBeInViewport</c> on an Electron window through the public API, over one page for the whole class, as upstream's <c>beforeAll</c> opens it.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ToBeInViewportOnElectronTests(ViewportApp fixture) : IClassFixture<ViewportApp>
{
    private Core.Screen Screen => fixture.Session!.Screen;

    private Core.Locator Button(string name) => Screen.GetByRole("button", name);

    private Core.Locator Link(string name) => Screen.GetByRole("link", name);

    private static Task InViewAsync(Core.Locator locator, double ratio = 1) =>
        Expect.That(locator).ToBeInViewportAsync(ratio: ratio);

    /// <summary>Expects <paramref name="locator"/> to match one element that is out of view: <c>not.toBeInViewport()</c> alone passes on a locator that matches nothing. Upstream's <c>expectOutOfView</c>.</summary>
    private static async Task OutOfViewAsync(Core.Locator locator)
    {
        await Expect.That(locator).ToHaveCountAsync(1);
        await Expect.That(locator).Not.ToBeInViewportAsync();
    }

    /// <summary>Runs <paramref name="function"/> in the page, which returns null.</summary>
    private Task<object?> RunAsync(string function) => fixture.Session!.EvaluateRawAsync(function);

    /// <summary>Shows <paramref name="html"/> in the app's window, as the app would load a page of its own. Upstream's <c>load</c>.</summary>
    private Task<object?> LoadAsync(string html) =>
        fixture.Session!.MainEvaluateAsync(
            "async ({ BrowserWindow }, page) => { await BrowserWindow.getAllWindows()[0]?.loadURL(`data:text/html,${encodeURIComponent(page)}`); }",
            html
        );

    [Fact]
    public async Task Measures_through_ancestors_that_clip_no_box_of_their_own_display_contents_svg_groups_inline_boxes_and_table_rows_and_row_groups()
    {
        await InViewAsync(Button("Contents"));
        await InViewAsync(Link("Vector"));
        await InViewAsync(Button("InRow"));
        await OutOfViewAsync(Button("InCell"));
    }

    [Fact]
    public async Task Hides_an_element_whose_content_is_skipped_by_content_visibility_hidden_or_a_closed_details_and_keeps_one_in_a_table_where_containment_does_not_apply()
    {
        await OutOfViewAsync(fixture.Session!.Locator("#skipped"));
        await OutOfViewAsync(fixture.Session!.Locator("#in-details"));
        await InViewAsync(Button("InHiddenTable"));
        await InViewAsync(fixture.Session!.Locator("#shadowed-form"));
    }

    [Fact]
    public async Task Clips_form_buttons_at_the_shadow_host_even_when_field_names_shadow_DOM_properties()
    {
        await InViewAsync(Button("Save"));
        await OutOfViewAsync(Button("Cancel"));
    }

    [Fact]
    public async Task Clips_a_fixed_or_absolute_element_only_by_the_ancestors_that_contain_it()
    {
        await OutOfViewAsync(Button("Pinned"));
        await OutOfViewAsync(Button("Preserved"));
        await OutOfViewAsync(Button("WillTransform"));
        await OutOfViewAsync(Button("WillPosition"));
        await OutOfViewAsync(Button("WillContain"));
        await OutOfViewAsync(Button("Prefixed"));
        await OutOfViewAsync(Button("OnPath"));
        await OutOfViewAsync(Button("Clipped"));
        await InViewAsync(Button("Floating"));
        await InViewAsync(Button("InlineFloating"));
    }

    [Fact]
    public async Task Clips_a_fixed_element_by_an_ancestor_with_paint_containment_or_overflow_clip_at_its_overflow_clip_margin_and_not_by_containment_on_an_inline_box()
    {
        await OutOfViewAsync(Button("Painted"));
        await OutOfViewAsync(Button("Strict"));
        await InViewAsync(Button("PaintedMargined"));
        await InViewAsync(Button("Margined"));
        await OutOfViewAsync(Button("MarginedOut"));
        await InViewAsync(Button("InlineContained"));
    }

    [Fact]
    public async Task Leaves_a_fixed_element_unclipped_by_a_size_container_in_Chromium_130_and_later_whatever_user_agent_the_app_sets()
    {
        var original = await fixture.Session!.MainEvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const contents = BrowserWindow.getAllWindows()[0]?.webContents;
              const userAgent = contents?.getUserAgent() ?? '';
              contents?.setUserAgent('Mozilla/5.0 Chrome/120.0.0.0');
              return userAgent;
            }
            """
        );
        try
        {
            await InViewAsync(Button("Queried"));
        }
        finally
        {
            await fixture.Session!.MainEvaluateAsync(
                "({ BrowserWindow }, userAgent) => { BrowserWindow.getAllWindows()[0]?.webContents.setUserAgent(userAgent); }",
                original
            );
        }
    }

    [Fact]
    public async Task Clips_at_the_padding_box_of_a_transformed_ancestor_as_drawn_and_not_along_a_screen_axis_no_clipping_axis_of_a_turned_ancestor_runs_along()
    {
        await InViewAsync(Button("Scaled"));
        await InViewAsync(Button("ScaledHalf"), 0.4);
        await Expect.That(Button("ScaledHalf")).Not.ToBeInViewportAsync(ratio: 0.6);
        await InViewAsync(Button("Mirrored"));
        await OutOfViewAsync(Button("Bordered"));
        await InViewAsync(Button("Upright"));
        await OutOfViewAsync(Button("InBorder"));
        await InViewAsync(Button("Tilted"));
        await InViewAsync(Button("Leaning"));
        await OutOfViewAsync(Button("SkewedOut"));
    }

    [Fact]
    public async Task Clips_at_the_padding_box_of_an_ancestor_with_a_fractional_width_and_at_the_content_box_of_an_outer_svg()
    {
        await OutOfViewAsync(Button("Beyond"));
        await OutOfViewAsync(Button("Before"));
        await OutOfViewAsync(Button("ScaledBeyond"));
        await InViewAsync(Button("Filling"));
        await InViewAsync(Button("Thinnest"));
        await OutOfViewAsync(Link("UnderBorder"));
        await OutOfViewAsync(Link("InPadding"));
    }

    [Fact]
    public async Task Clips_a_shape_at_the_viewport_of_a_nested_svg_where_its_attributes_viewBox_and_transforms_place_it()
    {
        await OutOfViewAsync(Link("Outside"));
        await InViewAsync(Link("Turned"));
        await InViewAsync(Link("ShiftedIn"));
        await OutOfViewAsync(Link("ShiftedOut"));
        await InViewAsync(Link("Viewed"));
        await InViewAsync(Link("ViewedMoved"));
        await InViewAsync(Link("MeetIn"));
        await OutOfViewAsync(Link("MeetOut"));
        await OutOfViewAsync(Link("SliceOut"));
    }

    [Fact]
    public async Task Clips_a_shape_on_both_axes_of_a_nested_svg_whose_overflow_x_hides_or_clips_and_not_under_overflow_auto()
    {
        await InViewAsync(Link("Scrollable"));
        await OutOfViewAsync(Link("Below"));
    }

    [Fact]
    public async Task Clips_an_element_in_a_foreignObject_at_its_box_as_its_attributes_style_and_transform_draw_it()
    {
        await OutOfViewAsync(Button("InForeign"));
        await InViewAsync(Button("Styled"));
        await InViewAsync(Button("Placed"));
        await InViewAsync(Button("Widened"));
        await OutOfViewAsync(Button("SidewaysPast"));
        await InViewAsync(Button("SidewaysBelow"));
    }

    [Fact]
    public async Task Measures_through_the_tree_as_drawn_a_slotted_element_by_its_shadow_tree_and_one_in_the_top_layer_by_no_ancestor()
    {
        await InViewAsync(Button("Slotted"), 0.4);
        await Expect.That(Button("Slotted")).Not.ToBeInViewportAsync(ratio: 0.6);

        await RunAsync("() => { document.querySelector('dialog')?.showModal(); return null; }");
        try
        {
            await InViewAsync(Button("InDialog"));
        }
        finally
        {
            await RunAsync("() => { document.querySelector('dialog')?.close(); return null; }");
        }

        await RunAsync("() => { document.getElementById('pop')?.showPopover(); return null; }");
        try
        {
            await InViewAsync(Button("InPopover"));
        }
        finally
        {
            await RunAsync("() => { document.getElementById('pop')?.hidePopover(); return null; }");
        }
    }

    [Fact]
    public async Task Clips_by_body_only_when_html_has_non_visible_overflow_or_either_element_has_containment()
    {
        await RunAsync(
            """
            () => {
              const button = document.createElement('button');
              button.id = 'body-probe';
              button.textContent = 'BodyProbe';
              button.style.cssText = 'position:relative;left:150px;width:40px;height:20px;padding:0;border:0;display:block';
              document.body.prepend(button);
              document.body.style.cssText = 'margin:0;width:100px;height:40px;overflow:hidden';
              return null;
            }
            """
        );
        try
        {
            var probe = Button("BodyProbe");
            // Default html overflow: visible lets body's overflow propagate to the viewport.
            await InViewAsync(probe);

            // Non-visible overflow on html stops propagation, so body clips at its own box.
            await RunAsync("() => { document.documentElement.style.overflow = 'hidden'; return null; }");
            await OutOfViewAsync(probe);

            // Containment on html also stops propagation.
            await RunAsync(
                """
                () => {
                  document.documentElement.style.overflow = '';
                  document.documentElement.style.contain = 'layout';
                  return null;
                }
                """
            );
            await OutOfViewAsync(probe);

            // Paint containment on body stops propagation and clips body itself even without overflow.
            await RunAsync(
                """
                () => {
                  document.documentElement.style.contain = '';
                  document.body.style.overflow = '';
                  document.body.style.contain = 'paint';
                  return null;
                }
                """
            );
            await OutOfViewAsync(probe);
        }
        finally
        {
            await RunAsync(
                """
                () => {
                  document.getElementById('body-probe')?.remove();
                  document.documentElement.style.cssText = '';
                  document.body.style.cssText = '';
                  return null;
                }
                """
            );
        }
    }

    [Fact]
    public async Task Clips_by_body_at_its_own_box_in_quirks_mode_where_its_client_size_reports_the_viewports()
    {
        await LoadAsync(ViewportPages.QuirksPage);
        try
        {
            await OutOfViewAsync(Button("QuirkyPast"));
            await InViewAsync(Button("QuirkyIn"));
        }
        finally
        {
            await LoadAsync(ViewportPages.Page);
        }
    }

    [Fact]
    public async Task Clips_by_documentElement_only_under_paint_containment_inside_its_borders()
    {
        await RunAsync(
            """
            () => {
              const inside = document.createElement('button');
              inside.id = 'root-in';
              inside.textContent = 'RootIn';
              inside.style.cssText = 'position:relative;left:50px;width:30px;height:20px;padding:0;border:0;display:block';
              const outside = document.createElement('button');
              outside.id = 'root-out';
              outside.textContent = 'RootOut';
              outside.style.cssText = 'position:relative;left:105px;width:30px;height:20px;padding:0;border:0;display:block';
              document.body.prepend(outside);
              document.body.prepend(inside);
              document.documentElement.style.cssText = 'width:100px;height:60px;overflow:hidden';
              return null;
            }
            """
        );
        try
        {
            var inside = Button("RootIn");
            var outside = Button("RootOut");
            // Root overflow propagates to the viewport, so documentElement does not clip at 100px.
            await InViewAsync(outside);

            // Paint containment on documentElement clips at its own padding box inside its borders.
            await RunAsync(
                "() => { document.documentElement.style.cssText = 'width:100px;height:60px;border:10px solid;contain:paint'; return null; }"
            );
            await InViewAsync(inside);
            await OutOfViewAsync(outside);
        }
        finally
        {
            await RunAsync(
                """
                () => {
                  document.getElementById('root-in')?.remove();
                  document.getElementById('root-out')?.remove();
                  document.documentElement.style.cssText = '';
                  return null;
                }
                """
            );
        }
    }
}
