// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Windows;

/// <summary>Ported from <c>describe('Windows')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.</summary>
public sealed class WindowsTests
{
    private static (FakePage Page, int Serial) Open(
        WindowRegistry windows,
        string? address = null,
        Func<string?>? title = null
    )
    {
        var page = address is null ? new FakePage(title: title) : new FakePage(address, title);
        var window = windows.Add(page.Page) ?? throw new InvalidOperationException("the page was not registered");
        return (page, window.Serial);
    }

    [Fact]
    public async Task Lists_no_window_that_closed_while_the_titles_were_read_and_says_which_is_first_after_the_wait()
    {
        var windows = new WindowRegistry();
        var main = Open(windows);
        var popup = Open(windows);
        var listing = windows.ScreensAsync(window =>
        {
            // The popup closes while the main window's renderer is still answering.
            if (window.Serial == main.Serial)
            {
                popup.Page.Close();
            }

            return Task.FromResult($"window {window.Serial}");
        });
        var only = Assert.Single(await listing);
        Assert.Equal(
            new EngineScreen(main.Serial.ToString(), $"window {main.Serial}", true, true)
            {
                Location = "file:///app/index.html",
            },
            only
        );

        var next = Open(windows);
        var closing = windows.ScreensAsync(window =>
        {
            if (window.Serial == next.Serial)
            {
                main.Page.Close();
            }

            return Task.FromResult("");
        });
        var left = Assert.Single(await closing);
        Assert.Equal((next.Serial.ToString(), true, false), (left.Id, left.Active, left.First));
    }

    [Fact]
    public void Shows_the_first_window_the_app_opened_and_one_a_later_window_does_not_take_over()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        Open(windows);
        Assert.Equal(first.Serial, windows.Current()?.Serial);
        Assert.Equal(2, windows.Open().Count);
    }

    [Fact]
    public void Registers_a_page_once_and_never_a_closed_one()
    {
        var windows = new WindowRegistry();
        var (page, _) = Open(windows);
        Assert.Null(windows.Add(page.Page));
        var closed = new FakePage();
        closed.Close();
        Assert.Null(windows.Add(closed.Page));
    }

    [Fact]
    public void Goes_back_to_the_window_shown_before_when_the_shown_one_closes_else_to_the_newest()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var second = Open(windows);
        var third = Open(windows);
        windows.Show(2);
        windows.Show(1);
        second.Page.Close();
        Assert.Equal(third.Serial, windows.Current()?.Serial);
        third.Page.Close();
        Assert.Equal(first.Serial, windows.Current()?.Serial);
        first.Page.Close();
        Assert.Null(windows.Current());
        Assert.Matches("no open window", Assert.ThrowsAny<Exception>(windows.Require).Message);
    }

    [Fact]
    public void Leaves_an_inspector_the_app_opened_out_of_its_windows()
    {
        var windows = new WindowRegistry();
        Open(windows);
        Open(windows, "devtools://devtools/bundled/devtools_app.html");
        Assert.Single(windows.Open());
    }

    [Fact]
    public void Binds_a_ref_to_the_shown_window_only_when_the_call_names_none_so_a_node_of_another_window_is_stale()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var second = Open(windows);
        var shown = windows.Current()!;
        Assert.Equal((shown, "e42"), windows.Bind(new NodeRef(WindowRegistry.NodeId(shown, 0, "e42"), "")));
        Assert.Matches(
            "not shown now",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef($"{second.Serial}.0.e42", ""))).Message
        );
        Assert.Matches(
            "not a node of this app",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef("window", ""))).Message
        );
        Assert.NotEqual(first.Serial, second.Serial);
    }

    [Fact]
    public void Binds_a_ref_to_the_window_the_call_names_shown_or_not_and_refuses_a_ref_of_another_window()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var second = Open(windows);
        var open = windows.Open();
        var (shown, background) = (open[0], open[1]);
        var inBackground = new NodeRef(WindowRegistry.NodeId(background, 0, "e42"), "");
        Assert.Equal((background, "e42"), windows.Bind(inBackground, WindowRegistry.ScreenId(background)));
        Assert.Equal(shown, windows.Current());
        var stale = Assert.ThrowsAny<EngineException>(() => windows.Bind(inBackground, WindowRegistry.ScreenId(shown)));
        Assert.Equal(EngineErrorCodes.NodeStale, stale.Code);
        Assert.Matches("another window than the one the call names", stale.Message);
        Assert.Matches(
            "another window than the one the call names",
            Assert.ThrowsAny<Exception>(() => windows.Bind(inBackground, OperationContext.FirstScreen)).Message
        );
        var inShown = new NodeRef(WindowRegistry.NodeId(shown, 0, "e7"), "");
        Assert.Matches(
            "another window than the one the call names",
            Assert.ThrowsAny<Exception>(() => windows.Bind(inShown, WindowRegistry.ScreenId(background))).Message
        );
        // The first window stays the one FIRST_SCREEN binds in once another is shown.
        windows.Show(1);
        Assert.Equal((shown, "e7"), windows.Bind(inShown, OperationContext.FirstScreen));
        second.Page.Close();
        Assert.Equal(
            "ACTION_FAILED",
            Assert
                .IsType<TestException>(
                    Assert.ThrowsAny<Exception>(() => windows.Bind(inBackground, second.Serial.ToString()))
                )
                .Code
        );
        Assert.NotEqual(first.Serial, second.Serial);
    }

    [Fact]
    public void Resolves_a_call_to_the_window_its_screen_names_for_as_long_as_it_is_open_and_never_another_in_its_place()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var second = Open(windows);
        var id = second.Serial.ToString();
        Assert.Equal(second.Serial, Assert.IsType<CallWindow.Found>(windows.Resolve(id)).Window.Serial);
        // Naming a window never shows it.
        Assert.Equal(first.Serial, windows.Current()?.Serial);
        second.Page.Close();
        Assert.Equal(new CallWindow.Closed(id), windows.Resolve(id));
        Assert.Equal(new CallWindow.Closed("99"), windows.Resolve("99"));
        // A window opened later gets an id of its own, never the closed one's.
        Assert.NotEqual(second.Serial, Open(windows).Serial);
        Assert.Equal(first.Serial, Assert.IsType<CallWindow.Found>(windows.Resolve(null)).Window.Serial);
    }

    [Fact]
    public void Keeps_the_first_window_first_whichever_is_shown_closed_once_it_closes_until_a_window_opens_with_none_open()
    {
        var windows = new WindowRegistry();
        Assert.Equal(new CallWindow.None(), windows.Resolve(OperationContext.FirstScreen));
        Assert.Equal(new CallWindow.None(), windows.Resolve(null));
        // A window named by id was open once: with none open it has closed.
        Assert.Equal(new CallWindow.Closed("1"), windows.Resolve("1"));
        var first = Open(windows);
        var second = Open(windows);
        windows.Show(1);
        Assert.Equal(second.Serial, windows.Current()?.Serial);
        Assert.Equal(first.Serial, windows.First()?.Serial);
        Assert.Equal(
            first.Serial,
            Assert.IsType<CallWindow.Found>(windows.Resolve(OperationContext.FirstScreen)).Window.Serial
        );
        first.Page.Close();
        Assert.Null(windows.First());
        Assert.Equal(
            new CallWindow.Closed(OperationContext.FirstScreen),
            windows.Resolve(OperationContext.FirstScreen)
        );
        var closed = WindowRegistry.ClosedScreen(OperationContext.FirstScreen);
        Assert.Equal("ACTION_FAILED", closed.Code);
        Assert.Equal(
            "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones",
            closed.Message
        );
        // A window that opens beside another does not become first.
        var third = Open(windows);
        Assert.Equal(
            new CallWindow.Closed(OperationContext.FirstScreen),
            windows.Resolve(OperationContext.FirstScreen)
        );
        second.Page.Close();
        third.Page.Close();
        // No window is open: none has closed under the name, and the next to open takes it.
        Assert.Equal(new CallWindow.None(), windows.Resolve(OperationContext.FirstScreen));
        var fourth = Open(windows);
        Assert.Equal(
            fourth.Serial,
            Assert.IsType<CallWindow.Found>(windows.Resolve(OperationContext.FirstScreen)).Window.Serial
        );
    }

    [Fact]
    public void Keeps_a_window_that_opened_while_the_first_one_was_open_from_taking_its_place_even_when_the_first_one_closes_before_it_is_set_up()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var replacement = new FakePage();
        windows.Attach(replacement.Page);
        first.Page.Close();
        windows.Add(replacement.Page);
        Assert.Equal(
            new CallWindow.Closed(OperationContext.FirstScreen),
            windows.Resolve(OperationContext.FirstScreen)
        );
        replacement.Close();
        var next = new FakePage();
        windows.Attach(next.Page);
        var window = windows.Add(next.Page);
        Assert.Equal(
            window?.Serial,
            Assert.IsType<CallWindow.Found>(windows.Resolve(OperationContext.FirstScreen)).Window.Serial
        );
    }

    [Fact]
    public void Takes_the_window_a_launch_ended_on_as_the_first_and_forgets_it_when_the_app_quits()
    {
        var windows = new WindowRegistry();
        Open(windows);
        var loaded = Open(windows);
        windows.StartOn(windows.Show(1));
        Assert.Equal(loaded.Serial, windows.First()?.Serial);
        windows.Clear();
        Assert.Null(windows.First());
        Assert.Equal(new CallWindow.None(), windows.Resolve(OperationContext.FirstScreen));
        var next = Open(windows);
        Assert.Equal(next.Serial, windows.First()?.Serial);
    }

    [Fact]
    public void Still_names_the_first_window_first_after_the_app_quits_until_a_window_of_the_next_launch_takes_its_place()
    {
        var windows = new WindowRegistry();
        var page = new FakePage();
        var first = windows.Add(page.Page) ?? throw new InvalidOperationException("the page was not registered");

        windows.Clear();
        page.Close();

        Assert.True(windows.IsFirst(first));

        var next = windows.Add(new FakePage().Page)
            ?? throw new InvalidOperationException("the page was not registered");

        Assert.True(windows.IsFirst(next));
        Assert.False(windows.IsFirst(first));
    }

    [Fact]
    public void Refuses_a_ref_from_a_document_the_window_has_left_whose_node_numbers_the_next_document_reuses()
    {
        var windows = new WindowRegistry();
        var (page, _) = Open(windows);
        var shown = windows.Current()!;
        var before = WindowRegistry.NodeId(shown, page.Page.Generation, "e7");
        page.Page.DocumentChanged();
        Assert.Matches(
            "a document the window no longer shows",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef(before, ""))).Message
        );
        Assert.Equal(
            (shown, "e7"),
            windows.Bind(new NodeRef(WindowRegistry.NodeId(shown, page.Page.Generation, "e7"), ""))
        );
    }

    [Fact]
    public void Refuses_to_close_the_only_window_and_a_window_that_is_not_there()
    {
        var windows = new WindowRegistry();
        Open(windows);
        Assert.Matches("only window", Assert.ThrowsAny<Exception>(() => windows.Closable(0)).Message);
        Assert.Matches("has 1 window open", Assert.ThrowsAny<Exception>(() => windows.Closable(3)).Message);
        Open(windows);
        Assert.Equal(2, windows.Closable(1).Serial);
    }

    [Fact]
    public void Keeps_a_crashed_window_marked_until_it_loads_again_and_forgets_everything_when_the_app_quits()
    {
        var windows = new WindowRegistry();
        var (page, _) = Open(windows);
        var shown = windows.Current()!;
        windows.MarkCrashed(page.Page);
        Assert.True(windows.IsCrashed(shown));
        windows.MarkLoaded(page.Page);
        Assert.False(windows.IsCrashed(shown));
        windows.Clear();
        Assert.Empty(windows.Open());
        Assert.Null(windows.Current());
    }
}
