// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.KeyboardShadowFocus;

/// <summary>The <c>it</c> of keyboard-shadow-focus.test.ts that sits outside any <c>describe</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class KeyboardShadowFocusTests
{
    [Fact]
    public async Task Does_not_mistake_the_iframe_host_for_an_editable_control_when_its_read_only_field_has_focus()
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.EvaluateAsync(
                """
                async () => {
                  const frame = document.createElement('iframe');
                  const loaded = new Promise((resolve) => { frame.addEventListener('load', () => resolve(), { once: true }); });
                  frame.srcdoc = '<input id="stop" readonly>';
                  document.body.append(frame);
                  await loaded;
                  frame.contentDocument.getElementById('stop').focus();
                }
                """
            );

            var error = await Assert.ThrowsAsync<EngineException>(() =>
                session.TypeTextAsync("lost", replace: false, CancellationToken.None)
            );

            Assert.Equal("NOT_ACTIONABLE", error.Code);
        }
    }

    [Theory]
    [InlineData("focus")]
    [InlineData("press")]
    public async Task Leaves_focus_and_the_key_on_the_focused_field_when_it_targets_an_SVG_button_that_cannot_take_focus_as_Playwright_does(
        string kind
    )
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.EvaluateAsync(
                """
                () => {
                  document.body.innerHTML = '<input id="note"><svg width="200" height="50"><g id="zoom" role="button" aria-label="Zoom in"><rect width="60" height="30"></rect></g></svg>';
                  const note = document.getElementById('note');
                  const log = (entry) => { document.body.dataset.log = `${document.body.dataset.log ?? ''}${entry};`; };
                  note.addEventListener('keydown', (event) => log(`note got ${event.key}`));
                  note.addEventListener('blur', () => log('note blurred'));
                  document.getElementById('zoom').addEventListener('keydown', (event) => log(`zoom got ${event.key}`));
                  note.focus();
                }
                """
            );
            var zoom = Assert.Single(
                await session.LocateAsync(
                    WebLocators.SelectorNode("#zoom"),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            LocatorAction action = kind == "press" ? new LocatorAction.Press("Enter") : new LocatorAction.Focus();
            await session.PerformAsync(zoom, action, CancellationToken.None);
            Assert.Equal(
                ["note", kind == "press" ? "note got Enter;" : ""],
                await page.EvaluateAsync<string[]>(
                    "() => [document.activeElement?.id, document.body.dataset.log ?? '']"
                )
            );
        }
    }

    [Fact]
    public async Task Blurs_a_focused_SVG_button_before_focusing_a_contenteditable_so_its_focusout_has_no_relatedTarget_as_Playwright_does()
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.EvaluateAsync(
                """
                () => {
                  document.body.innerHTML = '<svg width="160" height="40"><g id="palette" tabindex="0" role="button" aria-label="Pick a color"><rect width="160" height="40"></rect></g></svg><div id="notes" contenteditable>Diagram notes</div>';
                  const palette = document.getElementById('palette');
                  palette.addEventListener('focusout', (event) => { document.body.dataset.related = event.relatedTarget?.id ?? 'null'; });
                  palette.focus();
                }
                """
            );
            var notes = Assert.Single(
                await session.LocateAsync(
                    WebLocators.SelectorNode("#notes"),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            await session.PerformAsync(notes, new LocatorAction.Focus(), CancellationToken.None);
            Assert.Equal(
                ["notes", "null"],
                await page.EvaluateAsync<string[]>("() => [document.activeElement?.id, document.body.dataset.related]")
            );
        }
    }

    [Fact]
    public async Task Keeps_focus_on_an_editor_when_press_targets_a_part_of_it_that_cannot_take_focus()
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.EvaluateAsync(
                """
                () => {
                  document.body.innerHTML = '<div id="editor" contenteditable><p>Alpha</p><p id="part">Beta</p></div>';
                  document.getElementById('editor').focus();
                  getSelection().collapse(document.getElementById('part').firstChild, 4);
                }
                """
            );
            var part = Assert.Single(
                await session.LocateAsync(
                    WebLocators.SelectorNode("#part"),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            await session.PerformAsync(part, new LocatorAction.Press("Y"), CancellationToken.None);
            Assert.Equal(
                ["editor", "BetaY"],
                await page.EvaluateAsync<string[]>(
                    "() => [document.activeElement?.id, document.getElementById('part').textContent]"
                )
            );
        }
    }
}
