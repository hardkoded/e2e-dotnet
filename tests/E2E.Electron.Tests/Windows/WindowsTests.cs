// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Windows;

/// <summary>Ported from <c>describe('Windows')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.</summary>
public sealed class WindowsTests
{
    private static readonly WindowTitle NoWindowTitle = _ => Task.FromResult<string?>(null);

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

    private static OperationContext Operation(TimeSpan timeout) => new(OperationOrigin.Test) { Timeout = timeout };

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
    public async Task Finds_a_window_by_its_URL_without_waiting_on_the_title_of_a_busy_one_elsewhere()
    {
        var windows = new WindowRegistry();
        Open(windows, title: () => null);
        var settings = Open(windows, "file:///app/settings.html");
        var operation = Operation(TimeSpan.FromSeconds(1));
        var started = DateTimeOffset.UtcNow;
        var found = await windows.FindAsync(
            new WindowMatcher { Url = new Regex("settings") },
            NoWindowTitle,
            operation
        );
        Assert.Equal(settings.Serial, found.Serial);
        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromMilliseconds(500));
        var missed = await Assert.ThrowsAnyAsync<Exception>(() =>
            windows.FindAsync(new WindowMatcher { Url = new Regex("preferences") }, NoWindowTitle, operation)
        );
        Assert.Contains(
            "no window matches url /preferences/; open: \"file:///app/index.html\", \"file:///app/settings.html\"",
            missed.Message
        );
        // With a title too, and no window at the URL, the URLs are still what the miss shows.
        var titled = await Assert.ThrowsAnyAsync<Exception>(() =>
            windows.FindAsync(
                new WindowMatcher { Title = "Settings", Url = new Regex("preferences") },
                NoWindowTitle,
                operation
            )
        );
        Assert.Contains(
            "no window matches title Settings and url /preferences/; open: \"file:///app/index.html\", \"file:///app/settings.html\"",
            titled.Message
        );
    }

    [Fact]
    public async Task Finds_the_first_window_by_its_title_without_waiting_on_a_busy_one_after_it()
    {
        var windows = new WindowRegistry();
        var first = Open(windows, title: () => "Sign In");
        Open(windows, "file:///app/settings.html", () => null);
        var operation = Operation(TimeSpan.FromSeconds(1));
        var started = DateTimeOffset.UtcNow;
        Assert.Equal(
            first.Serial,
            (await windows.FindAsync(new WindowMatcher { Title = "Sign In" }, NoWindowTitle, operation)).Serial
        );
        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task Finds_a_window_by_its_title_within_its_time_though_a_window_before_it_is_busy()
    {
        var windows = new WindowRegistry();
        Open(windows, title: () => null);
        var settings = Open(windows, "file:///app/settings.html", () => "Settings");
        var operation = Operation(TimeSpan.FromMilliseconds(600));
        var started = DateTimeOffset.UtcNow;
        Assert.Equal(
            settings.Serial,
            (await windows.FindAsync(new WindowMatcher { Title = "Settings" }, NoWindowTitle, operation)).Serial
        );
        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromMilliseconds(900));
    }

    [Fact]
    public async Task Ends_a_title_lookup_by_its_own_deadline_though_a_window_turns_busy_near_the_end()
    {
        // On a fake clock, so the end is measured exactly rather than against a loaded machine's wall time.
        var time = new FakeTimeProvider();
        var windows = new WindowRegistry();
        var started = time.GetUtcNow();
        // Answers at first, then never: the last read starts with less than the title floor left.
        Open(windows, title: () => time.GetUtcNow() - started < TimeSpan.FromMilliseconds(50) ? "Sign In" : null);
        var operation = Operation(TimeSpan.FromMilliseconds(100));
        var endedAt = DateTimeOffset.MaxValue;
        // Started on this thread, so its budget begins at the clock's first instant, before any tick.
        var lookup = windows.FindAsync(new WindowMatcher { Title = "Settings" }, NoWindowTitle, operation, time);
        _ = lookup.ContinueWith(
            _ => endedAt = time.GetUtcNow(),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        // Past every read's longest time, so a lookup that overruns its deadline still ends and the bound below fails.
        for (var tick = 0; tick < 500 && !lookup.IsCompleted; tick++)
        {
            time.Advance(TimeSpan.FromMilliseconds(1));
            // Real time between ticks lets each timer's continuations finish before the clock moves on.
            await Task.Delay(25);
        }

        var missed = await Assert.ThrowsAnyAsync<Exception>(() => lookup);
        Assert.Contains("no window matches title Settings", missed.Message);
        Assert.True(endedAt - started <= TimeSpan.FromMilliseconds(100));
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
    public void Binds_a_ref_to_the_shown_window_only_so_a_node_of_another_window_is_stale()
    {
        var windows = new WindowRegistry();
        var first = Open(windows);
        var second = Open(windows);
        var shown = windows.Current()!;
        Assert.Equal((shown, 42), windows.Bind(new NodeRef(WindowRegistry.NodeId(shown, 0, 42), "")));
        Assert.Matches(
            "not shown now",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef($"{second.Serial}.0.42", ""))).Message
        );
        Assert.Matches(
            "not a node of this app",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef("window", ""))).Message
        );
        Assert.NotEqual(first.Serial, second.Serial);
    }

    [Fact]
    public void Refuses_a_ref_from_a_document_the_window_has_left_whose_node_numbers_the_next_document_reuses()
    {
        var windows = new WindowRegistry();
        var (page, _) = Open(windows);
        var shown = windows.Current()!;
        var before = WindowRegistry.NodeId(shown, page.Page.Generation, 7);
        page.Page.DocumentChanged();
        Assert.Matches(
            "a document the window no longer shows",
            Assert.ThrowsAny<Exception>(() => windows.Bind(new NodeRef(before, ""))).Message
        );
        Assert.Equal((shown, 7), windows.Bind(new NodeRef(WindowRegistry.NodeId(shown, page.Page.Generation, 7), "")));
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
