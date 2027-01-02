// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.HiddenFrames;

/// <summary>
/// Upstream's <c>describe('a node inside a hidden frame')</c> (<c>packages/web/tests/integration/hidden-frames.test.ts</c>, e2e-inc/e2e#1549,
/// <c>08b102a</c>): a node inside a hidden frame reads as hidden. The frame element's own hidden state, read in the document around it,
/// counts for every node in its document and in the frames nested under it. A <c>visible</c> or role query there matches nothing, under an
/// index too, as neither matches a hidden node.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ANodeInsideAHiddenFrameTests : IAsyncLifetime
{
    private const string Document = """
        <iframe id="hidden" style="visibility: hidden" srcdoc="<button>Hidden</button>"></iframe>
        <div style="visibility: hidden">
          <iframe id="hidden-parent" srcdoc="<button>Hidden parent</button>"></iframe>
          <iframe id="override" style="visibility: visible" srcdoc="<button>Override</button>"></iframe>
        </div>
        <iframe id="outer" style="visibility: hidden" srcdoc="<iframe id='inner' srcdoc='<button>Nested</button>'></iframe>"></iframe>
        <iframe id="aria-hidden" aria-hidden="true" srcdoc="<button>Zoom in</button>"></iframe>
        <div aria-hidden="true"><iframe id="aria-hidden-parent" srcdoc="<button>Send</button>"></iframe></div>
        <iframe id="zero-size" style="width: 0; height: 0; border: 0" srcdoc="<button>Pay</button>"></iframe>
        """;

    private static readonly LocatorExpression Button = WebLocators.SelectorNode("button");

    private static readonly LocatorExpression RoleButton = new() { Kind = "role", Role = "button" };

    private static readonly LocatorExpression VisibleButton = new()
    {
        Kind = "role",
        Role = "button",
        Visible = true,
    };

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _session = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await _session.OpenAsync("about:blank", CancellationToken.None);
        _page = WebEngineAdapter.SurfaceOf(_session)!.Page();
        await _page.SetContentAsync(Document);
        await _page
            .FrameLocator("#outer")
            .FrameLocator("#inner")
            .GetByRole(AriaRole.Button)
            .WaitForAsync(new() { State = WaitForSelectorState.Attached });
    }

    public async Task DisposeAsync() => await _session.DisposeAsync();

    /// <summary>Wraps <paramref name="source"/> in <c>frame</c> scopes, outermost first, as a <c>Browser.FrameLocator</c> chain does.</summary>
    private static LocatorExpression WithinFrames(string[] selectors, LocatorExpression source) =>
        selectors.Reverse().Aggregate(source, (inner, selector) => WebLocators.FrameNode(selector, inner));

    private Task<IReadOnlyList<SemanticNode>> LocateAsync(string[] frames, LocatorExpression source) =>
        _session.LocateAsync(WithinFrames(frames, source), Timeout, CancellationToken.None);

    [Fact]
    public async Task Reads_as_hidden_when_its_frame_an_ancestor_of_the_frame_or_an_enclosing_frame_is_hidden()
    {
        foreach (var frames in new[] { new[] { "#hidden" }, ["#hidden-parent"], ["#outer", "#inner"] })
        {
            var match = Assert.Single(await LocateAsync(frames, Button));
            Assert.True(match.States?.Hidden);
        }
    }

    [Fact]
    public async Task Reads_as_shown_in_a_frame_that_shows_itself_again_under_a_hidden_ancestor()
    {
        var match = Assert.Single(await LocateAsync(["#override"], Button));
        Assert.False(match.States?.Hidden ?? false);
    }

    [Fact]
    public async Task Is_no_match_of_a_visible_or_role_query_indexed_or_not()
    {
        // An index is taken outside the frame scope, as Browser.FrameLocator(...).GetByRole(...).First() builds it.
        var expressions = new Func<string, LocatorExpression>[]
        {
            frame => WithinFrames([frame], VisibleButton),
            frame => new LocatorExpression
            {
                Kind = "index",
                Source = WithinFrames([frame], VisibleButton),
                Index = 0,
            },
            frame => WithinFrames([frame], RoleButton),
        };
        foreach (var expression in expressions)
        {
            Assert.Empty(await _session.LocateAsync(expression("#hidden"), Timeout, CancellationToken.None));
            Assert.Single(await _session.LocateAsync(expression("#override"), Timeout, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Is_a_match_of_a_role_query_in_a_frame_that_only_aria_hidden_hides_from_its_parent_document()
    {
        foreach (var frames in new[] { new[] { "#aria-hidden" }, ["#aria-hidden-parent"] })
        {
            Assert.Single(await LocateAsync(frames, RoleButton));
        }
    }

    [Fact]
    public async Task Is_a_match_of_a_role_query_in_a_frame_with_no_size()
    {
        Assert.Single(await LocateAsync(["#zero-size"], RoleButton));
    }

    [Fact]
    public async Task Reads_as_shown_once_the_frame_shows_again()
    {
        await _page.Locator("#hidden").EvaluateAsync("frame => { frame.style.visibility = 'visible'; }");

        var match = Assert.Single(await LocateAsync(["#hidden"], Button));
        Assert.False(match.States?.Hidden ?? false);
    }

    [Fact]
    public async Task Reports_a_stale_match_while_it_waits_on_a_hidden_frame_the_locator_no_longer_picks()
    {
        await _page.SetContentAsync(
            "<iframe id=\"first\" data-active hidden srcdoc=\"<button>Go</button>\"></iframe><iframe id=\"second\" srcdoc=\"<button>Go</button>\"></iframe>"
        );
        var node = (await LocateAsync(["iframe[data-active]"], Button))[0];
        await _page.EvaluateAsync(
            "() => { setTimeout(() => { document.getElementById('first').removeAttribute('data-active'); document.getElementById('second').setAttribute('data-active', ''); }, 300); }"
        );

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            _session.PerformAsync(node, new LocatorAction.Tap(), CancellationToken.None)
        );

        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
    }
}
