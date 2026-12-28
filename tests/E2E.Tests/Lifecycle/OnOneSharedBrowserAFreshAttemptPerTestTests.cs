// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.Lifecycle;

/// <summary>Upstream's nested <c>describe</c> of the lifecycle file: <c>on one shared browser, a fresh attempt per test</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class OnOneSharedBrowserAFreshAttemptPerTestTests
{
    [Fact]
    public async Task Observes_a_tree_and_locates_by_display_value()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/form");
            var screen = session.Screen;

            var observation = await screen.ObserveAsync(CancellationToken.None);
            Assert.NotEmpty(observation.Roots);
            Assert.Equal("/form", observation.Route);

            // displayValue is filtered from the values the read returned:
            // two inputs hold "alpha", one holds "beta".
            var alphas = await screen.GetByDisplayValue("alpha").ResolveAsync(CancellationToken.None);
            Assert.Equal(["alpha", "alpha"], alphas.Select(node => node.Value));
            var beta = screen.GetByDisplayValue("beta");
            Assert.Equal(1, await beta.CountAsync());
            // A single match acts on that element alone.
            await beta.FillAsync("gamma");
            var gammas = await screen.GetByDisplayValue("gamma").ResolveAsync(CancellationToken.None);
            Assert.Equal(["Second"], gammas.Select(node => node.Name));
        });
    }

    [Fact]
    public async Task Reports_pressed_and_heading_level_and_queries_by_them()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/pointer");
            var screen = session.Screen;

            var nodes = WebSemanticsTests.Flatten((await screen.ObserveAsync(CancellationToken.None)).Roots).ToList();
            var heading = nodes.First(node => node.Role == "heading");
            Assert.Equal("Pointer", heading.Name);
            Assert.Equal(2, heading.Level);
            Assert.NotEqual(true, nodes.First(node => node.Name == "Mute").States?.Pressed);
            Assert.All(nodes.Where(node => node.Role != "heading"), node => Assert.Null(node.Level));

            async Task<List<string?>> Names(Locator locator) =>
                (await locator.ResolveAsync(CancellationToken.None)).Select(node => node.Name).ToList();
            Assert.Equal(["Pointer"], await Names(screen.GetByRole("heading", new RoleOptions { Level = 2 })));
            Assert.Empty(await Names(screen.GetByRole("heading", new RoleOptions { Level = 1 })));

            Locator Pressed(bool value) => screen.GetByRole("button", new RoleOptions { Pressed = value });
            Assert.Empty(await Names(Pressed(true)));
            await Pressed(false).TapAsync();
            Assert.Equal(["Mute"], await Names(Pressed(true)));

            await screen.GetByTestId("menu-target").SecondaryTapAsync();
            Assert.Equal("context menu", await screen.GetByTestId("menu-target").TextContentAsync());

            // Every pointer kind at a bare point, read back from the page's event log.
            Assert.Equal(
                ["tap", "doubleTap", "secondaryTap", "longPress", "hover", "dragTo", "swipe", "swipeTo"],
                session.Screen.PointerActionKinds
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(150, 350),
                new PointerAction.Tap(),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(160, 360),
                new PointerAction.DoubleTap(),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(170, 370),
                new PointerAction.SecondaryTap(),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(180, 380),
                new PointerAction.LongPress(TimeSpan.FromMilliseconds(120)),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(190, 390),
                new PointerAction.Hover(),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(200, 400),
                new PointerAction.DragTo(new Point(300, 450)),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(210, 410),
                new PointerAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            await session.Screen.Engine.SessionPerformAtAsync(
                new Point(220.6, 420.4),
                new PointerAction.SwipeTo(new Point(320.5, 460.5)),
                session.Screen.Engine.DeadlineFor(),
                CancellationToken.None
            );
            // The port's text read folds the log's line breaks into spaces; no entry holds one.
            var lines = ((await screen.GetByTestId("log").TextContentAsync()) ?? "")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .ToList();
            Assert.Contains("click:150,350", lines);
            Assert.Equal(
                ["dblclick:160,360"],
                lines.Where(line => line.StartsWith("dblclick:", StringComparison.Ordinal))
            );
            Assert.Contains("contextmenu:170,370", lines);
            Assert.Contains("mousedown:180,380", lines);
            Assert.Contains("mouseup:180,380", lines);
            Assert.Contains("mousedown:200,400", lines);
            Assert.Contains("mouseup:300,450", lines);
            Assert.Contains(lines, line =>
                line.StartsWith("wheel:210,410:", StringComparison.Ordinal)
                && double.Parse(line.Split(':')[2], System.Globalization.CultureInfo.InvariantCulture) > 0
            );
            Assert.Contains("mousedown:220,420", lines);
            Assert.Contains("mouseup:320,460", lines);
        });
    }

    [Fact]
    public async Task Partial_Keeps_tree_attributes_bounded_while_node_reads_expose_every_attribute()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;

            // Not ported: the tree's bounded attributes. The port's tree carries every attribute (the node reads below come from it), so
            // class, readonly, and data-extra are all in the observed tree.
            var card = session.Web().Locator("#class-card");
            Assert.Equal("card active", await card.GetAttributeAsync("class"));
            Assert.Equal("node-only", await card.GetAttributeAsync("data-extra"));
            Assert.Null(await card.GetAttributeAsync("readonly"));
            Assert.Equal("", await session.Web().Locator("#readonly").GetAttributeAsync("readonly"));
        });
    }

    [Fact]
    public async Task Excludes_hidden_twins_from_a_visible_query_for_every_query_kind_and_under_an_index_without_label_and_text_in_label_cases()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/twins");
            var screen = session.Screen;
            var options = (bool visible) => new TextMatchOptions { Visible = visible };
            var twins = new (string Kind, Func<bool, Locator> Query)[]
            {
                ("text", visible => screen.GetByText("No memories yet", options(visible))),
                ("label", visible => screen.GetByLabel("Memory search", options(visible))),
                ("placeholder", visible => screen.GetByPlaceholder("Search memory...", options(visible))),
                ("displayValue", visible => screen.GetByDisplayValue("alpha", options(visible))),
                ("testId", visible => screen.GetByTestId("memory-empty", options(visible))),
            };
            foreach (var (kind, query) in twins)
            {
                var all = query(false);
                var hidden = new List<bool>();
                for (var index = 0; index < await all.CountAsync(); index++)
                {
                    hidden.Add(await all.Nth(index).IsHiddenAsync());
                }

                Assert.True(hidden.SequenceEqual([true, false]), kind + " without visible");
                var shown = query(true);
                Assert.Equal(1, await shown.CountAsync());
                Assert.False(await shown.IsHiddenAsync(), kind + " with visible");
                Assert.True((await shown.BoundingBoxAsync())?.Width > 0, kind + " with visible");
            }

            // A role query already skips display:none; visible leaves it alone: the twin's shown
            // button, the labeled button, and the insert button below, never the hidden twin.
            Assert.Equal(3, await screen.GetByRole("button", new RoleOptions { Visible = true }).CountAsync());

            // A required-field marker is aria-hidden: the label names the field without it.
            var required = screen.GetByLabel("Display name");
            Assert.Equal(1, await required.CountAsync());
            await Expect.That(required).ToHaveAccessibleNameAsync("Display name");
            // Hidden text between visible fragments is skipped too, and CSS-hidden text stays out.
            await Expect.That(screen.GetByLabel("Team name")).ToHaveAccessibleNameAsync("Team name");
            await Expect.That(screen.GetByLabel("Mixed")).ToHaveAccessibleNameAsync("Mixed");
            // Not ported: "Visible label", "Second label", and "First label" match upstream's getByLabel
            // through any one associated label; the port's getByLabel matches the accessible name, which
            // joins both labels (COMPATIBILITY.md).
            // Every labelable element carries its labels: a button and a meter too, not only text fields.
            Assert.Equal(
                "button",
                (await screen.GetByLabel("Run the check").ResolveAsync(CancellationToken.None)).Single().Role
            );
            Assert.Equal(1, await screen.GetByLabel("Score").CountAsync());
            // Not ported: text "Display name*" matches the label element itself. The tree does not list
            // text inside a control's label; the control carries it as its name (COMPATIBILITY.md).

            // A locator here resolves again on each action, so the fill lands on the field the label names
            // after a field is inserted ahead of it.
            var displayName = screen.GetByLabel("Display name");
            await screen.GetByRole("button", "Insert a field").TapAsync();
            await displayName.FillAsync("pinned");
            Assert.Equal("pinned", await screen.GetByLabel("Display name").InputValueAsync());
            Assert.Equal("", await screen.GetByLabel("Inserted").InputValueAsync());

            // A visibility: hidden twin is hidden.
            Assert.Equal(2, await screen.GetByText("Decorative twin").CountAsync());
            Assert.False(await screen.GetByText("Decorative twin", options(true)).IsHiddenAsync());
            // An aria-hidden node still paints, so it is visible.
            var spinner = screen.GetByText("Decorative spinner", options(true));
            Assert.Equal("true", await spinner.GetAttributeAsync("aria-hidden"));
            Assert.False(await spinner.IsHiddenAsync());

            // Under an index the predicate runs before nth: first() is the first shown node, not the first node.
            Assert.True(await screen.GetByText("No memories yet").First().IsHiddenAsync());
            var firstShown = screen.GetByText("No memories yet", options(true)).First();
            Assert.Equal(1, await firstShown.CountAsync());
            Assert.False(await firstShown.IsHiddenAsync());

            // The surviving match acts on the shown element.
            await screen.GetByPlaceholder("Search memory...", options(true)).FillAsync("launch");
            Assert.False(await screen.GetByDisplayValue("launch").IsHiddenAsync());
            Assert.Equal(1, await screen.GetByDisplayValue("launch").CountAsync());
        });
    }

    [Fact]
    public async Task Applies_visible_before_an_index_filter_or_scope_so_a_hidden_twin_is_never_selected()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/twins");
            var screen = session.Screen;
            Locator Text(string value, bool visible) =>
                screen.GetByText(value, new TextMatchOptions { Visible = visible });

            // The hidden paragraph comes first in document order.
            Assert.True(await Text("Decorative twin", false).First().IsHiddenAsync());
            Assert.False(await Text("Decorative twin", true).First().IsHiddenAsync());
            Assert.False(await Text("Decorative twin", true).Nth(0).IsHiddenAsync());
            Assert.Equal(0, await Text("Decorative twin", true).Nth(1).CountAsync());
            Assert.False(await Text("Decorative twin", true).Last().IsHiddenAsync());

            // The reader's own state narrows, so a twin only Playwright calls visible is never first.
            Assert.Equal("contents-shown", await Text("Contents twin", true).First().GetAttributeAsync("id"));
            Assert.True(await Text("Contents twin", false).First().IsHiddenAsync());

            // A filter over a visible query never retains the hidden twin.
            Assert.Equal(2, await Text("Decorative twin", false).Filter("Decorative").CountAsync());
            Assert.False(await Text("Decorative twin", true).Filter("Decorative").IsHiddenAsync());

            // As a has-filter, only the shown twin's ancestor qualifies: the body holds both, so it still matches,
            // while a section that holds neither does not.
            Assert.Equal(
                1,
                await session.Web().Locator("body").Filter(has: Text("Decorative twin", true)).CountAsync()
            );
            Assert.Equal(
                0,
                await session.Web().Locator("#live").Filter(has: Text("Decorative twin", true)).CountAsync()
            );

            // As a scope, a visible test-id query drops the hidden panel before the child query runs.
            var inAnyPanel = screen.GetByTestId("memory-panel").GetByText("Open");
            Assert.Equal(2, await inAnyPanel.CountAsync());
            Assert.False(await inAnyPanel.Nth(0).IsHiddenAsync());
            Assert.False(await inAnyPanel.Nth(1).IsHiddenAsync());
            var scoped = screen.GetByTestId("memory-panel", new TextMatchOptions { Visible = true }).GetByText("Open");
            Assert.Equal(1, await scoped.CountAsync());
            // Both children are visible, one overriding its panel's visibility; the exclusion came from the scope.
            var panels = screen.GetByTestId("memory-panel", new TextMatchOptions { Visible = true });
            Assert.Equal(1, await panels.CountAsync());
            Assert.False(await panels.IsHiddenAsync());
            await scoped.TapAsync();
        });
    }

    [Fact]
    public async Task Selects_positionally_among_display_value_matches_and_keeps_composition_honest()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/values");
            var screen = session.Screen;
            var shared = screen.GetByDisplayValue("shared");
            async Task<List<string?>> Names(Locator locator) =>
                (await locator.ResolveAsync(CancellationToken.None)).Select(node => node.Name).ToList();

            // Positions are relative to the value-filtered matches, not to every
            // form control on the page: "Other" sits between none of them.
            Assert.Equal(["First", "Second", "Third"], await Names(shared));
            Assert.Equal(["First"], await Names(shared.First()));
            Assert.Equal(["Second"], await Names(shared.Nth(1)));
            Assert.Equal(["Third"], await Names(shared.Last()));
            Assert.Empty(await Names(shared.Nth(3)));

            // Positions chain innermost first: first() of last() is still the last match.
            Assert.Equal(["Third"], await Names(shared.Last().First()));

            // filter({ hasText }) runs on each match. Inputs have no text content; the textarea's is its
            // initial content, exactly as for any other query.
            Assert.Equal(["Third"], await Names(shared.Filter("shared")));
            Assert.Empty(await Names(shared.Filter("nowhere")));

            // A filter after a position is checked on the selected element alone: the last match is the
            // textarea, whose text content is "shared"; the first is an input with no text content at all.
            Assert.Equal(["Third"], await Names(shared.Last().Filter("shared")));
            Assert.Empty(await Names(shared.First().Filter("shared")));
            // ... and `has` on a positional match too; a form control has no descendant nodes, so nothing survives.
            Assert.Empty(await Names(shared.Last().Filter(screen.GetByRole("textbox"))));

            // The match a position hands back acts on that element alone.
            await shared.Last().FillAsync("edited");
            Assert.Equal(["First", "Second"], await Names(shared));
            Assert.Equal(["Third"], await Names(screen.GetByDisplayValue("edited")));

            // What still needs the value predicate inside the chain stays unsupported, and says which
            // compositions those are.
            var child = await Assert.ThrowsAnyAsync<E2EException>(() => Names(shared.GetByRole("textbox")));
            Assert.Equal("UNSUPPORTED_CAPABILITY", child.Code);
            Assert.Equal(
                "displayValue queries cannot scope child queries or serve as a has or hasNot filter in this engine",
                child.Message
            );
            var has = await Assert.ThrowsAnyAsync<E2EException>(() => Names(screen.GetByRole("main").Filter(shared)));
            Assert.Equal("UNSUPPORTED_CAPABILITY", has.Code);
        });
    }

    [Fact]
    public async Task Takes_a_display_value_position_among_shown_matches_when_the_query_is_visible()
    {
        using var site = await FixtureApp.StartAsync();
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/twins");
            var screen = session.Screen;
            Locator Alpha(bool visible) =>
                screen.GetByDisplayValue("alpha", new TextMatchOptions { Visible = visible });
            async Task<List<bool>> Hidden(Locator locator) =>
                (await locator.ResolveAsync(CancellationToken.None))
                    .Select(node => node.States?.Hidden == true)
                    .ToList();

            // The display:none control comes first in document order, so without
            // visible the first position is the hidden twin.
            Assert.Equal([true], await Hidden(Alpha(false).First()));
            Assert.Equal([false], await Hidden(Alpha(false).Nth(1)));

            // With visible, hidden candidates leave before the value predicate and
            // its positional steps run, so every position is among shown controls.
            Assert.Equal([false], await Hidden(Alpha(true).First()));
            Assert.Equal([false], await Hidden(Alpha(true).Nth(0)));
            Assert.Equal([false], await Hidden(Alpha(true).Last()));
            Assert.Empty(await Hidden(Alpha(true).Nth(1)));

            // A filter after the position runs on the shown element alone.
            Assert.Empty(await Hidden(Alpha(true).First().Filter("nothing here")));

            // The positional match acts on the shown control, and the hidden twin keeps its value.
            await Alpha(true).First().FillAsync("launch");
            Assert.Equal([true], await Hidden(Alpha(false)));
            Assert.Equal([false], await Hidden(screen.GetByDisplayValue("launch")));
        });
    }

    [Fact]
    public async Task Keeps_a_node_id_across_observations_while_its_element_lives_and_reports_it_stale_once_it_is_gone()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "form",
            new WebEngineOptions { Headless = true }
        );
        var first = await session.ObserveAsync(CancellationToken.None);
        var textbox = WebSemanticsTests.Flatten(first.Roots).First(node => node.Role == "textbox");
        await session.PerformAsync(textbox, new LocatorAction.Fill("fresh"), CancellationToken.None);

        // The id is stamped on the element: a second look names the same
        // textbox by the same id, and the earlier ref still acts on it.
        var second = await session.ObserveAsync(CancellationToken.None);
        var again = WebSemanticsTests.Flatten(second.Roots).First(node => node.Role == "textbox");
        Assert.Equal(textbox.Ref, again.Ref);
        await session.PerformAsync(textbox, new LocatorAction.Fill("late"), CancellationToken.None);

        // A new document has none of the old elements: the id is gone with it.
        await session.OpenAsync(site.Url, CancellationToken.None);
        var third = await session.ObserveAsync(CancellationToken.None);
        Assert.DoesNotContain(WebSemanticsTests.Flatten(third.Roots), node => node.Ref == textbox.Ref);
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(textbox, new LocatorAction.Fill("gone"), CancellationToken.None)
        );
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
    }

    [Fact]
    public async Task Reports_a_located_ref_stale_once_a_second_element_matches_it_and_acts_on_neither()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync("<script>window.taps = 0</script><button onclick=\"taps++\">Go</button>");
        var go = (
            await session.LocateAsync(
                LocatorExpression.ForRole("button", null, new RoleOptions()),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )[0];
        await page.EvaluateAsync(
            "() => document.body.insertAdjacentHTML('beforeend', '<button onclick=\"taps++\">Go</button>')"
        );

        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(go, new LocatorAction.Tap(), CancellationToken.None)
        );
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.taps"));
    }

    [Fact]
    public async Task Reports_a_drag_whose_drop_target_turns_ambiguous_after_the_press_as_possibly_committed()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            """
            <script>window.downs = 0</script>
            <button onmousedown="downs++; document.body.insertAdjacentHTML('beforeend', '<div role=region>Drop</div>')">Card</button>
            <div role="region">Drop</div>
            """
        );
        var card = (
            await session.LocateAsync(
                LocatorExpression.ForRole("button", null, new RoleOptions()),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )[0];
        var zone = (
            await session.LocateAsync(
                LocatorExpression.ForRole("region", null, new RoleOptions()),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )[0];

        var committed = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(card, new LocatorAction.DragTo(zone.Ref), CancellationToken.None)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", committed.Code);
        Assert.False(committed.Retryable);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.downs"));
    }

    // .NET-only regression: the port drops on an observed element handle, which upstream's locator drag never does.
    [Fact]
    public async Task Reports_a_drag_whose_drop_target_leaves_after_the_press_as_possibly_committed()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            """
            <script>window.downs = 0</script>
            <button onmousedown="downs++; document.querySelector('[role=region]').remove()">Card</button>
            <div role="region">Drop</div>
            """
        );
        // Observed nodes are element handles: a located one would be hovered through its locator.
        var observed = WebSemanticsTests.Flatten((await session.ObserveAsync(CancellationToken.None)).Roots).ToList();
        var card = observed.First(node => node.Role == "button");
        var zone = observed.First(node => node.Role == "region");

        var committed = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(card, new LocatorAction.DragTo(zone.Ref), CancellationToken.None)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", committed.Code);
        Assert.False(committed.Retryable);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.downs"));
    }

    [Fact]
    public async Task Partial_Mints_one_root_id_that_survives_navigation_and_swipes_the_viewport_when_it_is_the_target()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "form",
            new WebEngineOptions { Headless = true }
        );
        var first = await session.ObserveAsync(CancellationToken.None);
        // The element ids are stamped in the page.
        Assert.All(WebSemanticsTests.Flatten(first.Roots), node => Assert.Matches(@"^e\d+$", node.Ref.Id));

        // A new document stamps new numbers.
        await session.OpenAsync(site.Url, CancellationToken.None);
        var second = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal("/", second.Route);

        // The viewport swipe moves half of the viewport height, down and back up.
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync("<div style=\"height: 5000px\">tall</div>");
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await page.WaitForFunctionAsync("() => window.scrollY > 0");
        Assert.Equal(360, await page.EvaluateAsync<int>("() => window.scrollY"));
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Up, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await page.WaitForFunctionAsync("() => window.scrollY === 0");
    }

    [Fact]
    public async Task Refuses_to_swipe_a_node_with_no_box_even_when_its_child_is_under_aim()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            """
            <body style="margin: 0"><ul aria-label="Feed" style="display: contents"><li style="display: block; height: 400px">Item</li></ul></body>
            """
        );
        var feed = (
            await session.LocateAsync(
                LocatorExpression.ForRole("list", null, new RoleOptions()),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        )[0];

        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                feed,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                CancellationToken.None
            )
        );
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        // Stronger than upstream: the message both pointers give.
        Assert.Equal("the element cannot take the action: it has no box on screen to swipe", refused.Message);
    }

    [Fact]
    public async Task Walks_through_a_display_contents_element_to_the_fields_it_lays_out()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "contents",
            new WebEngineOptions { Headless = true }
        );
        var fields = WebSemanticsTests
            .Flatten((await session.ObserveAsync(CancellationToken.None)).Roots)
            .Where(node => node.Role == "textbox")
            .Select(node => node.Name);
        Assert.Equal(["Email", "First name"], fields);
    }

    [Fact]
    public async Task Masks_a_password_inside_an_iframe_in_artifact_screenshots_and_observed_pixels_PARTIAL_one_screenshot_path()
    {
        const string Field =
            "position:absolute;left:20px;width:160px;height:40px;border:0;padding:0;background:#f00;color:#f00";
        var frame =
            $"<body style=\"margin:0\"><input type=\"password\" value=\"hunter2\" style=\"{Field};top:20px\"><input value=\"plain\" style=\"{Field};top:100px\"></body>";
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync(
            $"<body style=\"margin:0\"><iframe srcdoc='{frame}' style=\"position:absolute;left:0;top:0;width:400px;height:200px;border:0\"></iframe></body>"
        );
        await page.FrameLocator("iframe").Locator("input[type=password]").WaitForAsync();

        // The port has one screenshot path: the artifact shot and the observed pixels are the same masked image.
        var shot = await session.ScreenshotAsync(CancellationToken.None);
        Assert.True(shot.MaskedRegionCount >= 1);
        var image = ImageOps.DecodePng(shot.Png);
        Assert.Equal([0, 0, 0], PixelAt(image, (100, 40)));
        Assert.Equal([255, 0, 0], PixelAt(image, (100, 120)));
    }

    private static byte[] PixelAt(RgbaImage image, (int X, int Y) point)
    {
        var at = ((point.Y * image.Width) + point.X) * 4;
        return image.Data[at..(at + 3)];
    }

    [Fact]
    public async Task Masks_a_password_inside_a_closed_shadow_root_in_artifact_screenshots()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "closed-login",
            new WebEngineOptions { Headless = true }
        );
        var nodes = WebSemanticsTests.Flatten((await session.ObserveAsync(CancellationToken.None)).Roots).ToList();
        var user = nodes.First(node => node.Role == "textbox" && node.Name == "User");
        var password = nodes.First(node => node.States?.Secure == true);
        Assert.NotNull(user.Rect);
        Assert.NotNull(password.Rect);
        await session.PerformAsync(
            password,
            new LocatorAction.Fill("hunter2", Sensitive: true),
            CancellationToken.None
        );

        var image = ImageOps.DecodePng((await session.ScreenshotAsync(CancellationToken.None)).Png);
        (byte R, byte G, byte B) PixelAtCentre(BoundingBox rect)
        {
            var at =
                (
                    (((int)Math.Round(rect.Y + (rect.Height / 2), MidpointRounding.AwayFromZero)) * image.Width)
                    + (int)Math.Round(rect.X + (rect.Width / 2), MidpointRounding.AwayFromZero)
                ) * 4;
            return (image.Data[at], image.Data[at + 1], image.Data[at + 2]);
        }

        Assert.Equal(((byte)0, (byte)0, (byte)0), PixelAtCentre(password.Rect));
        Assert.Equal(((byte)255, (byte)255, (byte)255), PixelAtCentre(user.Rect));
    }
}
