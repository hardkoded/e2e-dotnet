// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using static E2E.Electron.Tests.NodeOps.NodeOpsWindow;
using Ops = E2E.Electron.InPage.NodeOps;

namespace E2E.Electron.Tests.NodeOps;

/// <summary>Ported from <c>describe('waitReady')</c> in upstream's <c>packages/electron/tests/integration/node-ops.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class WaitReadyTests(NodeOpsWindow fixture) : IClassFixture<NodeOpsWindow>
{
    private static readonly Regex Inert = new(
        @"it is inert \(a modal or the app blocks it\)",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    private TestWindow Window => fixture.Window;

    private Task<JsonElement> Run(int node, string name, params object?[] args) => fixture.Run(node, name, args);

    private Task<int> Element(string selector) => fixture.Element(selector);

    private static string Select(string id) => $"""<select id="{id}"><option>A</option><option>B</option></select>""";

    /// <summary><c>'ready'</c>, or the error <c>waitReady</c> gave up with.</summary>
    private async Task<object> Ready(string selector, string check, params object?[] args)
    {
        var timeout = TimeSpan.FromMilliseconds(300);
        var operation = OperationContext.Test with
        {
            Signal = CancellationToken.None,
            Timeout = timeout,
            RunId = "run",
            AttemptId = "attempt",
        };
        var target = new WaitTarget(
            fixture.DevTools,
            new AppWindow(Window.Page, 1),
            await Element(selector),
            operation,
            new Deadline(timeout, TimeProvider.System),
            TimeProvider.System
        );
        try
        {
            await Actionability.WaitReadyAsync(target, check, args);
            return "ready";
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private Task<object> Selects(string selector) => Ready(selector, Ops.CheckSelect, new { label = "B" });

    private Task ShowModals(params string[] ids) =>
        Window.InPageAsync<object>("(shown) => shown.forEach((id) => document.getElementById(id).showModal())", ids);

    private static void AssertReady(object result) => Assert.Equal("ready", result);

    private static void AssertInert(object result)
    {
        var error = Assert.IsAssignableFrom<Exception>(result);
        Assert.Matches(Inert, error.Message);
    }

    [Fact]
    public async Task Refuses_a_control_outside_an_open_modal_dialog_a_file_input_too_and_not_one_inside_it()
    {
        await Window.SetContentAsync(
            """<input id="file" type="file"><dialog id="modal"><input id="inside"></dialog>"""
        );
        AssertReady(await Ready("#file", Ops.CheckFileInput));
        await ShowModals("modal");
        AssertInert(await Ready("#file", Ops.CheckFileInput));
        AssertReady(await Ready("#inside", Ops.CheckEditable));
    }

    [Fact]
    public async Task Takes_a_modal_dialog_in_a_shadow_root_as_open_and_a_modal_under_an_inert_element_as_out_of_its_reach_as_Chromium_does()
    {
        await Window.SetContentAsync(
            """
            <input id="file" type="file"><span id="host"></span><div inert><dialog id="nested"><input id="free"></dialog></div><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<dialog><p>Shadow modal</p></dialog>';
                </script>
            """
        );
        await Window.InPageAsync<object>(
            "() => document.getElementById('host').shadowRoot.querySelector('dialog').showModal()"
        );
        AssertInert(await Ready("#file", Ops.CheckFileInput));
        await Window.InPageAsync<object>(
            "() => document.getElementById('host').shadowRoot.querySelector('dialog').close()"
        );
        await ShowModals("nested");
        // What Chromium says: the input inside the modal takes focus.
        Assert.Equal(
            "free",
            await Window.InPageAsync<string>(
                """
                () => {
                  document.getElementById('free').focus();
                  return document.activeElement?.id;
                }
                """
            )
        );
        AssertReady(await Ready("#free", Ops.CheckEditable));
    }

    [Fact]
    public async Task Takes_an_open_modal_dialog_that_is_inert_itself_as_inert_with_its_controls()
    {
        await Window.SetContentAsync(
            $"""<dialog id="modal" inert>{Select("pick")}<input id="file" type="file"></dialog>"""
        );
        await ShowModals("modal");
        AssertEqual(
            """{"ok":false,"reason":"it is inert (a modal or the app blocks it)"}""",
            await Run(await Element("#pick"), Ops.CheckSelect, new { label = "B" })
        );
        AssertEqual(
            """{"ok":false,"reason":"it is inert (a modal or the app blocks it)"}""",
            await Run(await Element("#file"), Ops.CheckFileInput)
        );
        AssertInert(await Selects("#pick"));
    }

    [Fact]
    public async Task Takes_the_controls_of_a_modal_dialog_another_one_covers_as_inert_centred_over_it_or_not_and_the_top_ones_as_free()
    {
        foreach (var placed in new[] { "", "margin:0;left:0;top:0" })
        {
            await Window.SetContentAsync(
                $"""<dialog id="lower" style="width:300px;height:200px">{Select("under")}</dialog><dialog id="upper" style="{placed}">{Select("over")}</dialog>"""
            );
            await ShowModals("lower", "upper");
            AssertInert(await Selects("#under"));
            AssertReady(await Selects("#over"));
            // Closed, the top one leaves the one under it free again.
            await Window.InPageAsync<object>("() => document.getElementById('upper').close()");
            AssertReady(await Selects("#under"));
        }
    }

    [Fact]
    public async Task Reads_which_modal_dialog_is_on_top_from_Chromium_where_a_hit_test_at_a_dialogs_centre_would_not_tell()
    {
        // The top one lets clicks through its centre, as a full-screen positioner around a panel does.
        await Window.SetContentAsync(
            $"""<dialog id="lower" style="width:300px;height:200px">{Select("under")}</dialog><dialog id="upper" style="pointer-events:none;width:400px;height:300px;border:0;padding:0;background:transparent"><div style="pointer-events:auto;height:40px">{Select("over")}</div></dialog>"""
        );
        await ShowModals("lower", "upper");
        AssertReady(await Selects("#over"));
        AssertInert(await Selects("#under"));
        // The lower one is off screen, with no point to hit.
        await Window.SetContentAsync(
            $"""<dialog id="lower" style="margin:0;top:-500px;height:100px">{Select("under")}</dialog><dialog id="upper">{Select("over")}</dialog>"""
        );
        await ShowModals("lower", "upper");
        AssertInert(await Selects("#under"));
        // The top one opens from a component inside the lower one, so a hit at the lower one's centre lands in it.
        await Window.SetContentAsync(
            $$"""
            <dialog id="lower">{{Select("under")}}<span id="host"></span></dialog><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<dialog><p>Inner modal</p></dialog>';
                </script>
            """
        );
        await ShowModals("lower");
        await Window.InPageAsync<object>(
            "() => document.getElementById('host').shadowRoot.querySelector('dialog').showModal()"
        );
        AssertInert(await Selects("#under"));
    }

    [Fact]
    public async Task Refuses_a_control_a_closed_shadow_root_makes_inert_by_a_modal_dialog_or_an_inert_slot_which_no_page_side_walk_reaches()
    {
        await Window.SetContentAsync(
            $$"""
            {{Select("background")}}<span id="host"></span><span id="component">{{Select("slotted")}}</span><script>
                  const root = document.getElementById('host').attachShadow({ mode: 'closed' });
                  root.innerHTML = '<dialog><p>Closed modal</p></dialog>';
                  globalThis.openClosedModal = () => root.querySelector('dialog').showModal();
                  document.getElementById('component').attachShadow({ mode: 'closed' }).innerHTML = '<div inert><slot></slot></div>';
                </script>
            """
        );
        AssertInert(await Selects("#slotted"));
        AssertReady(await Selects("#background"));
        await Window.InPageAsync<object>("() => globalThis.openClosedModal()");
        AssertInert(await Selects("#background"));
    }
}
