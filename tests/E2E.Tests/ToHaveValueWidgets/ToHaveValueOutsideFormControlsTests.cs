// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.ToHaveValueWidgets;

/// <summary>
/// Upstream's <c>describe('toHaveValue outside form controls')</c> (<c>packages/e2e/tests/integration/to-have-value-widgets.test.ts</c>).
/// Upstream runs a suite of tests and reads each result from its one <c>it</c>; here each of the suite's tests is a session of its own.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ToHaveValueOutsideFormControlsTests
{
    private const string Refused =
        "no value (not a form control, or a label of a secure field whose value is withheld)";

    private static readonly string Page = string.Concat(
        """<div role="slider" aria-label="Volume" aria-valuenow="50" tabindex="0"></div>""",
        """<div role="slider" aria-label="Power" aria-valuenow="1" aria-valuetext="On" tabindex="0"></div>""",
        """<div role="spinbutton" aria-label="Seats" aria-valuenow="3" tabindex="0"></div>""",
        """<div role="progressbar" aria-label="Upload" aria-valuenow="40"></div>""",
        """<progress aria-label="Download" value="7" max="10"></progress>""",
        """<meter aria-label="Disk" value="0.5"></meter>""",
        """<input type="range" aria-label="Native" value="30" aria-valuetext="Thirty">""",
        """<div role="progressbar" aria-label="Pending"></div>""",
        """<div role="progressbar" aria-label="Blank" aria-valuenow=""></div>""",
        """<progress aria-label="Over" value="20" max="10"></progress>""",
        """<progress aria-label="Invalid" value="abc"></progress>""",
        """<meter aria-label="Full" value="150" max="100"></meter>""",
        """<div role="slider" aria-label="Blank text" aria-valuenow="50" aria-valuetext="" tabindex="0"></div>""",
        """<div role="spinbutton" aria-label="Month" contenteditable aria-valuenow="5" aria-valuetext="May">05</div>""",
        """<div role="scrollbar" aria-label="Page" aria-controls="x" aria-valuenow="20" tabindex="0"></div>""",
        """<progress aria-label="Indeterminate"></progress>""",
        """<div role="progressbar" aria-label="Stray" value="20"></div>""",
        """<progress aria-label="Mixed" value="7" max="10" aria-valuenow="70"></progress>""",
        """<div role="slider" aria-label="Spaced text" aria-valuenow="50" aria-valuetext="  " tabindex="0"></div>""",
        """<div role="slider" aria-label="Padded" aria-valuetext=" On " tabindex="0"></div>""",
        """<meter aria-label="Unset"></meter>""",
        """<progress aria-label="Zero max" value="5" max="0"></progress>""",
        """<progress aria-label="Negative" value="-3" max="10"></progress>""",
        """<meter aria-label="Below min" value="1" min="5" max="10"></meter>""",
        """<meter aria-label="Inverted" value="8" min="5" max="2"></meter>""",
        """<div role="slider" aria-label="Bare" tabindex="0"></div>""",
        """<svg><progress role="progressbar" aria-label="Foreign" data-testid="foreign" value="5"></progress></svg>"""
    );

    [Fact]
    public async Task Reads_a_range_widget_keeps_a_native_input_and_refuses_a_widget_with_no_value()
    {
        // 'reads range widgets'
        await RunWithScreenAsync(Page, async session =>
        {
            var screen = session.Screen;
            (string Role, string Name, string Value)[] reads =
            [
                ("slider", "Volume", "50"),
                ("slider", "Power", "On"),
                ("spinbutton", "Seats", "3"),
                ("progressbar", "Upload", "40"),
                ("progressbar", "Download", "7"),
                ("meter", "Disk", "0.5"),
                ("slider", "Native", "30"),
                ("progressbar", "Over", "10"),
                ("progressbar", "Invalid", "0"),
                ("meter", "Full", "100"),
                ("slider", "Blank text", "50"),
                ("spinbutton", "Month", "05"),
                ("scrollbar", "Page", "20"),
                ("progressbar", "Mixed", "70"),
                ("progressbar", "Zero max", "1"),
                ("progressbar", "Negative", "0"),
                ("meter", "Below min", "5"),
                ("meter", "Inverted", "5"),
                ("slider", "Bare", ""),
                ("slider", "Spaced text", "50"),
                ("slider", "Padded", " On "),
            ];
            foreach (var (role, name, value) in reads)
            {
                await Expect.That(screen.GetByRole(role, name)).ToHaveValueAsync(value);
            }

            await Expect.That(screen.GetByRole("slider", "Volume")).Not.ToHaveValueAsync("51");
            Assert.Equal("On", await screen.GetByRole("slider", "Power").InputValueAsync());
        });

        // The 'still refuses ...' tests.
        await RefusesAsync(screen => screen.GetByRole("progressbar", "Pending"), "");
        await RefusesAsync(screen => screen.GetByRole("progressbar", "Blank"), "");
        await RefusesAsync(screen => screen.GetByRole("progressbar", "Indeterminate"), "");
        await RefusesAsync(screen => screen.GetByRole("progressbar", "Stray"), "20");
        await RefusesAsync(screen => screen.GetByRole("meter", "Unset"), "0");
        await RefusesAsync(screen => screen.GetByTestId("foreign"), "5");
        await RefusesAsync(
            screen => screen.GetByRole("option", "Cash"),
            "cash",
            """<select aria-label="Payment"><option value="card">Card</option><option value="cash">Cash</option></select>"""
        );

        // 'never runs a range widget value getter while finding another field'
        await RunWithScreenAsync("", async session =>
        {
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      customElements.define('upload-progress', class extends HTMLElement {
                        get value() { throw new Error('upload-progress: not ready'); }
                      });
                      document.body.innerHTML = '<label>Email <input value="ada@example.test"></label><upload-progress role="progressbar" aria-label="Upload"></upload-progress>';
                    }
                    """
                );
            var email = session.Screen.GetByLabel("Email", exact: true);
            await Expect.That(email).ToHaveCountAsync(1);
            await Expect.That(email).ToHaveValueAsync("ada@example.test");
        });

        // 'never runs a customized built-in value getter'
        await RunWithScreenAsync("", async session =>
        {
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      customElements.define('throwing-progress', class extends HTMLProgressElement {
                        get value() { throw new Error('upload not ready'); }
                      }, { extends: 'progress' });
                      customElements.define('percent-progress', class extends HTMLProgressElement {
                        get value() { return 100; }
                      }, { extends: 'progress' });
                      document.body.innerHTML = '<input aria-label="Email" value="ada">' +
                        '<progress is="throwing-progress" aria-label="Upload" value="1" max="10"></progress>' +
                        '<progress is="percent-progress" aria-label="Percent" value="20" max="10"></progress>';
                    }
                    """
                );
            Assert.Equal("ada", await session.Screen.GetByLabel("Email", exact: true).InputValueAsync());
            await Expect.That(session.Screen.GetByRole("progressbar", "Upload")).ToHaveValueAsync("1");
            await Expect.That(session.Screen.GetByRole("progressbar", "Percent")).ToHaveValueAsync("10");
        });

        // 'reads a form control adopted from another frame as before'
        await RunWithScreenAsync("", async session =>
        {
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      const frame = document.createElement('iframe');
                      document.body.append(frame);
                      const moved = frame.contentDocument.createElement('input');
                      moved.type = 'number';
                      moved.setAttribute('aria-label', 'Moved number');
                      moved.setAttribute('aria-valuetext', 'Unset');
                      Object.assign(window, { adopted: moved });
                      document.body.append(moved);
                    }
                    """
                );
            Assert.Equal(
                "false",
                await session
                    .Web()
                    .EvaluateAsync<string>(
                        "() => [...document.querySelectorAll('[aria-label=\"Moved number\"]')].map((el) => el instanceof HTMLElement).join()"
                    )
            );
            Assert.Equal("", await session.Screen.GetByLabel("Moved number", exact: true).InputValueAsync());
        });

        // 'clamps a progress adopted from another frame'
        await RunWithScreenAsync("", async session =>
        {
            await session
                .Web()
                .EvaluateAsync<object>(
                    """
                    () => {
                      const frame = document.createElement('iframe');
                      document.body.append(frame);
                      const moved = frame.contentDocument.createElement('progress');
                      moved.setAttribute('aria-label', 'Moved');
                      moved.setAttribute('value', '20');
                      moved.setAttribute('max', '10');
                      Object.assign(window, { adopted: moved });
                      document.body.append(moved);
                    }
                    """
                );
            Assert.Equal(
                "false",
                await session
                    .Web()
                    .EvaluateAsync<string>(
                        "() => [...document.querySelectorAll('[aria-label=\"Moved\"]')].map((el) => el instanceof HTMLElement).join()"
                    )
            );
            await Expect.That(session.Screen.GetByRole("progressbar", "Moved")).ToHaveValueAsync("10");
        });
    }

    private static Task RefusesAsync(Func<Screen, Locator> locator, string value, string? body = null) =>
        RunWithScreenAsync(body ?? Page, async session =>
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Expect.That(locator(session.Screen)).ToHaveValueAsync(value, TimeSpan.FromMilliseconds(300))
            );
            Assert.True(error.Message.Contains(Refused, StringComparison.Ordinal), error.Message);
        });
}
