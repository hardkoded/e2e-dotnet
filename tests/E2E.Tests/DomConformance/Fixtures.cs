// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Crosscheck;

namespace E2E.Tests.DomConformance;

/// <summary>A page every intake reads (upstream's <c>Page</c> of <c>fixtures.ts</c>: a cross-check fixture page with the labels to query beyond the reference read).</summary>
/// <param name="Name">The page's name, which names its golden file.</param>
/// <param name="Html">The body of the page.</param>
/// <param name="Labels">Extra labels to query in <see cref="Queries"/> when the reference read omits them.</param>
public sealed record ConformancePage(string Name, string Html, IReadOnlyList<string>? Labels = null);

/// <summary>
/// The pages every intake reads: the web engine's cross-check pages, and the frame and locator pages below. None of the cross-check
/// pages has a frame a read enters, and frames are where the engines' readers and projections were written apart, so these cover what
/// those leave out. The locator pages cover cases that only locator queries distinguish and page reads don't show (upstream's
/// <c>fixtures.ts</c>).
/// </summary>
public static class DomConformanceFixtures
{
    private static readonly IReadOnlyList<FixturePage> FramePages =
    [
        new(
            "frame with a border and padding",
            """
            <h1>Outside</h1>
            <iframe title="Offers" style="width:300px;height:120px;border:3px solid;padding:5px"
              srcdoc="<h2>Inside</h2><button>Accept</button><a href='/terms'>Terms</a>"></iframe>
            """
        ),
        new(
            "nested, hidden, off-site, and overflowing frames",
            """
            <iframe title="Outer" style="width:400px;height:200px"
              srcdoc="<p>Outer text</p><iframe title='Inner' style='width:200px;height:80px' srcdoc='<button>Deep</button>'></iframe>"></iframe>
            <iframe title="Hidden" style="visibility:hidden;width:100px;height:50px" srcdoc="<button>Unseen</button>"></iframe>
            <iframe title="Elsewhere" style="width:100px;height:50px" src="data:text/html,<button>Opaque</button>"></iframe>
            <iframe title="Overflowing" style="width:120px;height:40px"
              srcdoc="<button style='width:400px;height:200px;border:4px solid'>Wide</button>"></iframe>
            """
        ),
        new(
            "frame in a shadow root",
            """
            <div id="frame-host"></div>
            <script>
              document.getElementById('frame-host').attachShadow({ mode: 'open' }).innerHTML =
                '<iframe title="Shadowed" style="width:200px;height:60px" srcdoc="<button>In a shadow frame</button>"></iframe>';
            </script>
            """
        ),
    ];

    private static readonly IReadOnlyList<ConformancePage> LocatorPages =
    [
        new(
            "labels beside a name from content",
            """
            <button>Contacts</button>
            <div role="tab" aria-label="Contacts">C</div>
            <div id="shadow-email"></div>
            <label for="email">Email</label><input id="email" data-testid="light-email">
            <label for="x">Email <span aria-hidden="true">*</span></label><input id="x" data-testid="starred-email">
            <label id="other-label">Other</label><input aria-label="Name" aria-labelledby="other-label">
            <canvas><button aria-label="Chart options">Options</button></canvas>
            <script>
              document.getElementById('shadow-email').attachShadow({ mode: 'open' }).innerHTML =
                '<label>Email <input data-testid="shadow-email"></label>';
            </script>
            """,
            // The reader skips canvas fallback content, so the reference read produces no query for this button.
            ["Chart options"]
        ),
    ];

    public static readonly IReadOnlyList<ConformancePage> Pages =
    [
        .. CrosscheckFixtures.FixturePages.Select(page => new ConformancePage(page.Name, page.Html)),
        .. FramePages.Select(page => new ConformancePage(page.Name, page.Html)),
        .. LocatorPages,
    ];
}
