// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.WebScreens;

/// <summary>
/// Upstream's <c>describe('screens')</c> (<c>packages/web/tests/integration/screens.test.ts</c>; the directory is <c>WebScreens</c>, since the other engines have a <c>screens.test.ts</c> too, and <c>Screens</c> is a namespace of the library): screens in a real browser. Every tab is
/// addressable on its own. A call that names a tab (<see cref="OperationContext.Screen"/>) reads and acts on it in the background, the first
/// tab stays <see cref="OperationContext.FirstScreen"/> whichever tab is shown, and each tab keeps its own node references. Driven through the
/// engine methods the harness calls; a screen's members (<see cref="WebScreenMembers"/>) are built over the tab a call names.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebScreensTests : IAsyncLifetime
{
    private const string FirstScreen = OperationContext.FirstScreen;

    private const string Taps = "document.querySelector('#count').dataset.taps ?? '0'";

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["/opener"] = """
            <!doctype html><title>Opener</title><h1>Opener</h1>
            <button onclick="window.open('/popup', '_blank')">Open window</button>
            <button id="count" onclick="this.dataset.taps = String(Number(this.dataset.taps ?? 0) + 1)">Count</button>
            <input aria-label="Note">
            <div style="height: 3000px"></div>
            """,
        ["/popup"] = """
            <!doctype html><title>Popup</title><h1>Popup</h1>
            <button id="count" onclick="this.dataset.taps = String(Number(this.dataset.taps ?? 0) + 1)">Count</button>
            <input aria-label="Note">
            <a id="export" href="/export">Export</a>
            <div draggable="true" id="source" ondragstart="event.dataTransfer.setData('text/plain', 'moved')">Source</div>
            <div id="sink" ondragover="event.preventDefault()" ondrop="this.textContent = event.dataTransfer.getData('text/plain')" style="height: 40px">Sink</div>
            <div style="height: 3000px"></div>
            """,
        ["/other"] = "<!doctype html><title>Other</title><h1>Other</h1>",

        // Its page stops answering once it has loaded.
        ["/busy"] =
            """<!doctype html><title>Busy</title><h1>Busy</h1><script>addEventListener("load", () => setTimeout(() => { for (;;); }, 0))</script>""",
    };

    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly LocatorExpression Heading = LocatorExpression.ForRole(
        "heading",
        null,
        new RoleOptions { Exact = true }
    );

    private static readonly LocatorExpression Count = Selector("#count");

    private static readonly LocatorExpression Note = Selector("input");

    /// <summary>The answers to the requests for <c>/held</c>, each sent when it is called.</summary>
    private readonly List<HttpListenerResponse> _held = [];

    private TinySite _site = null!;
    private string _url = "";
    private string _artifactsDir = "";

    public async Task InitializeAsync()
    {
        _site = await TinySite.StartAsync(async context =>
        {
            var path = context.Request.Url!.AbsolutePath;
            if (path == "/export")
            {
                context.Response.ContentType = "text/csv";
                context.Response.AddHeader("content-disposition", "attachment; filename=\"export.csv\"");
                var csv = "a,b\n"u8.ToArray();
                context.Response.ContentLength64 = csv.Length;
                await context.Response.OutputStream.WriteAsync(csv);
                context.Response.Close();
                return;
            }

            if (path == "/held")
            {
                lock (_held)
                {
                    _held.Add(context.Response);
                }

                return;
            }

            if (!Pages.TryGetValue(path, out var page))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            await TinySite.RespondAsync(context, page);
        });
        _url = _site.Url.TrimEnd('/');
        _artifactsDir = Directory.CreateTempSubdirectory("e2e-screens-").FullName;
    }

    public Task DisposeAsync()
    {
        lock (_held)
        {
            foreach (var response in _held)
            {
                response.Abort();
            }
        }

        _site.Dispose();
        Directory.Delete(_artifactsDir, recursive: true);
        return Task.CompletedTask;
    }

    private static LocatorExpression Selector(string selector) => WebLocators.SelectorNode(selector);

    /// <summary>A call on the tab shown, or on the screen <paramref name="screen"/> names.</summary>
    private static OperationContext At(string? screen = null, TimeSpan? timeout = null) =>
        OperationContext.Test with
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
            Screen = screen,
        };

    /// <summary>What one traced engine holds, opened at <c>/opener</c>.</summary>
    private sealed record Opened(
        IEngineSession Handle,
        Browser Browser,
        Func<string, WebScreenMembers> MembersOf,
        IPageMembers Members,
        List<Observation> Traced,
        List<string> Went
    )
    {
        public Task<IReadOnlyList<EngineScreen>> ListAsync() => Handle.ScreensAsync(At(), None);

        public Task FocusAsync(string id) => Handle.ActivateScreenAsync(id, At(), None);

        public Task CloseAsync(string id) => Handle.CloseScreenAsync(id, At(), None);

        public Task<Observation> ObserveAsync(string? screen = null) =>
            Handle.ObserveAsync(null, TimeSpan.FromSeconds(30), At(screen), None);

        public Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, string? screen = null) =>
            Handle.LocateAsync(expression, TimeSpan.FromSeconds(30), At(screen), None);

        public Task PerformAsync(SemanticNode node, LocatorAction action, string? screen = null) =>
            Handle.PerformAsync(node, action, At(screen), None);

        public Task OpenAsync(string url, string? screen = null, TimeSpan? timeout = null) =>
            Handle.OpenAsync(url, At(screen, timeout), None);

        /// <summary>Taps the one node <paramref name="expression"/> matches on the screen <paramref name="screen"/> names, or on the tab shown.</summary>
        public async Task TapAsync(LocatorExpression expression, string? screen = null) =>
            await PerformAsync((await LocateAsync(expression, screen))[0], new LocatorAction.Tap(), screen);

        /// <summary>Evaluates <paramref name="expression"/> on the screen <paramref name="screen"/> names, as its member does.</summary>
        public async Task<JsonElement> EvaluateAsync(string screen, string expression) =>
            (await Members.EvaluateAsync(expression, null, false, At(screen), None))!.Value;

        public Task<string> UrlAsync(string screen) => Members.GetUrlAsync(At(screen), None);

        public Task GotoAsync(string screen, string url) =>
            Members.GotoAsync(url, GotoWaitUntil.Load, TimeSpan.FromSeconds(30), At(screen), None);

        /// <summary>Opens the popup from the first tab, in the background, and returns its screen.</summary>
        public async Task<EngineScreen> OpenPopupAsync()
        {
            await TapAsync(Selector("button[onclick*=\"window.open\"]"), FirstScreen);
            return await PollAsync(
                async () => (await ListAsync()).FirstOrDefault(screen => screen.Title == "Popup"),
                popup => popup is not null
            ) ?? throw new InvalidOperationException("the popup did not open");
        }
    }

    private static IEnumerable<SemanticNode> Flatten(SemanticNode node) =>
        [node, .. node.Children!.SelectMany(Flatten)];

    private static IEnumerable<SemanticNode> NodesOf(Observation observation) => observation.Roots.SelectMany(Flatten);

    private static SemanticNode CountOf(Observation observation) =>
        NodesOf(observation).First(node => node.Name == "Count");

    /// <summary>Polls <paramref name="read"/> until <paramref name="accept"/> takes what it reads, for up to ten seconds, and returns the last read.</summary>
    private static async Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> accept)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var value = await read();
            if (accept(value) || started.Elapsed > TimeSpan.FromSeconds(10))
            {
                return value;
            }

            await Task.Delay(50);
        }
    }

    /// <summary>Runs <paramref name="body"/> on one traced handle opened at <c>/opener</c>.</summary>
    private async Task WithHandleAsync(Func<Opened, Task> body)
    {
        var traced = new List<Observation>();
        var went = new List<string>();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions
            {
                BaseUrl = _site.Url,
                ArtifactsDir = _artifactsDir,
                ActionTimeout = TimeSpan.FromSeconds(30),
                Screen = observation =>
                {
                    lock (traced)
                    {
                        traced.Add(observation);
                    }
                },
                Navigation = line =>
                {
                    lock (went)
                    {
                        went.Add(line);
                    }
                },
            },
            None
        );
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            _site.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5),
            () => None,
            () => { },
            new SoftFailures()
        );
        // A screen's members over the tab a call names, as the harness builds them from the attempt's context.
        WebScreenMembers MembersOf(string id)
        {
            var screen = new Screen(
                _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
                (_, _, _) => Task.CompletedTask,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1)
            );
            return (WebScreenMembers)
                ((IEngine)new WebEngineAdapter(headless: true)).ScreenMembers!(
                    session,
                    new EngineFixtureContext(screen, () => At(id, TimeSpan.FromSeconds(30)))
                );
        }

        var opened = new Opened(session, browser, MembersOf, WebEngineAdapter.PageMembersOf(session)!, traced, went);
        await opened.OpenAsync(_url + "/opener", FirstScreen);
        await body(opened);
    }

    private static string[] Titles(IEnumerable<EngineScreen> screens) => [.. screens.Select(screen => screen.Title)];

    private static bool[] Focused(IEnumerable<EngineScreen> screens) => [.. screens.Select(screen => screen.Active)];

    [Fact]
    public async Task Lists_the_tabs_in_opening_order_with_the_one_shown_and_the_first()
    {
        await WithHandleAsync(async opened =>
        {
            var listed = await opened.ListAsync();
            var first = Assert.Single(listed);
            Assert.Equal(new EngineScreen(first.Id, "Opener", true, true) { Location = _url + "/opener" }, first);
            var popup = await opened.OpenPopupAsync();
            Assert.Equal(
                [
                    new EngineScreen(first.Id, "Opener", true, true) { Location = _url + "/opener" },
                    new EngineScreen(popup.Id, "Popup", false, false) { Location = _url + "/popup" },
                ],
                await opened.ListAsync()
            );
            Assert.NotEqual(first.Id, popup.Id);
        });
    }

    [Fact]
    public async Task An_operation_naming_the_first_screen_keeps_reading_the_first_tab_after_a_popup_became_the_focused_one()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.FocusAsync(popup.Id);
            Assert.Equal(new[] { false, true }, Focused(await opened.ListAsync()));
            Assert.Equal(_url + "/popup", (await opened.ObserveAsync()).Location);
            var first = await opened.ObserveAsync(FirstScreen);
            Assert.Equal(_url + "/opener", first.Location);
            Assert.Equal(["Opener"], (await opened.LocateAsync(Heading, FirstScreen)).Select(node => node.Name));
            await opened.TapAsync(Count, FirstScreen);
            Assert.Equal(new[] { false, true }, Focused(await opened.ListAsync()));
        });
    }

    [Fact]
    public async Task A_named_popup_is_read_and_acted_on_in_the_background_and_the_trace_is_told_its_screen()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var observed = await opened.ObserveAsync(popup.Id);
            Assert.Equal(_url + "/popup", observed.Location);
            var count = CountOf(observed);
            lock (opened.Traced)
            {
                opened.Traced.Clear();
            }

            await opened.PerformAsync(count, new LocatorAction.Tap(), popup.Id);
            Observation last;
            lock (opened.Traced)
            {
                last = opened.Traced[^1];
            }

            Assert.Equal(_url + "/popup", last.Location);
            Assert.Equal("1", (await opened.EvaluateAsync(popup.Id, Taps)).GetString());
            Assert.Equal("0", (await opened.EvaluateAsync(FirstScreen, Taps)).GetString());

            await opened.TapAsync(Note, popup.Id);
            await opened.Handle.TypeTextAsync("in the popup", false, At(popup.Id), None);
            await opened.Handle.PressAsync("!", At(popup.Id), None);
            Assert.Equal(
                "in the popup!",
                (await opened.EvaluateAsync(popup.Id, "document.querySelector('input').value")).GetString()
            );
            Assert.Equal(
                "",
                (await opened.EvaluateAsync(FirstScreen, "document.querySelector('input').value")).GetString()
            );

            await opened.Handle.PerformAtAsync(new Point(5, 5), new PointerAction.Tap(), At(popup.Id), None);
            await opened.PerformAsync(
                observed.Roots[0],
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                popup.Id
            );
            Assert.True(
                (
                    await PollAsync(
                        async () => (await opened.EvaluateAsync(popup.Id, "window.scrollY > 0")).GetBoolean(),
                        scrolled => scrolled
                    )
                )
            );
            Assert.Equal(0, (await opened.EvaluateAsync(FirstScreen, "window.scrollY")).GetDouble());

            var source = (await opened.LocateAsync(Selector("#source"), popup.Id))[0];
            var sink = (await opened.LocateAsync(Selector("#sink"), popup.Id))[0];
            await opened.PerformAsync(source, new LocatorAction.DragTo(sink.Ref), popup.Id);
            Assert.Equal(
                "moved",
                (await opened.EvaluateAsync(popup.Id, "document.querySelector('#sink').textContent")).GetString()
            );

            // The drag scrolled its target into view.
            Assert.True((await opened.Handle.ViewportIntersectionAsync(sink, At(popup.Id), None)).Intersects);

            var shot = await File.ReadAllBytesAsync(
                Path.Combine(_artifactsDir, await opened.Handle.ScreenshotArtifactAsync(null, At(popup.Id), None))
            );
            Assert.Equal("PNG", System.Text.Encoding.ASCII.GetString(shot, 1, 3));

            await opened.OpenAsync(_url + "/other", popup.Id);
            Assert.Equal(_url + "/other", (await opened.ObserveAsync(popup.Id)).Location);
            await opened.Handle.BackAsync(At(popup.Id), None);
            Assert.Equal(_url + "/popup", (await opened.ObserveAsync(popup.Id)).Location);

            Assert.Equal(new[] { true, false }, Focused(await opened.ListAsync()));
            Assert.Equal(_url + "/opener", (await opened.ObserveAsync()).Location);
        });
    }

    [Fact]
    public async Task Locates_and_acts_on_two_tabs_in_turn_each_with_its_own_references()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var onFirst = (await opened.LocateAsync(Count, FirstScreen))[0];
            var onSecond = (await opened.LocateAsync(Count, popup.Id))[0];
            var seenFirst = CountOf(await opened.ObserveAsync(FirstScreen));
            var seenSecond = CountOf(await opened.ObserveAsync(popup.Id));

            // The agent and the `browser` fixture name no screen: the tab shown, here the first.
            var onShown = (await opened.LocateAsync(Count))[0];
            Assert.Equal(
                5,
                new[] { onFirst, onSecond, seenFirst, seenSecond, onShown }
                    .Select(node => node.Ref.Id)
                    .Distinct()
                    .Count()
            );

            for (var round = 0; round < 3; round++)
            {
                await opened.PerformAsync(onFirst, new LocatorAction.Tap(), FirstScreen);
                await opened.PerformAsync(onSecond, new LocatorAction.Tap(), popup.Id);
                await opened.PerformAsync(seenSecond, new LocatorAction.Tap(), popup.Id);
                await opened.PerformAsync(seenFirst, new LocatorAction.Tap(), FirstScreen);
                await opened.PerformAsync(onShown, new LocatorAction.Tap());
                Assert.Equal(["Popup"], (await opened.LocateAsync(Heading, popup.Id)).Select(node => node.Name));
                Assert.Equal(["Opener"], (await opened.LocateAsync(Heading, FirstScreen)).Select(node => node.Name));
            }

            Assert.Equal("9", (await opened.EvaluateAsync(FirstScreen, Taps)).GetString());
            Assert.Equal("6", (await opened.EvaluateAsync(popup.Id, Taps)).GetString());

            // Showing the popup leaves both tabs' references as they were.
            await opened.FocusAsync(popup.Id);
            await opened.PerformAsync(onFirst, new LocatorAction.Tap(), FirstScreen);
            await opened.PerformAsync(onSecond, new LocatorAction.Tap());
            Assert.Equal("10", (await opened.EvaluateAsync(FirstScreen, Taps)).GetString());
            Assert.Equal("7", (await opened.EvaluateAsync(popup.Id, Taps)).GetString());
        });
    }

    [Fact]
    public async Task Observations_of_two_tabs_at_once_each_publish_their_own_tree()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var snapshots = await Task.WhenAll(
                opened.ObserveAsync(FirstScreen),
                opened.ObserveAsync(popup.Id),
                opened.ObserveAsync(),
                opened.ObserveAsync(popup.Id)
            );
            Assert.Equal(
                [_url + "/opener", _url + "/popup", _url + "/opener", _url + "/popup"],
                snapshots.Select(snapshot => snapshot.Location)
            );
            await opened.PerformAsync(CountOf(snapshots[2]), new LocatorAction.Tap(), FirstScreen);
            await opened.PerformAsync(CountOf(snapshots[3]), new LocatorAction.Tap(), popup.Id);
        });
    }

    [Fact]
    public async Task Refuses_a_reference_from_one_tab_in_an_operation_that_names_another()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var onFirst = (await opened.LocateAsync(Count, FirstScreen))[0];
            var seenSecond = CountOf(await opened.ObserveAsync(popup.Id));
            async Task StaleAsync(Task refused) =>
                Assert.Equal(
                    EngineErrorCodes.NodeStale,
                    (await Assert.ThrowsAsync<EngineException>(() => refused)).Code
                );

            await StaleAsync(opened.PerformAsync(onFirst, new LocatorAction.Tap(), popup.Id));
            await StaleAsync(opened.PerformAsync(seenSecond, new LocatorAction.Tap(), FirstScreen));

            // No screen named is the tab shown, the first one here.
            await StaleAsync(opened.PerformAsync(seenSecond, new LocatorAction.Tap()));
            await StaleAsync(opened.Handle.ViewportIntersectionAsync(seenSecond, At(FirstScreen), None));
            Assert.Equal("0", (await opened.EvaluateAsync(FirstScreen, Taps)).GetString());
            Assert.Equal("0", (await opened.EvaluateAsync(popup.Id, Taps)).GetString());
        });
    }

    [Fact]
    public async Task A_named_tab_that_has_closed_fails_the_call_and_its_references_are_stale_on_the_tab_shown()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var count = (await opened.LocateAsync(Count, popup.Id))[0];
            await opened.CloseAsync(popup.Id);
            Assert.Equal(["Opener"], Titles(await opened.ListAsync()));
            async Task ClosedAsync(Task refused)
            {
                var failure = await Assert.ThrowsAsync<TestException>(() => refused);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Equal("the screen has closed; context.screens() lists the open ones", failure.Message);
            }

            await ClosedAsync(opened.ObserveAsync(popup.Id));
            await ClosedAsync(opened.LocateAsync(Heading, popup.Id));
            await ClosedAsync(opened.PerformAsync(count, new LocatorAction.Tap(), popup.Id));
            await ClosedAsync(opened.Handle.PressAsync("a", At(popup.Id), None));
            await ClosedAsync(opened.OpenAsync(_url + "/other", popup.Id));
            await ClosedAsync(opened.Handle.ScreenshotArtifactAsync(null, At(popup.Id), None));
            await ClosedAsync(opened.UrlAsync(popup.Id));
            await ClosedAsync(opened.FocusAsync(popup.Id));
            await ClosedAsync(opened.CloseAsync(popup.Id));
            Assert.Equal(
                EngineErrorCodes.NodeStale,
                (
                    await Assert.ThrowsAsync<EngineException>(() => opened.PerformAsync(count, new LocatorAction.Tap()))
                ).Code
            );
        });
    }

    [Fact]
    public async Task A_closed_first_screen_never_reads_the_popup_and_a_navigation_revives_it()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var opener = (await opened.ListAsync())[0];
            await opened.CloseAsync(FirstScreen);
            Assert.Equal(
                [new EngineScreen(popup.Id, "Popup", true, false) { Location = _url + "/popup" }],
                await opened.ListAsync()
            );
            async Task ClosedAsync(Task refused)
            {
                var failure = await Assert.ThrowsAsync<TestException>(() => refused);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Equal(
                    "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones",
                    failure.Message
                );
            }

            await ClosedAsync(opened.ObserveAsync(FirstScreen));
            Assert.Equal(_url + "/popup", (await opened.ObserveAsync()).Location);

            // Closing the last tab is allowed here; the session then has no screen.
            await opened.CloseAsync(popup.Id);
            Assert.Empty(await opened.ListAsync());
            await opened.OpenAsync(_url + "/other", FirstScreen);
            var reopened = Assert.Single(await opened.ListAsync());
            Assert.Equal("Other", reopened.Title);
            Assert.True(reopened.Active);
            Assert.True(reopened.First);
            Assert.DoesNotContain(reopened.Id, new[] { opener.Id, popup.Id });
            Assert.Equal(_url + "/other", (await opened.ObserveAsync(FirstScreen)).Location);
        });
    }

    [Fact]
    public async Task The_browser_hears_a_response_a_request_and_a_download_from_a_tab_that_is_not_the_focused_one()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.FocusAsync(popup.Id);

            // The popup is the focused tab; `screen` stays on the first one, where the request is made.
            var timeout = TimeSpan.FromSeconds(10);
            var responding = opened.Browser.WaitForResponseAsync("**/other", timeout);
            var requesting = opened.Browser.WaitForRequestAsync(candidate => candidate.Url.EndsWith("/other"), timeout);
            await opened.EvaluateAsync(FirstScreen, "fetch('/other').then((answer) => answer.status)");
            var response = await responding;
            var request = await requesting;
            Assert.Equal(_url + "/other", response.Url);
            Assert.Equal(200, response.Status);
            Assert.Contains("Other", await response.TextAsync());
            Assert.Equal(_url + "/other", request.Url);
            Assert.Equal("GET", request.Method);

            await opened.FocusAsync(FirstScreen);
            var download = await opened.Browser.WaitForDownloadAsync(
                () => opened.TapAsync(Selector("#export"), popup.Id),
                timeout
            );
            Assert.Equal("export.csv", download.SuggestedFilename);
            Assert.True(File.Exists(download.Path));
        });
    }

    [Fact]
    public async Task The_trace_leaves_a_navigation_the_engine_made_in_a_background_tab_to_its_step_and_tells_one_the_app_made_there()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.GotoAsync(popup.Id, _url + "/other");
            await opened.EvaluateAsync(popup.Id, "setTimeout(() => { location.href = '/popup'; }, 0)");
            var lines = await PollAsync(
                () =>
                {
                    lock (opened.Went)
                    {
                        return Task.FromResult(opened.Went.ToArray());
                    }
                },
                went => went.Contains($"a background tab navigated to {_url}/popup")
            );
            Assert.Contains($"a background tab navigated to {_url}/popup", lines);
            Assert.DoesNotContain(lines, line => line.EndsWith("/other", StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task A_navigation_of_the_tab_shown_stays_that_tabs_when_another_tab_is_shown_while_it_runs()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var going = opened.Browser.GotoAsync("/held");
            await PollAsync(
                () =>
                {
                    lock (_held)
                    {
                        return Task.FromResult(_held.Count);
                    }
                },
                count => count == 1
            );
            await opened.FocusAsync(popup.Id);
            HttpListenerResponse held;
            lock (_held)
            {
                held = _held[^1];
                _held.RemoveAt(_held.Count - 1);
            }

            var other = System.Text.Encoding.UTF8.GetBytes(Pages["/other"]);
            held.ContentType = "text/html";
            held.ContentLength64 = other.Length;
            await held.OutputStream.WriteAsync(other);
            held.Close();
            await going;
            Assert.Equal(_url + "/held", (await opened.ObserveAsync(FirstScreen)).Location);

            // The step that navigated tells where it went: the app log has no line of a background tab for it.
            lock (opened.Went)
            {
                Assert.DoesNotContain(opened.Went, line => line.EndsWith("/held", StringComparison.Ordinal));
            }
        });
    }

    [Fact]
    public async Task A_route_that_aborts_a_navigation_after_another_tab_is_shown_is_still_the_cause_it_fails_with()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.Browser.RouteAsync("**/aborted", async route =>
            {
                await opened.FocusAsync(popup.Id);
                await route.AbortAsync();
            });
            var failure = await Assert.ThrowsAsync<TestException>(() => opened.Browser.GotoAsync("/aborted"));
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains($"navigation failed: a route aborted the request for {_url}/aborted", failure.Message);
        });
    }

    [Fact]
    public async Task Open_gives_a_blank_tab_that_is_neither_the_focused_one_nor_the_first()
    {
        await WithHandleAsync(async opened =>
        {
            var blank = await opened.Handle.OpenScreenAsync(At(), None);
            Assert.Equal("", blank.Title);
            Assert.Equal("about:blank", blank.Location);
            Assert.False(blank.Active);
            Assert.False(blank.First);
            Assert.Equal(
                [(true, true), (false, false)],
                (await opened.ListAsync()).Select(screen => (screen.Active, screen.First))
            );
            Assert.Equal(_url + "/opener", (await opened.ObserveAsync()).Location);
            await opened.GotoAsync(blank.Id, _url + "/other");
            Assert.Equal(_url + "/other", await opened.UrlAsync(blank.Id));
            Assert.Equal(new[] { true, false }, Focused(await opened.ListAsync()));
        });
    }

    [Fact]
    public async Task Refuses_to_add_a_background_tab_after_the_last_screen_closed()
    {
        await WithHandleAsync(async opened =>
        {
            await opened.CloseAsync(FirstScreen);
            var refused = await Assert.ThrowsAsync<EngineException>(() => opened.Handle.OpenScreenAsync(At(), None));
            Assert.Equal("INVALID_STATE", refused.Code);
            Assert.Empty(await opened.ListAsync());
        });
    }

    [Fact]
    public async Task Lists_a_tab_too_busy_to_say_its_title_with_the_title_the_browser_shows_holding_no_other_tab_back()
    {
        await WithHandleAsync(async opened =>
        {
            var blank = await opened.Handle.OpenScreenAsync(At(), None);
            await opened.GotoAsync(blank.Id, _url + "/busy");
            var listed = await opened.Handle.ScreensAsync(At(null, TimeSpan.FromSeconds(10)), None);
            Assert.Equal(
                [("Opener", _url + "/opener"), ("Busy", _url + "/busy")],
                listed.Select(screen => (screen.Title, screen.Location))
            );
        });
    }

    [Fact]
    public async Task Each_screen_has_url_goto_evaluate_and_locator_on_its_own_tab_in_the_background()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var screen = opened.MembersOf(popup.Id);
            Assert.Equal(_url + "/popup", await screen.UrlAsync());
            Assert.Equal("Popup", await screen.EvaluateAsync<string>("document.title"));
            Assert.Equal("Popup!", await screen.EvaluateAsync<string>("(suffix) => document.title + suffix", "!"));
            Assert.Equal(Count, screen.Locator("#count").Query);
            Assert.Equal(
                ["Popup"],
                (await opened.LocateAsync(screen.Locator("h1").Query, popup.Id)).Select(node => node.Name)
            );
            var empty = Assert.Throws<TestException>(() => screen.Locator(""));
            Assert.Matches(@"screen\.locator\(\) requires a nonempty selector", empty.Message);

            await screen.GotoAsync("/other", new GotoOptions { WaitUntil = GotoWaitUntil.DomContentLoaded });
            Assert.Equal(_url + "/other", await screen.UrlAsync());
            Assert.Equal(_url + "/opener", await opened.MembersOf(FirstScreen).UrlAsync());
            Assert.Equal(_url + "/opener", await opened.Browser.UrlAsync());
            Assert.Equal(new[] { true, false }, Focused(await opened.ListAsync()));

            // The first screen's members stay on the first tab once the popup is the focused one.
            await opened.FocusAsync(popup.Id);
            Assert.Equal("Opener", await opened.MembersOf(FirstScreen).EvaluateAsync<string>("document.title"));
            Assert.Equal("Other", await opened.Browser.EvaluateAsync<string>("() => document.title"));
        });
    }

    // .NET-only: upstream's only waitForURL tests run on the shown screen; this pins the member to its own tab in the background.
    [Fact]
    public async Task Waits_for_the_URL_of_a_named_tab_in_the_background_and_reports_a_miss()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var screen = opened.MembersOf(popup.Id);
            await screen.WaitForURLAsync(_url + "/popup");
            await screen.WaitForURLAsync("/popup", TimeSpan.Zero);
            var started = System.Diagnostics.Stopwatch.StartNew();
            var defaultMiss = await Assert.ThrowsAsync<TestException>(() => screen.WaitForURLAsync(_url + "/never"));
            Assert.Equal("ASSERTION_FAILED", defaultMiss.Code);
            Assert.True(started.Elapsed >= TimeSpan.FromMilliseconds(900), "failed after " + started.Elapsed);
            var missed = await Assert.ThrowsAsync<TestException>(() =>
                screen.WaitForURLAsync(_url + "/never", TimeSpan.FromMilliseconds(200))
            );
            Assert.Equal("ASSERTION_FAILED", missed.Code);
            Assert.Equal(
                "screen.waitForURL failed\nexpected: URL " + _url + "/never\nobserved: URL " + _url + "/popup",
                missed.Message
            );
            Assert.Equal(
                "INVALID_ARGUMENT",
                (
                    await Assert.ThrowsAsync<TestException>(() =>
                        screen.WaitForURLAsync(_url + "/popup", TimeSpan.FromMilliseconds(-1))
                    )
                ).Code
            );

            // A closed app takes precedence over a closed tab until the app reopens (upstream's readTab), and a caller cancel still surfaces as CANCELLED first.
            await opened.Handle.CloseAppAsync(At(), None);
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            Assert.Equal(
                EngineErrorCodes.Cancelled,
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        opened.Members.GetUrlAsync(At(popup.Id), cancelled.Token)
                    )
                ).Code
            );
            Assert.Equal(
                "APP_NOT_OPEN",
                (await Assert.ThrowsAsync<TestException>(() => screen.WaitForURLAsync("/popup"))).Code
            );
            await opened.OpenAsync(_url + "/");
            Assert.Equal(
                "ACTION_FAILED",
                (await Assert.ThrowsAsync<TestException>(() => screen.WaitForURLAsync("/popup"))).Code
            );
        });
    }

    [Fact]
    public async Task A_viewport_a_test_asked_for_reaches_a_background_tab_when_a_call_names_it()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.Browser.SetViewportAsync(640, 480);
            Assert.Equal(640, (await opened.EvaluateAsync(popup.Id, "window.innerWidth")).GetInt32());
            await opened.Handle.ResizeAsync(new TraceViewport(500, 400), At(popup.Id), None);
            Assert.Equal(500, (await opened.EvaluateAsync(popup.Id, "window.innerWidth")).GetInt32());
            Assert.Equal(500, (await opened.EvaluateAsync(FirstScreen, "window.innerWidth")).GetInt32());
        });
    }

    [Fact]
    public async Task Sends_no_key_to_a_background_tab_whose_setup_outlasted_the_call()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.TapAsync(Note, popup.Id);
            await opened.ObserveAsync(popup.Id);

            // The popup's page stops answering for a while, which holds the setup a new viewport asks of it.
            await opened.EvaluateAsync(
                popup.Id,
                "setTimeout(() => { for (const end = Date.now() + 1_500; Date.now() < end;); }, 50)"
            );
            await opened.Browser.SetViewportAsync(640, 480);
            await Task.Delay(200);
            var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
                opened.Handle.PressAsync("a", At(popup.Id, TimeSpan.FromMilliseconds(300)), None)
            );
            Assert.Matches("timed out", failure.Message);

            // The setup ends once the page answers again: the key of the call that failed must not follow it.
            Assert.Equal(
                640,
                (
                    await PollAsync(
                        async () => (await opened.EvaluateAsync(popup.Id, "window.innerWidth")).GetInt32(),
                        width => width == 640
                    )
                )
            );
            await Task.Delay(300);
            Assert.Equal(
                "",
                (await opened.EvaluateAsync(popup.Id, "document.querySelector('input').value")).GetString()
            );
        });
    }

    [Fact]
    public async Task Navigates_no_background_tab_whose_setup_outlasted_the_call()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            await opened.EvaluateAsync(
                popup.Id,
                "setTimeout(() => { for (const end = Date.now() + 1_500; Date.now() < end;); }, 50)"
            );
            await opened.Browser.SetViewportAsync(640, 480);
            await Task.Delay(200);
            var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
                opened.OpenAsync(_url + "/other", popup.Id, TimeSpan.FromMilliseconds(300))
            );
            Assert.Matches("timed out", failure.Message);
            Assert.Equal(
                640,
                (
                    await PollAsync(
                        async () => (await opened.EvaluateAsync(popup.Id, "window.innerWidth")).GetInt32(),
                        width => width == 640
                    )
                )
            );
            await Task.Delay(300);
            Assert.Equal(_url + "/popup", await opened.UrlAsync(popup.Id));
        });
    }

    [Fact]
    public async Task The_first_screen_after_a_restart_is_the_new_first_tab()
    {
        await WithHandleAsync(async opened =>
        {
            var popup = await opened.OpenPopupAsync();
            var before = (await opened.ListAsync())[0];
            var heading = (await opened.LocateAsync(Heading, FirstScreen))[0];
            await opened.Handle.RestartAsync(At(), None);
            var after = Assert.Single(await opened.ListAsync());
            Assert.True(after.Active);
            Assert.True(after.First);
            Assert.Equal("about:blank", after.Location);
            Assert.DoesNotContain(after.Id, new[] { before.Id, popup.Id });
            await opened.OpenAsync(_url + "/other", FirstScreen);
            Assert.Equal(_url + "/other", (await opened.ObserveAsync(FirstScreen)).Location);
            Assert.Equal(["Other"], (await opened.LocateAsync(Heading, after.Id)).Select(node => node.Name));
            Assert.Equal(
                EngineErrorCodes.NodeStale,
                (
                    await Assert.ThrowsAsync<EngineException>(() =>
                        opened.PerformAsync(heading, new LocatorAction.Tap(), FirstScreen)
                    )
                ).Code
            );
            Assert.Equal(
                "ACTION_FAILED",
                (await Assert.ThrowsAsync<TestException>(() => opened.ObserveAsync(popup.Id))).Code
            );
        });
    }
}
