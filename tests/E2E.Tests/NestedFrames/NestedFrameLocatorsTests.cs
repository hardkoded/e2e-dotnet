// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.NestedFrames;

/// <summary>
/// Upstream's <c>describe('nested frame locators')</c> of <c>packages/web/tests/integration/nested-frames.test.ts</c>: a <c>frameLocator</c>
/// chain resolves each frame inside the one before it, and a located node's box is in the top-level viewport. The last three tests are
/// .NET-only.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class NestedFrameLocatorsTests
{
    private const string DeepDocument = "<button>Deep button</button>";
    private const string TwinFrame = "<iframe class=\"twin\" title=\"twin\" srcdoc=\"<p>twin</p>\"></iframe>";

    private static readonly string InnerDocument =
        "<button onclick=\"this.textContent = 'Inner clicked'\">Inner button</button>"
        + $"<iframe id=\"deep\" title=\"deep\" srcdoc=\"{Attribute(DeepDocument)}\"></iframe>";

    private static readonly string OuterDocument =
        $"<h2>Outer</h2><iframe id=\"inner\" title=\"inner\" style=\"border:7px solid;padding:5px\" srcdoc=\"{Attribute(InnerDocument)}\"></iframe>"
        + TwinFrame
        + TwinFrame;

    private static readonly string HostDocument =
        "<h1>Host</h1><iframe id=\"aside\" title=\"aside\" srcdoc=\"<p>aside</p>\"></iframe>"
        + TwinFrame
        + $"<iframe id=\"outer\" title=\"outer\" srcdoc=\"{Attribute(OuterDocument)}\"></iframe>";

    private const string ClippedInnerDocument =
        "<body style=\"margin:0\">"
        + "<button style=\"position:absolute;left:0;top:0;width:40px;height:20px\">Cut</button>"
        + "<button style=\"position:absolute;left:50px;top:0;width:40px;height:20px\">Gone</button>";

    private static readonly string ClippedOuterDocument =
        "<body style=\"margin:0;overflow:hidden\">"
        + $"<iframe id=\"inner\" title=\"inner\" style=\"position:absolute;left:190px;top:10px;width:100px;height:80px;border:0\" srcdoc=\"{Attribute(ClippedInnerDocument)}\"></iframe>";

    private static readonly string ClippedHostDocument =
        "<body style=\"margin:0\">"
        + $"<iframe id=\"outer\" title=\"outer\" style=\"width:200px;height:120px;border:0\" srcdoc=\"{Attribute(ClippedOuterDocument)}\"></iframe>";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static readonly LocatorExpression InnerButton = ButtonNamed("Inner button");

    private static readonly LocatorExpression DeepButton = ButtonNamed("Deep button");

    [Fact]
    public async Task Resolves_a_two_level_chain_and_taps_inside_the_innermost_frame()
    {
        await using var host = await HostAsync();

        var matches = await host.Session.LocateAsync(
            WithinFrames(["#outer", "#inner"], InnerButton),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Inner button"], matches.Select(node => node.Name));
        await host.Session.PerformAsync(matches[0], new LocatorAction.Tap(), CancellationToken.None);

        Assert.Equal(
            "Inner clicked",
            await host.Page.FrameLocator("#outer").FrameLocator("#inner").GetByRole(AriaRole.Button).InnerTextAsync()
        );
    }

    [Fact]
    public async Task Reports_a_located_nodes_box_in_the_top_level_viewport_past_each_frames_border_and_padding()
    {
        await using var host = await HostAsync();

        // The inner document's one button, by role alone (upstream's test shares a page where an earlier test renamed it).
        var button = new LocatorExpression { Kind = "role", Role = "button" };
        var node = (
            await host.Session.LocateAsync(WithinFrames(["#outer", "#inner"], button), Timeout, CancellationToken.None)
        )[0];

        // Playwright's own box for the same element, measured through both frames' borders and padding.
        var expected = (
            await host.Page.FrameLocator("#outer").FrameLocator("#inner").GetByRole(AriaRole.Button).BoundingBoxAsync()
        )!;
        Assert.Equal(expected.X, node.Rect!.X, 3);
        Assert.Equal(expected.Y, node.Rect.Y, 3);
        Assert.Equal(expected.Width, node.Rect.Width, 3);
        Assert.Equal(expected.Height, node.Rect.Height, 3);
    }

    [Fact]
    public async Task Resolves_a_three_level_chain_counting_the_last_frame_inside_the_second()
    {
        await using var host = await HostAsync();

        var matches = await host.Session.LocateAsync(
            WithinFrames(["#outer", "#inner", "#deep"], DeepButton),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Deep button"], matches.Select(node => node.Name));

        var missing = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.LocateAsync(WithinFrames(["#outer", "#deep"], DeepButton), Timeout, CancellationToken.None)
        );
        Assert.Equal("FRAME_NOT_FOUND", missing.Code);
        Assert.Equal("no frame matches #deep", missing.Message);
    }

    [Fact]
    public async Task Names_the_inner_selector_when_the_outer_frame_holds_no_such_frame_even_though_the_page_does()
    {
        await using var host = await HostAsync();

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.LocateAsync(WithinFrames(["#outer", "#aside"], InnerButton), Timeout, CancellationToken.None)
        );

        Assert.Equal("FRAME_NOT_FOUND", error.Code);
        Assert.Equal("no frame matches #aside", error.Message);
        Assert.True(error.Retryable);
    }

    [Fact]
    public async Task Reports_two_matching_frames_inside_the_outer_document_as_ambiguous_though_the_page_holds_one()
    {
        await using var host = await HostAsync();

        Assert.Equal(1, await host.Page.Locator(".twin").CountAsync());
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.LocateAsync(WithinFrames(["#outer", ".twin"], InnerButton), Timeout, CancellationToken.None)
        );

        Assert.Equal("FRAME_AMBIGUOUS", error.Code);
        Assert.Equal("2 frames match .twin", error.Message);
        Assert.False(error.Retryable);
    }

    [Fact]
    public async Task Rejects_a_frame_selector_that_matches_an_element_other_than_an_iframe_alone_or_beside_an_iframe_rather_than_reading_it_as_a_missing_frame()
    {
        await using var host = await HostAsync();

        var notIFrame = await Assert.ThrowsAsync<TestException>(() =>
            host.Session.LocateAsync(WithinFrames(["#outer", "h2"], InnerButton), Timeout, CancellationToken.None)
        );
        Assert.Equal("INVALID_LOCATOR", notIFrame.Code);
        Assert.Equal("the frame selector h2 matches an element that is not an <iframe>", notIFrame.Message);

        var ambiguous = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.LocateAsync(WithinFrames([":is(h1, #aside)"], InnerButton), Timeout, CancellationToken.None)
        );
        Assert.Equal("FRAME_AMBIGUOUS", ambiguous.Code);
    }

    [Fact]
    public async Task Enters_an_iframe_whose_role_attribute_is_document()
    {
        await using var host = await HostAsync("<iframe role=\"document\" srcdoc=\"<button>Save</button>\"></iframe>");

        var matches = await host.Session.LocateAsync(
            WithinFrames(["iframe"], ButtonNamed("Save")),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Save"], matches.Select(node => node.Name));
    }

    [Fact]
    public async Task Names_a_button_that_the_page_moves_into_a_frame_after_a_read_as_a_portal_does()
    {
        await using var host = await HostAsync(
            "<button id=\"delete\"><span>Delete</span></button><iframe id=\"portal\"></iframe>"
        );
        Assert.Equal(
            ["Delete"],
            (await host.Session.LocateAsync(ButtonNamed("Delete"), Timeout, CancellationToken.None)).Select(node =>
                node.Name
            )
        );
        await host.Page.EvaluateAsync(
            "() => document.querySelector('#portal').contentDocument.body.append(document.querySelector('#delete'))"
        );
        var matches = await host.Session.LocateAsync(
            WithinFrames(["#portal"], ButtonNamed("Delete")),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Delete"], matches.Select(node => node.Name));
    }

    [Fact]
    public async Task Observes_the_documents_inside_the_frames_of_a_frameset_page_unless_the_frameset_is_aria_hidden()
    {
        await using var host = await HostAsync(
            "<frameset cols=\"200,*\"><frame name=\"menu\"><frame name=\"main\"></frameset>"
        );
        await host.Page.EvaluateAsync(
            "() => { document.querySelector('frame[name=main]').contentDocument.body.innerHTML = '<button>Reboot router</button>'; }"
        );
        Assert.Equal("button", NodeNamed(await RootsAsync(host), "Reboot router")?.Role);
        await host.Page.EvaluateAsync("() => document.querySelector('frameset').setAttribute('aria-hidden', 'true')");
        Assert.Null(NodeNamed(await RootsAsync(host), "Reboot router"));
    }

    [Fact]
    public async Task Enters_each_frame_of_a_frameset_page_and_taps_inside_one()
    {
        static string Frame(string name, string html) =>
            $"<frame name=\"{name}\" src=\"data:text/html,{Uri.EscapeDataString(html)}\">";
        await using var host = await HostAsync(
            $"<frameset cols=\"200,*\">{Frame("menu", "<button onclick=\"this.textContent = 'Opened'\">Orders</button>")}{Frame("main", "<h1>Dashboard</h1>")}</frameset>"
        );
        var orders = await host.Session.LocateAsync(
            WithinFrames(["frame[name=menu]"], ButtonNamed("Orders")),
            Timeout,
            CancellationToken.None
        );
        await host.Session.PerformAsync(orders[0], new LocatorAction.Tap(), CancellationToken.None);
        Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["frame[name=menu]"], ButtonNamed("Opened")),
                Timeout,
                CancellationToken.None
            )
        );
        var heading = new LocatorExpression { Kind = "role", Role = "heading" };
        Assert.Equal(
            ["Dashboard"],
            (
                await host.Session.LocateAsync(
                    WithinFrames(["frame[name=main]"], heading),
                    Timeout,
                    CancellationToken.None
                )
            ).Select(node => node.Name)
        );
    }

    [Fact]
    public async Task Reads_a_has_or_hasNot_locator_from_the_same_frame_chain_inside_each_match_and_refuses_one_through_other_frames()
    {
        var notes = "<ul><li><strong>Call recap</strong></li><li>Draft</li></ul>";
        await using var host = await HostAsync(
            $"<iframe id=\"outer\" srcdoc=\"{Attribute($"<iframe id=\"notes\" srcdoc=\"{Attribute(notes)}\"></iframe>")}\"></iframe>"
        );
        var listitem = new LocatorExpression { Kind = "role", Role = "listitem" };
        var recap = new LocatorExpression
        {
            Kind = "text",
            Value = "Call recap",
            Exact = true,
        };
        var items = WithinFrames(["#outer", "#notes"], listitem);
        async Task<string[]> NamesAsync(LocatorExpression expression) =>
            [
                .. (await host.Session.LocateAsync(expression, Timeout, CancellationToken.None)).Select(node =>
                    node.Text!
                ),
            ];
        Assert.Equal(
            ["Call recap"],
            await NamesAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = items,
                    Has = WithinFrames(["#outer", "#notes"], recap),
                }
            )
        );
        Assert.Equal(
            ["Draft"],
            await NamesAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = items,
                    HasNot = WithinFrames(["#outer", "#notes"], recap),
                }
            )
        );
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.LocateAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = items,
                    Has = WithinFrames(["#outer"], recap),
                },
                Timeout,
                CancellationToken.None
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    [Fact]
    public async Task Rejects_a_positional_path_taken_by_an_inserted_sibling_and_an_ambiguous_path()
    {
        await using var host = await HostAsync("<iframe srcdoc=\"<button>Save</button>\"></iframe>");
        var save = NodeNamed(await RootsAsync(host), "Save")!;
        var probe = ForObservedTarget(save, ButtonNamed("Save"));
        Assert.Single(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        await host.Page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              const frame = document.querySelector('iframe');
              const sibling = frame.cloneNode(true);
              sibling.addEventListener('load', () => resolve(), { once: true });
              frame.before(sibling);
            })
            """
        );
        Assert.Empty(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        Assert.Empty(
            await host.Session.LocateAsync(
                ForObservedTarget(save, ButtonNamed("Save"), ["iframe"]),
                Timeout,
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task Rejects_matches_from_a_sibling_that_takes_the_observed_frame_position_for_one_probe()
    {
        await using var host = await HostAsync(
            "<iframe srcdoc=\"<button>Save</button><button>Save</button>\"></iframe>"
        );
        var save = NodeNamed(await RootsAsync(host), "Save")!;
        var probe = ForObservedTarget(save, ButtonNamed("Save"));
        await host.Page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              const sibling = document.createElement('iframe');
              sibling.srcdoc = '<button>Save</button>';
              sibling.addEventListener('load', () => resolve(), { once: true });
              document.querySelector('iframe').before(sibling);
            })
            """
        );
        Assert.Empty(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        await host.Page.EvaluateAsync("() => document.querySelector('iframe').remove()");
        Assert.Equal(2, (await host.Session.LocateAsync(probe, Timeout, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Rejects_a_unique_match_when_another_button_takes_the_observed_name()
    {
        await using var host = await HostAsync(
            "<iframe srcdoc=\"<button>Save</button><button>Reset</button>\"></iframe>"
        );
        var save = NodeNamed(await RootsAsync(host), "Save")!;
        var probe = ForObservedTarget(save, ButtonNamed("Save"));
        Assert.Single(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        await host.Page.EvaluateAsync(
            """
            () => {
              const buttons = document.querySelector('iframe').contentDocument.querySelectorAll('button');
              buttons[0].textContent = 'Reset';
              buttons[1].textContent = 'Save';
            }
            """
        );
        Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["iframe"], ButtonNamed("Save")),
                Timeout,
                CancellationToken.None
            )
        );
        Assert.Empty(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
    }

    // .NET-only: the probe reads its frames apart from FrameOfAsync, and no upstream `it` probes a frame hidden since the observation.
    [Fact]
    public async Task Matches_nothing_with_a_role_probe_once_the_observed_frame_is_hidden()
    {
        await using var host = await HostAsync("<iframe srcdoc=\"<button>Save</button>\"></iframe>");
        var save = NodeNamed(await RootsAsync(host), "Save")!;
        var probe = ForObservedTarget(save, ButtonNamed("Save"));
        Assert.Single(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        await host.Page.EvaluateAsync("() => { document.querySelector('iframe').style.visibility = 'hidden'; }");
        Assert.Empty(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
    }

    [Fact]
    public async Task Keeps_scopes_independent_across_repeated_checks_and_a_shared_ancestor()
    {
        await using var host = await HostAsync();
        var roots = await RootsAsync(host);
        var inner = NodeNamed(roots, "Inner button")!;
        var deep = NodeNamed(roots, "Deep button")!;
        var probe = ForObservedTarget(inner, InnerButton);
        Assert.Equal(
            [inner.FramePath],
            (await host.Session.LocateAsync(probe, Timeout, CancellationToken.None)).Select(node => node.FramePath)
        );
        Assert.Equal(
            [deep.FramePath],
            (
                await host.Session.LocateAsync(ForObservedTarget(deep, DeepButton), Timeout, CancellationToken.None)
            ).Select(node => node.FramePath)
        );
        Assert.Equal(
            [inner.FramePath],
            (await host.Session.LocateAsync(probe, Timeout, CancellationToken.None)).Select(node => node.FramePath)
        );
    }

    [Fact]
    public async Task Resolves_unions_positions_and_descendant_filters_inside_the_observed_document()
    {
        var rows =
            "<ul><li><button>Save</button><button>Reset</button></li><li aria-label=Single><button>Save</button></li></ul>";
        await using var host = await HostAsync($"<button>Reset</button><iframe srcdoc=\"{Attribute(rows)}\"></iframe>");
        var roots = await RootsAsync(host);
        var save = NodeNamed(roots, "Save")!;
        var row = NodeNamed(roots, "Single")!;
        var buttons = new LocatorExpression
        {
            Kind = "union",
            Left = ButtonNamed("Save"),
            Right = ButtonNamed("Reset"),
        };
        var matches = await host.Session.LocateAsync(ForObservedTarget(save, buttons), Timeout, CancellationToken.None);
        Assert.Equal(["Save", "Reset", "Save"], matches.Select(node => node.Name));
        var first = await host.Session.LocateAsync(
            ForObservedTarget(
                save,
                new LocatorExpression
                {
                    Kind = "index",
                    Source = buttons,
                    Index = 0,
                }
            ),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Save"], first.Select(node => node.Name));
        var rowsWithSave = new LocatorExpression
        {
            Kind = "filter",
            Source = new LocatorExpression { Kind = "role", Role = "listitem" },
            Has = ButtonNamed("Save"),
            HasNot = ButtonNamed("Reset"),
        };
        Assert.Equal(
            ["Save"],
            (
                await host.Session.LocateAsync(ForObservedTarget(row, rowsWithSave), Timeout, CancellationToken.None)
            ).Select(node => node.Text)
        );
    }

    [Fact]
    public async Task Checks_a_filter_after_an_indexed_value_match_in_the_observed_frame()
    {
        await using var host = await HostAsync(
            "<input value=\"shared\"><iframe srcdoc=\"<textarea aria-label=Notes>shared</textarea>\"></iframe>"
        );
        var notes = NodeNamed(await RootsAsync(host), "Notes")!;
        var source = new LocatorExpression
        {
            Kind = "index",
            Index = 0,
            Source = new LocatorExpression { Kind = "displayValue", Value = "shared" },
        };
        var matches = await host.Session.LocateAsync(
            ForObservedTarget(
                notes,
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = source,
                    HasText = "shared",
                    HasTextExact = true,
                }
            ),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Notes"], matches.Select(node => node.Name));
        Assert.Empty(
            await host.Session.LocateAsync(
                ForObservedTarget(
                    notes,
                    new LocatorExpression
                    {
                        Kind = "filter",
                        Source = source,
                        HasNotText = "shared",
                        HasNotTextExact = true,
                    }
                ),
                Timeout,
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task Rejects_frame_traversal_in_any_branch_of_an_observed_query()
    {
        await using var host = await HostAsync();
        var inner = NodeNamed(await RootsAsync(host), "Inner button")!;
        var nested = WithinFrames(["#deep"], DeepButton);
        LocatorExpression[] expressions =
        [
            new()
            {
                Kind = "index",
                Source = nested,
                Index = 0,
            },
            new()
            {
                Kind = "union",
                Left = nested,
                Right = InnerButton,
            },
            new()
            {
                Kind = "union",
                Left = InnerButton,
                Right = nested,
            },
            new()
            {
                Kind = "filter",
                Source = InnerButton,
                Has = nested,
            },
            new()
            {
                Kind = "filter",
                Source = InnerButton,
                HasNot = nested,
            },
        ];
        foreach (var expression in expressions)
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
                host.Session.LocateAsync(ForObservedTarget(inner, expression), Timeout, CancellationToken.None)
            );
            Assert.Equal("INVALID_LOCATOR", error.Code);
        }
    }

    [Theory]
    [InlineData("srcdoc", false)]
    [InlineData("srcdoc", true)]
    [InlineData("data", false)]
    [InlineData("data", true)]
    public async Task Does_not_read_a_replacement_document(string destination, bool cached)
    {
        await using var host = await HostAsync("<iframe srcdoc=\"<button>Save</button>\"></iframe>");
        var save = NodeNamed(await RootsAsync(host), "Save")!;
        var probe = ForObservedTarget(save, ButtonNamed("Save"));
        if (cached)
        {
            Assert.Single(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        }

        await host.Page.EvaluateAsync(
            """
            (kind) => new Promise((resolve) => {
              const frame = document.querySelector('iframe');
              const html = '<button>Save</button>';
              frame.addEventListener('load', () => resolve(), { once: true });
              if (kind === 'srcdoc') frame.srcdoc = html;
              else {
                frame.src = 'data:text/html,' + encodeURIComponent(html);
                frame.removeAttribute('srcdoc');
              }
            })
            """,
            destination
        );
        // As upstream asks in its engine's isolated world: on Chromium the reader's marks on an element are not visible to the page's
        // own scripts (e2e-inc/e2e#3954). On Firefox and WebKit the engine's world is the page's, so the same check runs there.
        Task<bool> WasRead() =>
            PageWorld.FrameEvaluateAsync<bool>(
                host.Page.Frames.First(frame => frame != host.Page.MainFrame),
                """
                () => {
                  const button = document.querySelector('button');
                  return Symbol.for('e2e.locate.reads') in button || Symbol.for('e2e.observation.ref') in button;
                }
                """
            );
        Assert.Empty(await host.Session.LocateAsync(probe, Timeout, CancellationToken.None));
        Assert.False(await WasRead());
        Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["iframe"], ButtonNamed("Save")),
                Timeout,
                CancellationToken.None
            )
        );
        Assert.True(await WasRead());
    }

    [Theory]
    [InlineData("open")]
    [InlineData("closed")]
    public async Task Distinguishes_same_named_frames_across_a_shadow_root(string mode)
    {
        await using var host = await HostAsync(
            $$"""
            <iframe name="panel" srcdoc="<button>Light</button>"></iframe>
            <div></div><script>
              document.querySelector('div').attachShadow({ mode: '{{mode}}' }).innerHTML =
                '<iframe role="group" name="panel" srcdoc="<button>Shadow</button>"></iframe>';
            </script>
            """
        );
        var roots = await RootsAsync(host);
        var light = NodeNamed(roots, "Light")!;
        var shadow = NodeNamed(roots, "Shadow")!;
        Assert.Empty(
            await host.Session.LocateAsync(
                ForObservedTarget(shadow, ButtonNamed("Shadow")),
                Timeout,
                CancellationToken.None
            )
        );
        var matches = await host.Session.LocateAsync(
            ForObservedTarget(light, ButtonNamed("Light")),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Light"], matches.Select(node => node.Name));
    }

    [Fact]
    public async Task Clips_a_located_box_to_the_part_the_outer_frame_shows()
    {
        await using var host = await HostAsync();
        await host.Page.SetContentAsync(ClippedHostDocument);
        await host
            .Page.FrameLocator("#outer")
            .FrameLocator("#inner")
            .GetByRole(AriaRole.Button, new() { Name = "Gone" })
            .WaitForAsync();

        var matches = await host.Session.LocateAsync(
            WithinFrames(["#outer", "#inner"], ButtonNamed("Cut")),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Cut"], matches.Select(node => node.Name));
        var node = matches[0];
        Assert.NotNull(node.Rect);
        Assert.Equal(190, node.Rect.X, 3);
        Assert.Equal(10, node.Rect.Y, 3);
        Assert.Equal(10, node.Rect.Width, 3);
        Assert.Equal(20, node.Rect.Height, 3);
    }

    [Fact]
    public async Task Gives_a_located_node_the_outer_frame_hides_no_box()
    {
        await using var host = await HostAsync();
        await host.Page.SetContentAsync(ClippedHostDocument);
        await host
            .Page.FrameLocator("#outer")
            .FrameLocator("#inner")
            .GetByRole(AriaRole.Button, new() { Name = "Gone" })
            .WaitForAsync();

        var matches = await host.Session.LocateAsync(
            WithinFrames(["#outer", "#inner"], ButtonNamed("Gone")),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal(["Gone"], matches.Select(node => node.Name));
        Assert.Null(matches[0].Rect);
    }

    // .NET-only: upstream's locator-frame and selectors-frame testbed tests cover this page; the port has no testbed here.
    [Fact]
    public async Task A_frame_scoped_role_query_stops_at_a_nested_frame()
    {
        await using var session = await WebSemanticsTests.OpenAsync(
            "about:blank",
            new WebEngineOptions { Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var nested = "<button>Hello nested iframe</button>";
        var outer = $"<button>Hello iframe</button><iframe srcdoc=\"{Attribute(nested)}\"></iframe>";
        await page.SetContentAsync($"<iframe srcdoc=\"{Attribute(outer)}\"></iframe>");
        await page.FrameLocator("iframe").FrameLocator("iframe").GetByRole(AriaRole.Button).WaitForAsync();

        var inFrame = WebLocators.FrameNode("iframe", new LocatorExpression { Kind = "role", Role = "button" });
        var nodes = await session.LocateAsync(inFrame, TimeSpan.FromSeconds(10), CancellationToken.None);

        Assert.Equal(["Hello iframe"], nodes.Select(node => node.Name));
    }

    // .NET-only, as the test above: upstream's text engine and hasText filter read one document, so a plain text query matches the outer
    // document's text alone and the frame's text is a frame locator's.
    [Fact]
    public async Task A_text_query_matches_the_outer_document_and_a_frame_locator_the_nested_frame()
    {
        await using var session = await WebSemanticsTests.OpenAsync(
            "about:blank",
            new WebEngineOptions { Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync($"<div>Greeting<iframe srcdoc=\"{Attribute("<p>Greeting</p>")}\"></iframe></div>");
        await page.FrameLocator("iframe").GetByText("Greeting").WaitForAsync();

        var outer = await session.LocateAsync(
            new LocatorExpression { Kind = "text", Value = "Greeting" },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        var inFrame = await session.LocateAsync(
            WebLocators.FrameNode("iframe", new LocatorExpression { Kind = "text", Value = "Greeting" }),
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );

        Assert.Single(outer);
        Assert.Single(inFrame);
        Assert.NotEqual(outer[0].Ref, inFrame[0].Ref);
    }

    [Fact]
    public async Task A_has_text_filter_does_not_read_the_text_of_a_nested_frame()
    {
        await using var session = await WebSemanticsTests.OpenAsync(
            "about:blank",
            new WebEngineOptions { Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            $"<div data-testid=\"box\"><iframe srcdoc=\"{Attribute("<p>Nested only</p>")}\"></iframe></div>"
        );
        await page.FrameLocator("iframe").GetByText("Nested only").WaitForAsync();

        var box = new LocatorExpression { Kind = "testid", Value = "box" };
        var withText = await session.LocateAsync(
            new LocatorExpression
            {
                Kind = "filter",
                Source = box,
                HasText = "Nested only",
            },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        var withoutText = await session.LocateAsync(
            new LocatorExpression
            {
                Kind = "filter",
                Source = box,
                HasNotText = "Nested only",
            },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );

        Assert.Empty(withText);
        Assert.Single(withoutText);
    }

    [Fact]
    public async Task Taps_and_fills_controls_in_a_sandboxed_iframe_that_runs_no_script_even_one_a_periodic_animation_holds_still_and_refuses_one_that_keeps_moving()
    {
        var sliding = Attribute(
            "<style>@keyframes slide{to{transform:translateX(200px)}}</style><input id=sliding type=checkbox style=\"animation:slide 400ms linear infinite alternate\">"
        );
        var held = Attribute(
            "<style>@keyframes nudge{0%,99%,100%{transform:none}99.5%{transform:translateX(12px)}}</style><input id=held type=checkbox style=\"animation:nudge 600s ease-in-out infinite\">"
        );
        await using var host = await HostAsync("<p></p>");
        await host.Page.SetContentAsync(
            $"<iframe id=\"static\" sandbox srcdoc=\"<label><input type=checkbox>Paid</label><input id=note>{held}{sliding}\"></iframe>"
        );
        await host.Page.FrameLocator("#static").Locator("#sliding").WaitForAsync();
        LocatorExpression Custom(string selector) => WithinFrames(["#static"], WebLocators.SelectorNode(selector));
        async Task<SemanticNode> OnlyAsync(string selector) =>
            Assert.Single(await host.Session.LocateAsync(Custom(selector), Timeout, CancellationToken.None));

        await host.Session.PerformAsync(
            await OnlyAsync("label input"),
            new LocatorAction.Tap(),
            CancellationToken.None
        );
        Assert.True((await OnlyAsync("label input")).States?.Checked == true);
        await host.Session.PerformAsync(
            await OnlyAsync("#note"),
            new LocatorAction.Fill("Net 30"),
            CancellationToken.None
        );
        Assert.Equal("Net 30", (await OnlyAsync("#note")).Value);
        await host.Session.PerformAsync(await OnlyAsync("#held"), new LocatorAction.Tap(), CancellationToken.None);
        Assert.True((await OnlyAsync("#held")).States?.Checked == true);
        var slider = await OnlyAsync("#sliding");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            host.Session.PerformAsync(
                slider,
                new LocatorAction.Tap(),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(1),
                },
                CancellationToken.None
            )
        );
        // Upstream's CDP engine says "still moving"; Playwright, which the port drives, says "not stable".
        Assert.Matches("still moving|not stable", failure.Message);
        Assert.False((await OnlyAsync("#sliding")).States?.Checked == true);
    }

    [Theory]
    [InlineData("tap", "onclick")]
    [InlineData("hover", "onmousemove")]
    public async Task Acts_inside_an_ancestor_iframe_that_never_stops_moving_as_Playwright_does(
        string kind,
        string handler
    )
    {
        var inner = Attribute(
            $"<body style=\"margin:0\"><button id=\"go\" style=\"width:240px;height:45px\" {handler}=\"this.textContent = 'Done'\">Go</button></body>"
        );
        await using var host = await HostAsync(
            $$"""
            <style>@keyframes float { to { transform: translateX(72px) } }</style>
            <iframe
              id="moving"
              title="moving"
              style="width:320px;height:180px;border:0;animation:float 800ms linear infinite alternate"
              srcdoc="{{inner}}"
            ></iframe>
            """
        );
        var button = Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["#moving"], ButtonNamed("Go")),
                Timeout,
                CancellationToken.None
            )
        );
        await host.Session.PerformAsync(
            button,
            kind == "hover" ? new LocatorAction.Hover() : new LocatorAction.Tap(),
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(3),
            },
            CancellationToken.None
        );
        Assert.Equal("Done", await host.Page.FrameLocator("#moving").Locator("#go").InnerTextAsync());
    }

    [Theory]
    [InlineData("", "left:100px;width:70px")]
    [InlineData("transform:scale(2);transform-origin:0 0;", "left:250px;width:20px")]
    [InlineData("zoom:2;", "left:270px;width:20px")]
    public async Task Does_not_press_a_host_overlay_that_covers_the_click_point_after_x_iframe_moves_away_from_it(
        string sized,
        string cover
    )
    {
        var inner = Attribute(
            "<body style=\"margin:0\"><button id=\"go\" style=\"width:240px;height:45px\" onclick=\"this.textContent = 'Clicked'\">Go</button>"
                + "<script>document.getElementById(\"go\").addEventListener(\"mousemove\", () => { const cover = parent.document.getElementById(\"cover\"); if (!cover.hidden) return; "
                + "cover.hidden = false; parent.document.getElementById(\"moving\").style.left = \"80px\"; })</script></body>"
        );
        await using var host = await HostAsync(
            $$"""
            <body style="margin:0">
              <iframe id="moving" title="moving" style="position:absolute;left:20px;top:20px;width:320px;height:100px;border:0;{{sized}}" srcdoc="{{inner}}"></iframe>
              <div id="cover" hidden onclick="this.textContent = 'Covered'" style="position:absolute;top:0;height:260px;background:red;{{cover}}"></div>
            </body>
            """
        );
        var button = Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["#moving"], ButtonNamed("Go")),
                Timeout,
                CancellationToken.None
            )
        );
        await host.Session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal(
            ["", "Clicked"],
            await host.Page.EvaluateAsync<string[]>(
                "() => [document.querySelector('#cover').textContent, document.querySelector('#moving').contentDocument.querySelector('#go').textContent]"
            )
        );
    }

    [Fact]
    public async Task Taps_the_centre_of_the_part_of_an_element_larger_than_its_iframe_that_the_page_viewport_shows_as_Playwright_does()
    {
        const string Report =
            "<script>document.addEventListener(\"click\", (e) => { parent.document.querySelector(\"output\").textContent = e.target.textContent })</script>";
        var lines = string.Concat(Enumerable.Range(1, 50).Select(i => $"<div>Line {i}</div>"));
        var rows = string.Concat(Enumerable.Range(1, 40).Select(i => $"<li>Track {i}</li>"));
        const string Queue =
            "<style>body{margin:0;font:16px/40px sans-serif}ul{width:300px;height:360px;overflow:auto;margin:0;padding:0}li{width:900px;height:40px;list-style:none}header,footer{position:fixed;left:0;right:0;height:60px;background:#ddd}header{top:0}footer{bottom:0}</style>";
        (string Frame, LocatorExpression Inner, string Clicked)[] cases =
        [
            (
                $"<h1 style=\"height:200px;margin:0\">Edit lyrics</h1><iframe style=\"border:0;width:400px;height:352px\" srcdoc=\"{Attribute($"<body style=\"margin:0;font:16px/40px sans-serif\">{lines}{Report}</body>")}\"></iframe>",
                WebLocators.SelectorNode("body"),
                "Line 7"
            ),
            (
                $"<iframe style=\"border:0;width:640px;height:360px;margin-left:200px\" srcdoc=\"{Attribute($"{Queue}<header>Queue</header><ul>{rows}</ul><footer>Now playing</footer>{Report}")}\"></iframe>",
                LocatorExpression.For(
                    "text",
                    TextMatch.FromString("Track 20"),
                    new TextMatchOptions { Exact = true },
                    "text"
                ),
                "Track 20"
            ),
        ];
        await using var host = await HostAsync("<body></body>");
        foreach (var (frame, inner, clicked) in cases)
        {
            await host.Page.SetContentAsync($"<body style=\"margin:0\">{frame}<output></output></body>");
            var node = await OneAsync(host, WithinFrames(["iframe"], inner));
            await host.Session.PerformAsync(node, new LocatorAction.Tap(), CancellationToken.None);
            Assert.Equal(clicked, await host.Page.Locator("output").InnerTextAsync());
        }
    }

    [Fact]
    public async Task Keeps_the_in_frame_point_when_the_page_viewport_aim_is_not_a_clean_hit_a_checkbox_its_label_draws_a_scaled_frame_a_centre_past_the_frame_or_an_outer_frame_that_clips_it()
    {
        const string Report =
            "<script>document.addEventListener(\"click\", (e) => { top.document.querySelector(\"output\").textContent += e.target.id + \"@\" + parent.scrollY + \";\" })</script>";
        const string Checkbox =
            "<p style=\"margin:40px 0 0\"><input type=\"checkbox\" id=\"c\" style=\"position:absolute;width:1px;height:1px;margin:-1px;overflow:hidden;clip:rect(0 0 0 0)\">"
            + $"<span style=\"display:inline-block;width:200px;height:30px\">Terms</span></p><label id=\"l\" for=\"c\">Send me updates</label>{Report}";
        static string Fixed(string size) =>
            Attribute(
                $"<body style=\"margin:0\"><div id=\"target\" style=\"position:fixed;left:0;top:0;{size}\"></div>{Report}</body>"
            );
        var lines = Attribute(
            $"<body style=\"margin:0;font:16px/48px sans-serif\">{string.Concat(Enumerable.Range(1, 50).Select(i => $"<div id=\"line{i}\">Line {i}</div>"))}{Report}</body>"
        );
        var clipping = Attribute(
            $"<body style=\"margin:0\"><iframe style=\"display:block;width:400px;height:500px;border:0\" srcdoc=\"{Fixed("width:400px;height:2000px")}\"></iframe><div style=\"height:400px\"></div></body>"
        );
        (string Frame, string[] Frames, string Selector, string Clicked)[] cases =
        [
            (
                $"<iframe style=\"border:0;width:400px;height:200px\" srcdoc=\"{Attribute(Checkbox)}\"></iframe>",
                ["iframe"],
                "#c",
                "l@0;c@0;"
            ),
            (
                $"<iframe style=\"border:0;width:800px;height:1200px;transform:scale(0.5);transform-origin:0 0\" srcdoc=\"{lines}\"></iframe>",
                ["iframe"],
                "body",
                "line13@0;"
            ),
            (
                $"<iframe style=\"position:fixed;left:-400px;top:20px;width:400px;height:200px;transform:scale(2);transform-origin:0 0;border:0\" srcdoc=\"{Fixed("width:300px;height:80px")}\"></iframe>",
                ["iframe"],
                "#target",
                "target@0;"
            ),
            (
                $"<iframe style=\"position:fixed;left:0;top:-200px;width:400px;height:300px;border:0\" srcdoc=\"{Fixed("width:400px;height:2000px")}\"></iframe>",
                ["iframe"],
                "#target",
                "target@0;"
            ),
            (
                $"<iframe style=\"border:0;width:400px;height:300px\" srcdoc=\"{clipping}\"></iframe>",
                ["iframe", "iframe"],
                "#target",
                "target@0;"
            ),
        ];
        await using var host = await HostAsync("<body></body>");
        foreach (var (frame, frames, selector, clicked) in cases)
        {
            await host.Page.SetContentAsync($"<body style=\"margin:0\">{frame}<output></output></body>");
            var node = await OneAsync(host, WithinFrames(frames, WebLocators.SelectorNode(selector)));
            await host.Session.PerformAsync(node, new LocatorAction.Tap(), CancellationToken.None);
            Assert.Equal(clicked, await host.Page.Locator("output").InnerTextAsync());
        }
    }

    // Upstream's `expect.poll` over `handle.locate`: the frames load after `setContent`.
    private static async Task<SemanticNode> OneAsync(Host host, LocatorExpression target)
    {
        var deadline = DateTime.UtcNow + Timeout;
        var last = "no single match";
        while (true)
        {
            try
            {
                var found = await host.Session.LocateAsync(target, Timeout, CancellationToken.None);
                if (found.Count == 1)
                {
                    return found[0];
                }
            }
            catch (EngineException ex) when (DateTime.UtcNow < deadline)
            {
                last = ex.Message;
            }

            Assert.True(DateTime.UtcNow < deadline, "the frame element never appeared: " + last);
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task Scrolls_inside_an_iframe_to_move_the_target_out_from_under_a_fixed_header_of_the_host_page_before_tapping_it()
    {
        var shop = Attribute(
            "<body style=\"height:1200px\"><button style=\"margin-top:500px\" onclick=\"this.textContent = 'Ordered'\">Buy</button><script>scrollTo(0, 500)</script></body>"
        );
        await using var host = await HostAsync(
            $$"""
            <body style="margin:0">
              <header style="position:fixed;inset:0 0 auto;height:80px;background:silver">Shop</header>
              <iframe id="shop" title="shop" style="margin-top:20px;height:400px" srcdoc="{{shop}}"></iframe>
            </body>
            """
        );
        await host.Page.WaitForFunctionAsync("() => document.querySelector('#shop').contentWindow.scrollY === 500");
        var button = Assert.Single(
            await host.Session.LocateAsync(WithinFrames(["#shop"], ButtonNamed("Buy")), Timeout, CancellationToken.None)
        );
        await host.Session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal("Ordered", await host.Page.FrameLocator("#shop").Locator("button").InnerTextAsync());
    }

    [Fact]
    public async Task Scrolls_an_offscreen_ancestor_iframe_into_view_before_it_waits_for_the_target_inside_to_turn_enabled()
    {
        var below = Attribute(
            "<body style=\"margin:0\"><button id=\"far\" disabled style=\"width:120px;height:40px\" onclick=\"this.textContent = 'Reached'\">Far</button><script>new IntersectionObserver(([entry]) => { if (entry.isIntersecting) entry.target.disabled = false; }).observe(document.querySelector('#far'))</script></body>"
        );
        await using var host = await HostAsync(
            $$"""
            <body style="margin:0">
              <div style="height:2000px">spacer</div>
              <iframe id="below" title="below" style="width:240px;height:100px;border:0" srcdoc="{{below}}"></iframe>
            </body>
            """
        );
        var button = Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["#below"], ButtonNamed("Far")),
                Timeout,
                CancellationToken.None
            )
        );
        await host.Session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal("Reached", await host.Page.FrameLocator("#below").Locator("#far").InnerTextAsync());
    }

    [Fact]
    public async Task Taps_the_shown_part_of_a_button_in_a_fixed_iframe_that_sticks_out_past_the_viewport_edge()
    {
        var launcher = Attribute(
            "<body style=\"margin:0\"><button style=\"height:80px;width:100%\" onclick=\"this.textContent = 'Chat open'\">Chat</button></body>"
        );
        await using var host = await HostAsync(
            $$"""
            <iframe id="below" title="below" style="position:fixed;right:20px;bottom:-90px;width:300px;height:120px;border:0" srcdoc="{{launcher}}"></iframe>
            <iframe id="left" title="left" style="position:fixed;left:-250px;top:20px;width:300px;height:120px;border:0" srcdoc="{{launcher}}"></iframe>
            """
        );
        foreach (var frame in new[] { "#below", "#left" })
        {
            var button = Assert.Single(
                await host.Session.LocateAsync(
                    WithinFrames([frame], ButtonNamed("Chat")),
                    Timeout,
                    CancellationToken.None
                )
            );
            await host.Session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
            Assert.Equal("Chat open", await host.Page.FrameLocator(frame).Locator("button").InnerTextAsync());
        }
    }

    [Fact]
    public async Task Scrolls_the_panel_that_clips_a_tall_iframe_to_the_target_before_tapping_inside_it()
    {
        var inner = Attribute(
            "<button style=\"margin-top:1350px\" onclick=\"this.textContent = 'Reached'\">Deep</button>"
        );
        await using var host = await HostAsync(
            $$"""
            <div id="panel" style="overflow:auto;height:230px;width:420px">
              <iframe id="tall" title="tall" style="height:2100px;width:400px" srcdoc="{{inner}}"></iframe>
            </div>
            """
        );
        var button = Assert.Single(
            await host.Session.LocateAsync(
                WithinFrames(["#tall"], ButtonNamed("Deep")),
                Timeout,
                CancellationToken.None
            )
        );
        await host.Session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal("Reached", await host.Page.FrameLocator("#tall").Locator("button").InnerTextAsync());
    }

    private sealed class Host(IEngineSession session, IPage page) : IAsyncDisposable
    {
        public IEngineSession Session { get; } = session;

        public IPage Page { get; } = page;

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private static async Task<Host> HostAsync(string? document = null)
    {
        var session = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        try
        {
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.SetContentAsync(document ?? HostDocument);
            if (document is null)
            {
                await page.FrameLocator("#outer")
                    .FrameLocator("#inner")
                    .FrameLocator("#deep")
                    .GetByRole(AriaRole.Button, new() { Name = "Deep button" })
                    .WaitForAsync();
            }
            else
            {
                await WaitForFramesAsync(page);
            }

            return new Host(session, page);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    /// <summary>Waits until every iframe of the page holds a loaded document, so an observation reads them.</summary>
    private static Task WaitForFramesAsync(IPage page) =>
        page.WaitForFunctionAsync(
            """
            () => [...document.querySelectorAll('iframe')].every((frame) => frame.contentDocument?.readyState === 'complete')
            """
        );

    /// <summary>The roots an observation of the page lists (upstream's <c>handle.observe({}, operation).root</c>).</summary>
    private static async Task<IReadOnlyList<SemanticNode>> RootsAsync(Host host) =>
        (await host.Session.ObserveAsync(CancellationToken.None)).Roots;

    /// <summary>The first node named <paramref name="name"/> in the trees under <paramref name="nodes"/> (upstream's <c>nodeNamed</c>).</summary>
    private static SemanticNode? NodeNamed(IEnumerable<SemanticNode> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name == name)
            {
                return node;
            }

            if (NodeNamed(node.Children ?? [], name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>A probe for the observed <paramref name="node"/>: <paramref name="source"/> inside its document, along its frame path or <paramref name="path"/> (upstream's <c>forObservedTarget</c>).</summary>
    private static LocatorExpression ForObservedTarget(
        SemanticNode node,
        LocatorExpression source,
        IReadOnlyList<string>? path = null
    ) =>
        new()
        {
            Kind = "custom",
            Type = "observedTarget",
            CustomValue = new CustomLocatorValue(
                new JsonArray([
                    .. new[] { node.Ref.Id }.Concat(path ?? node.FramePath!).Select(part => (JsonNode?)part),
                ])
            ),
            Source = source,
        };

    /// <summary>Wraps <paramref name="source"/> in <c>frame</c> scopes, outermost first, as a <c>browser.frameLocator</c> chain does.</summary>
    private static LocatorExpression WithinFrames(IReadOnlyList<string> selectors, LocatorExpression source)
    {
        for (var i = selectors.Count - 1; i >= 0; i--)
        {
            source = WebLocators.FrameNode(selectors[i], source);
        }

        return source;
    }

    /// <summary>A role query for the one button named <paramref name="name"/>.</summary>
    private static LocatorExpression ButtonNamed(string name) =>
        new()
        {
            Kind = "role",
            Role = "button",
            Value = name,
        };

    /// <summary>Escapes HTML for a double-quoted attribute value, so a document can carry a nested <c>srcdoc</c>.</summary>
    private static string Attribute(string html) =>
        html.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
