// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using WindowReading = E2E.Electron.Tests.IntegrationLaunch.Reading;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Screens;

/// <summary>
/// Ported from <c>describe('screens')</c> in upstream's <c>packages/electron/tests/integration/screens.test.ts</c>: the app's windows as screens, a real app
/// with three windows, driven through the engine's surface as the harness drives it, with operations that name a window (<see cref="OperationContext.Screen"/>)
/// and ones that name none.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ScreensTests : IAsyncDisposable
{
    private static readonly string[] s_titles = ["First", "Second", "Third"];

    private readonly LaunchApp _launch = new();

    public ValueTask DisposeAsync() => _launch.DisposeAsync();

    /// <summary>A page per window: a heading that names it, a button that counts its taps, a field, and room to scroll.</summary>
    private static string PageOf(string title) =>
        $"<title>{title}</title><h1>{title}</h1><button onclick=\"globalThis.taps = (globalThis.taps ?? 0) + 1\">Tap</button><input aria-label=\"Note\" class=\"note\" /><div style=\"height: 3000px\"></div>";

    /// <summary>The app's main script, after the line that requires Electron's exports: three hidden windows, one page each.</summary>
    private static string MainScript() =>
        $$"""
            app.on('window-all-closed', () => undefined);
            app.whenReady().then(async () => {
              for (const html of {{JsonSerializer.Serialize(
                s_titles.Select(PageOf)
            )}}) await new BrowserWindow({ show: false, width: 500, height: 400 }).loadURL('data:text/html,' + encodeURIComponent(html));
            });
            """;

    private static OperationContext Call(string? screen = null) =>
        WindowReading.Operation(TimeSpan.FromSeconds(10)) with
        {
            Screen = screen,
        };

    private static LocatorExpression Role(string value) => LocatorExpression.ForRole(value, null, new RoleOptions());

    private sealed class Running(ElectronSurface surface, LaunchApp.Launched launched, List<EngineSnapshot> traced)
    {
        public ElectronSurface Surface => surface;

        public WindowRegistry Windows => launched.Windows;

        public AppProcess Process => launched.App;

        /// <summary>The screens the trace was handed.</summary>
        public List<EngineSnapshot> Traced => traced;

        /// <summary>The open windows once there are <paramref name="count"/> of them.</summary>
        public async Task<IReadOnlyList<EngineScreen>> ScreensAsync(int count)
        {
            await WindowReading.PollAsync(
                async () => (await surface.ScreensAsync(Call())).Count,
                count,
                TimeSpan.FromSeconds(10)
            );
            return await surface.ScreensAsync(Call());
        }

        /// <summary>What the engine adds to the screen <paramref name="screen"/> names.</summary>
        public ElectronScreenMembers Members(string screen) => ElectronScreenMembers.Over(surface, () => Call(screen));

        public async Task<SemanticNode> FindAsync(string role, string? screen = null)
        {
            var nodes = await surface.LocateAsync(Role(role), Call(screen));
            return nodes.Count > 0 ? nodes[0] : throw new InvalidOperationException($"no {role} in the window");
        }

        public async Task<int> TapsAsync(string screen) =>
            WindowReading.Json<int>(await Members(screen).EvaluateAsync("() => globalThis.taps ?? 0"));

        public Task StopAsync() => launched.App.QuitAsync(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private async Task<Running> LaunchAppAsync(Action<DevTools>? devtools = null)
    {
        var launched = _launch.AppWith(MainScript());
        var traced = new List<EngineSnapshot>();
        var tools = new DevTools();
        devtools?.Invoke(tools);
        var surface = new ElectronSurface(
            ElectronOptionsResolver.Resolve(null),
            launched.App,
            launched.Windows,
            launched.Dialogs,
            tools
        )
        {
            AttemptForTest = new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = Path.Combine(launched.Directory, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in these tests"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
                Screen = snapshot => traced.Add(snapshot),
            },
        };
        await launched.LaunchAsync(TimeSpan.FromSeconds(20));
        return new Running(surface, launched, traced);
    }

    [Fact]
    public async Task Lists_the_open_windows_in_the_order_they_opened_with_the_first_and_the_active_one()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        Assert.Equal(
            [("First", true, true), ("Second", false, false), ("Third", false, false)],
            listed.Select(screen => (screen.Title, screen.Active, screen.First))
        );
        Assert.Equal(3, listed.Select(screen => screen.Id).Distinct().Count());
        Assert.All(listed, screen => Assert.True(screen.Id != OperationContext.FirstScreen && screen.Id != ""));
        Assert.StartsWith("data:text/html,", listed[1].Location, StringComparison.Ordinal);

        await app.Surface.ActivateWindowAsync(app.Surface.ScreenWindow(listed[2].Id), Call());
        Assert.Equal(
            [(false, true), (false, false), (true, false)],
            (await app.ScreensAsync(3)).Select(screen => (screen.Active, screen.First))
        );
        // FIRST_SCREEN is an id too.
        await app.Surface.ActivateWindowAsync(app.Surface.ScreenWindow(OperationContext.FirstScreen), Call());
        Assert.Equal([true, false, false], (await app.ScreensAsync(3)).Select(screen => screen.Active));

        await app.Surface.CloseWindowAsync(app.Surface.ScreenWindow(listed[1].Id), Call());
        var left = await app.ScreensAsync(2);
        Assert.Equal(
            [(listed[0].Id, "First"), (listed[2].Id, "Third")],
            left.Select(screen => (screen.Id, screen.Title))
        );
        foreach (var id in new[] { listed[1].Id, "no-such-window" })
        {
            Assert.Equal("ACTION_FAILED", Assert.ThrowsAny<E2EException>(() => app.Surface.ScreenWindow(id)).Code);
        }
    }

    [Fact]
    public async Task Keeps_FIRST_SCREEN_on_the_first_window_after_another_is_shown_and_a_call_that_names_none_on_the_shown_one()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        var (first, second) = (listed[0], listed[1]);
        await app.Surface.ActivateWindowAsync(app.Surface.ScreenWindow(second.Id), Call());
        Assert.Equal("Second", (await app.FindAsync("heading")).Name);
        Assert.Equal("First", (await app.FindAsync("heading", OperationContext.FirstScreen)).Name);
        Assert.Equal("First", (await app.FindAsync("heading", first.Id)).Name);
        var shown = await app.Surface.ObserveAsync(Call(), null);
        Assert.Equal(new EngineTabs(3, 1), shown.Tabs);
        var pinned = await app.Surface.ObserveAsync(Call(OperationContext.FirstScreen), null);
        Assert.Equal(new EngineTabs(3, 0), pinned.Tabs);
        Assert.Equal(first.Location, pinned.Location);
        // A ref the first window gave is the first window's, whatever is shown: acted on there with the screen named.
        await app.Surface.PerformAsync(
            (await app.FindAsync("button", OperationContext.FirstScreen)).Ref,
            new LocatorAction.Tap(),
            Call(OperationContext.FirstScreen)
        );
        var stale = await Assert.ThrowsAnyAsync<EngineException>(async () =>
            await app.Surface.PerformAsync(
                (await app.FindAsync("button", OperationContext.FirstScreen)).Ref,
                new LocatorAction.Tap(),
                Call()
            )
        );
        Assert.Equal(EngineErrorCodes.NodeStale, stale.Code);
        Assert.Matches("not shown now", stale.Message);
    }

    [Fact]
    public async Task Reads_and_drives_a_named_background_window_without_showing_it()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        var (first, second, third) = (listed[0], listed[1], listed[2]);
        var inSecond = app.Members(second.Id);
        var inFirst = app.Members(first.Id);

        var button = await app.FindAsync("button", second.Id);
        await app.Surface.PerformAsync(button.Ref, new LocatorAction.Tap(), Call(second.Id));
        Assert.Equal(1, await app.TapsAsync(second.Id));
        Assert.Equal(0, await app.TapsAsync(first.Id));
        // The trace gets the screen the action left: the named window's.
        Assert.Equal(second.Location, app.Traced[^1].Location);
        Assert.Equal(new EngineTabs(3, 1), app.Traced[^1].Tabs);

        var field = await app.FindAsync("textbox", second.Id);
        await app.Surface.PerformAsync(field.Ref, new LocatorAction.Tap(), Call(second.Id));
        await app.Surface.TypeTextAsync("hello", false, Call(second.Id));
        await app.Surface.PressKeyAsync("!", Call(second.Id));
        Assert.Equal(
            "hello!",
            WindowReading.Json<string>(await inSecond.EvaluateAsync("() => document.querySelector('input').value"))
        );
        Assert.Equal(
            "",
            WindowReading.Json<string>(await inFirst.EvaluateAsync("() => document.querySelector('input').value"))
        );

        Assert.True((await app.Surface.ViewportIntersectionAsync(field.Ref, Call(second.Id))).Ratio > 0);
        var box = button.Rect!;
        await app.Surface.PerformAtAsync(
            new Point(box.X + box.Width / 2, box.Y + box.Height / 2),
            new PointerAction.Tap(),
            Call(second.Id)
        );
        Assert.Equal(2, await app.TapsAsync(second.Id));

        // The root is every window's: its swipe scrolls the one the operation names.
        await app.Surface.PerformAsync(
            new NodeRef("window", ""),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            Call(third.Id)
        );
        await WindowReading.PollAsync(
            async () => WindowReading.Json<double>(await app.Members(third.Id).EvaluateAsync("() => scrollY")) > 0,
            true
        );
        Assert.Equal(0, WindowReading.Json<double>(await inFirst.EvaluateAsync("() => scrollY")));
        Assert.Equal(0, WindowReading.Json<double>(await inSecond.EvaluateAsync("() => scrollY")));

        Assert.Equal([true, false, false], (await app.ScreensAsync(3)).Select(screen => screen.Active));
    }

    [Fact]
    public async Task Refuses_a_ref_of_one_window_in_a_call_that_names_another()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        var (first, second) = (listed[0], listed[1]);
        var button = await app.FindAsync("button", second.Id);
        var other = await Assert.ThrowsAnyAsync<EngineException>(() =>
            app.Surface.PerformAsync(button.Ref, new LocatorAction.Tap(), Call(first.Id))
        );
        Assert.Equal(EngineErrorCodes.NodeStale, other.Code);
        Assert.Matches("another window than the one the call names", other.Message);
        Assert.Equal(
            EngineErrorCodes.NodeStale,
            (
                await Assert.ThrowsAnyAsync<EngineException>(() =>
                    app.Surface.PerformAsync(button.Ref, new LocatorAction.Tap(), Call(OperationContext.FirstScreen))
                )
            ).Code
        );
        Assert.Equal(
            EngineErrorCodes.NodeStale,
            (
                await Assert.ThrowsAnyAsync<EngineException>(() =>
                    app.Surface.ViewportIntersectionAsync(button.Ref, Call(first.Id))
                )
            ).Code
        );
        // A drag from one window never drops in another.
        var source = await app.FindAsync("button", first.Id);
        var dragged = await Assert.ThrowsAnyAsync<Exception>(() =>
            app.Surface.PerformAsync(source.Ref, new LocatorAction.DragTo(button.Ref), Call(first.Id))
        );
        Assert.Matches("another window than the one the call names", dragged.Message);
        Assert.Equal(0, await app.TapsAsync(second.Id));
    }

    [Fact]
    public async Task Fails_a_call_that_names_a_window_that_has_closed_and_never_reads_another_in_its_place()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        var (first, second) = (listed[0], listed[1]);
        var button = await app.FindAsync("button", second.Id);
        await app.Surface.CloseWindowAsync(app.Surface.ScreenWindow(second.Id), Call());
        await app.ScreensAsync(2);
        var closed = Call(second.Id);

        async Task Fails(Func<Task> call, string? message = null)
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(call);
            Assert.Equal("ACTION_FAILED", error.Code);
            if (message is not null)
            {
                Assert.Matches(message, error.Message);
            }
        }

        await Fails(() => app.Surface.LocateAsync(Role("heading"), closed), "has closed");
        await Fails(() => app.Surface.ObserveAsync(closed, null));
        await Fails(() => app.Surface.PerformAsync(button.Ref, new LocatorAction.Tap(), closed));
        await Fails(() => app.Surface.PerformAsync(button.Ref, new LocatorAction.Press("Enter"), closed));
        await Fails(() =>
            app.Surface.PerformAsync(
                new NodeRef("window", ""),
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                closed
            )
        );
        await Fails(() => app.Surface.PerformAtAsync(new Point(10, 10), new PointerAction.Tap(), closed));
        await Fails(() => app.Surface.PressKeyAsync("a", closed));
        await Fails(() => app.Surface.BackAsync(closed));
        await Fails(() => app.Surface.ScreenshotAsync(closed));

        // The first window closes while the third stays open: the name stays closed, and the shown window moves on.
        await app.Surface.CloseWindowAsync(app.Surface.ScreenWindow(first.Id), Call());
        var left = Assert.Single(await app.ScreensAsync(1));
        Assert.Equal(("Third", true, false), (left.Title, left.Active, left.First));
        var firstClosed = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Surface.LocateAsync(Role("heading"), Call(OperationContext.FirstScreen))
        );
        Assert.Equal("ACTION_FAILED", firstClosed.Code);
        Assert.Equal(
            "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones",
            firstClosed.Message
        );
        Assert.Equal("Third", (await app.FindAsync("heading")).Name);

        // With no window left none has closed under the name: it reads as an app with no window does, and the next window to open is first.
        await app.Surface.CloseWindowAsync(app.Surface.ScreenWindow(left.Id), Call());
        await app.ScreensAsync(0);
        Assert.Empty(await app.Surface.LocateAsync(Role("heading"), Call(OperationContext.FirstScreen)));
    }

    [Fact]
    public async Task Fails_the_read_of_a_named_window_that_closes_while_it_is_read_where_a_read_that_names_none_moves_on()
    {
        // A window that closes under its read: closed as the read asks for its DOM, so the read fails as a closed window's does.
        PageTarget? closing = null;
        AppProcess? process = null;
        var app = await LaunchAppAsync(devtools =>
            devtools.BeforeReadForTest = async page =>
            {
                if (page == closing)
                {
                    closing = null;
                    await process!.CloseWindowAsync(page).ConfigureAwait(false);
                }
            }
        );
        process = app.Process;
        await WindowReading.PollAsync(() => Task.FromResult(app.Windows.Open().Count), 3, TimeSpan.FromSeconds(10));
        var open = app.Windows.Open();
        var (first, second, third) = (open[0], open[1], open[2]);

        closing = second.Page;
        var named = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Surface.LocateAsync(Role("heading"), Call(WindowRegistry.ScreenId(second)))
        );
        Assert.Equal("ACTION_FAILED", named.Code);
        Assert.Matches("has closed", named.Message);
        // The read ends as its window goes, which can be before the close event arrives.
        await WindowReading.PollAsync(() => Task.FromResult(second.Page.IsClosed()), true);

        // The shown window that closes under a read with no window named: the one shown in its place is read, as before.
        app.Windows.Activate(third);
        closing = third.Page;
        var heading = (await app.Surface.LocateAsync(Role("heading"), Call()))[0];
        await WindowReading.PollAsync(() => Task.FromResult(third.Page.IsClosed()), true);
        Assert.Equal("First", heading.Name);
        Assert.Equal(first, app.Windows.Current());

        // The first window, named, with nothing left to read in its place.
        closing = first.Page;
        Assert.Equal(
            "ACTION_FAILED",
            (
                await Assert.ThrowsAnyAsync<E2EException>(() =>
                    app.Surface.ObserveAsync(Call(WindowRegistry.ScreenId(first)), null)
                )
            ).Code
        );
    }

    [Fact]
    public async Task Adds_the_windows_URL_a_CSS_locator_and_code_in_its_page_to_each_screen_for_a_background_window_too()
    {
        var app = await LaunchAppAsync();
        var listed = await app.ScreensAsync(3);
        var (first, second) = (listed[0], listed[1]);
        var inSecond = app.Members(second.Id);
        Assert.Equal(second.Location, await inSecond.UrlAsync());
        Assert.Equal(first.Location, await app.Members(OperationContext.FirstScreen).UrlAsync());
        Assert.Equal(
            "Second!",
            WindowReading.Json<string>(await inSecond.EvaluateAsync("(suffix) => document.title + suffix", "!"))
        );
        // A window's page, not the main process.
        Assert.Equal("object", WindowReading.Json<string>(await inSecond.EvaluateAsync("() => typeof document")));
        // What `screen.locator('.note')` hands the engine.
        var note = (
            await app.Surface.LocateAsync(global::E2E.Electron.Locate.SelectorExpression(".note"), Call(second.Id))
        )[0];
        await app.Surface.PerformAsync(note.Ref, new LocatorAction.Fill("kept"), Call(second.Id));
        Assert.Equal(
            "kept",
            WindowReading.Json<string>(await inSecond.EvaluateAsync("() => document.querySelector('input').value"))
        );
        Assert.Matches(
            "screen\\.locator\\(\\) takes a CSS selector string",
            Assert.ThrowsAny<E2EException>(() => inSecond.Locator(" ")).Message
        );
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            inSecond.EvaluateAsync("() => { throw new Error('boom'); }")
        );
        Assert.Equal("EVALUATE_FAILED", refused.Code);
        Assert.StartsWith("screen.evaluate: ", refused.Message, StringComparison.Ordinal);

        await app.Surface.CloseWindowAsync(app.Surface.ScreenWindow(second.Id), Call());
        await app.ScreensAsync(2);
        Assert.Equal("ACTION_FAILED", (await Assert.ThrowsAnyAsync<E2EException>(() => inSecond.UrlAsync())).Code);
        Assert.Equal(
            "ACTION_FAILED",
            (await Assert.ThrowsAnyAsync<E2EException>(() => inSecond.EvaluateAsync("() => 1"))).Code
        );
        Assert.Equal([true, false], (await app.ScreensAsync(2)).Select(screen => screen.Active));
    }

    /// <summary>
    /// Partial: upstream's <c>it</c> also records a video and reads it back as a blob, then disposes the handle and expects the video file gone. The
    /// port has no revocable handle (#3372); recording is read in <c>VideoTests</c>. Only the screenshot half is here.
    /// </summary>
    [Fact]
    public async Task Partial_Hands_over_a_screenshot_and_a_video_as_blobs_and_removes_the_video_file_with_the_handle()
    {
        var app = await LaunchAppAsync();
        await app.ScreensAsync(3);
        var shot = await app.Surface.ScreenshotAsync(Call());
        Assert.Equal("image/png", shot.Type);
        // Match the window's content width (Windows subtracts frame chrome from BrowserWindow width).
        var contentWidth = WindowReading.Json<int>(
            await app.Members(OperationContext.FirstScreen).EvaluateAsync("() => window.innerWidth")
        );
        Assert.Equal(contentWidth, E2E.Internal.ImageOps.DecodePng(await shot.ToArrayAsync()).Width);
    }
}
