// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ModalDialogs;

/// <summary>
/// The modal show-order record, run as page code against a scripted dialog class: each opening of a dialog
/// <c>showModal()</c> has shown gets the next number, a <c>show-modal</c> command reopening one included; a call on a
/// dialog already open records nothing; a browser that fires no <c>beforetoggle</c> on a dialog is numbered by the
/// call; and a browser without <c>showModal</c> gets no record. Upstream's <c>modal-dialogs.test.ts</c> runs every case in the page
/// and, since e2e-inc/e2e#3954, across the page and its isolated world where the reader keeps the record.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ModalShowOrderRecordTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private Task<T> RunInAsync<T>(string world, string body) =>
        ModalDialogsHarness.RunInAsync<T>(chromium, world, body);

    private static string Script(string body) => body;

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Numbers_every_opening_and_a_dialog_closed_and_shown_again_gets_a_new_number(string world)
    {
        var numbers = await RunInAsync<int[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                if (!(order instanceof WeakMap)) return [];
                const first = new Dialog();
                const second = new Dialog();
                first.showModal();
                second.showModal();
                const before = [order.get(first), order.get(second)];
                first.close();
                first.showModal();
                return [...before, order.get(first)];
                """
            )
        );
        Assert.Equal([1, 2, 3], numbers);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Numbers_a_dialog_a_show_modal_command_reopens_so_it_outranks_one_shown_while_it_was_closed(
        string world
    )
    {
        var result = await RunInAsync<int?[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                const reopened = new Dialog();
                const between = new Dialog();
                reopened.showModal();
                reopened.close();
                between.showModal();
                reopened.openByCommand();
                // A dialog no showModal() call has seen stays unknown to the reader.
                const commandOnly = new Dialog();
                commandOnly.openByCommand();
                return [order.get(reopened), order.get(between), order.get(commandOnly) ?? null];
                """
            )
        );
        Assert.Equal([3, 2, null], result);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Records_nothing_for_a_call_on_a_dialog_already_open_and_installs_once_per_document(string world)
    {
        var result = await RunInAsync<string>(
            world,
            Script(
                """
                const { order, Dialog, record, again } = recorded();
                const lower = new Dialog();
                const upper = new Dialog();
                lower.showModal();
                upper.showModal();
                // The browser leaves `upper` on top, so the record must too.
                lower.showModal();
                const seen = [order.get(lower), order.get(upper)];
                const plain = new Dialog();
                plain.show();
                let threw = "";
                try { plain.showModal(); } catch (error) { threw = error.message; }
                const wrapped = Dialog.prototype.showModal;
                again();
                return JSON.stringify({
                  seen,
                  threw: threw.includes("already open"),
                  plain: order.get(plain) ?? null,
                  same: Reflect.get(record, KEY) === order && Dialog.prototype.showModal === wrapped,
                });
                """
            )
        );
        Assert.Equal("""{"seen":[1,2],"threw":true,"plain":null,"same":true}""", result);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Numbers_each_showModal_call_itself_on_a_browser_that_fires_no_beforetoggle_on_a_dialog(
        string world
    )
    {
        var numbers = await RunInAsync<int[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                const first = new Dialog();
                const second = new Dialog();
                first.firesToggle = false;
                second.firesToggle = false;
                first.showModal();
                second.showModal();
                first.showModal();
                return [order.get(first), order.get(second)];
                """
            )
        );
        Assert.Equal([1, 2], numbers);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Numbers_a_dialog_after_showModal_finishes_so_reentrant_beforetoggle_openings_stay_below_it(
        string world
    )
    {
        var numbers = await RunInAsync<int[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                const first = new Dialog();
                const second = new Dialog();
                first.showModal();
                first.close();
                first.addEventListener("beforetoggle", (event) => {
                  if (event.newState === "open" && !second.open) second.showModal();
                });
                first.showModal();
                return [order.get(first), order.get(second)];
                """
            )
        );
        Assert.Equal([3, 2], numbers);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Numbers_an_outer_dialog_before_an_inner_dialog_opened_reentrantly_from_its_autofocus_handler(
        string world
    )
    {
        var numbers = await RunInAsync<int[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                const outer = new Dialog();
                const inner = new Dialog();
                outer.onAutoFocus = () => { if (!inner.open) inner.showModal(); };
                outer.showModal();
                return [order.get(outer), order.get(inner)];
                """
            )
        );
        Assert.Equal([1, 2], numbers);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Leaves_a_browser_without_showModal_alone(string world)
    {
        var recorded = await RunInAsync<bool>(
            world,
            Script(
                """
                return KEY in install(undefined).record;
                """
            )
        );
        Assert.False(recorded);
    }

    [Theory]
    [InlineData("in the page")]
    [InlineData("in an isolated world")]
    public async Task Refuses_a_call_on_something_that_is_no_dialog_and_still_numbers_the_dialog_that_was_opening_around_it(
        string world
    )
    {
        var numbers = await RunInAsync<int[]>(
            world,
            Script(
                """
                const { order, Dialog } = recorded();
                const outer = new Dialog();
                const errors = [];
                outer.onAutoFocus = () => {
                  for (const value of [null, {}]) {
                    try { Dialog.prototype.showModal.call(value); errors.push("none"); }
                    catch (error) { errors.push(error instanceof TypeError ? "TypeError" : "other"); }
                  }
                };
                outer.showModal();
                if (errors.some((error) => error !== "TypeError")) return [];
                const next = new Dialog();
                next.showModal();
                return [order.get(outer), order.get(next)];
                """
            )
        );
        Assert.Equal([1, 2], numbers);
    }
}
