// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.PageLogTracker;

/// <summary>
/// Upstream's <c>describe('PageLogTracker')</c> (<c>packages/web/tests/unit/page-log-tracker.test.ts</c>): what a page logs before it joins the
/// tabs waits, grouped and bounded, and never leaks from a tab outside the attempt.
/// </summary>
public sealed class PageLogTrackerTests
{
    /// <summary>A page that only closes, which is all the tracker listens for (upstream's <c>page()</c>).</summary>
    private sealed class FakePage
    {
        private EventHandler<IPage>? _closed;

        public FakePage()
        {
            var proxy = DispatchProxy.Create<IPage, PageProxy>();
            ((PageProxy)(object)proxy).Owner = this;
            Page = proxy;
        }

        public IPage Page { get; }

        public void Close() => _closed?.Invoke(this, Page);

        private void Add(EventHandler<IPage> handler) => _closed += handler;

        private void Remove(EventHandler<IPage> handler) => _closed -= handler;

        private class PageProxy : DispatchProxy
        {
            public FakePage Owner { get; set; } = null!;

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                switch (targetMethod!.Name)
                {
                    case "add_Close":
                        Owner.Add((EventHandler<IPage>)args![0]!);
                        return null;
                    case "remove_Close":
                        Owner.Remove((EventHandler<IPage>)args![0]!);
                        return null;
                    default:
                        throw new NotSupportedException(targetMethod.Name);
                }
            }
        }
    }

    /// <summary>Records what the tracker hands on, as <c>text@screen</c>, or <c>text@app</c> with no screen (upstream's <c>recorder()</c>).</summary>
    private sealed class Recorder
    {
        public List<string> Delivered { get; } = [];

        public Action<PageScreen?> Deliver(string text) => screen => Delivered.Add($"{text}@{screen?.Id ?? "app"}");
    }

    [Fact]
    public void Keeps_a_held_pages_console_errors_when_debug_chatter_fills_its_own_group()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => false);
        var held = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(held.Page);

        tracker.WithScreen(held.Page, PageLogKind.ErrorOrWarning, 10, recorder.Deliver("broken"));
        for (var index = 0; index < 600; index++)
        {
            tracker.WithScreen(held.Page, PageLogKind.InfoOrDebug, 10, recorder.Deliver($"tick {index}"));
        }

        tracker.WithScreen(held.Page, PageLogKind.PageError, 10, recorder.Deliver("boom"));
        tracker.Assign(held.Page, new PageScreen("tab-2", false));

        Assert.Contains("broken@tab-2", recorder.Delivered);
        Assert.Contains("boom@tab-2", recorder.Delivered);
        Assert.DoesNotContain("tick 0@tab-2", recorder.Delivered);
        Assert.Contains("tick 599@tab-2", recorder.Delivered);
        Assert.Equal(502, recorder.Delivered.Count);
    }

    [Fact]
    public void Keeps_a_held_pages_newest_console_lines_within_a_bounded_size_when_each_is_very_long()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => false);
        var held = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(held.Page);

        tracker.WithScreen(held.Page, PageLogKind.ErrorOrWarning, 10, recorder.Deliver("broken"));
        for (var index = 0; index < 20; index++)
        {
            tracker.WithScreen(held.Page, PageLogKind.InfoOrDebug, 100_000, recorder.Deliver($"long {index}"));
        }

        tracker.WithScreen(held.Page, PageLogKind.InfoOrDebug, 5_000_000, recorder.Deliver("huge"));
        tracker.Assign(held.Page, new PageScreen("tab-2", false));

        Assert.Equal(["broken@tab-2", "huge@tab-2"], recorder.Delivered);
    }

    [Fact]
    public void Hands_on_what_a_page_logged_before_it_closed_with_no_screen_when_it_never_joined_the_tabs()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => false);
        var held = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(held.Page);

        tracker.WithScreen(held.Page, PageLogKind.InfoOrDebug, 10, recorder.Deliver("bye"));
        held.Close();

        Assert.Equal(["bye@app"], recorder.Delivered);
    }

    [Fact]
    public void Drops_what_a_persistent_browsers_page_logged_when_it_closes_before_the_attempt_takes_it()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => true);
        var found = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(found.Page);

        tracker.WithScreen(found.Page, PageLogKind.ErrorOrWarning, 10, recorder.Deliver("secret from another tab"));
        found.Close();

        Assert.Empty(recorder.Delivered);
    }

    [Fact]
    public void Drops_what_a_persistent_browsers_page_hands_on_after_it_closed_before_the_attempt_took_it()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => true);
        var found = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(found.Page);

        found.Close();
        tracker.WithScreen(found.Page, PageLogKind.PageError, 10, recorder.Deliver("thrown value from another tab"));

        Assert.Empty(recorder.Delivered);
    }

    [Fact]
    public void Hands_on_what_a_page_a_reconnect_found_logged_once_the_reconnect_tells_it_is_one_of_the_attempts_tabs()
    {
        var tracker = new E2E.Engine.PageLogTracker(_ => false);
        var before = new FakePage();
        tracker.Ignore(before.Page, "foreign-target");
        var tab = new FakePage();
        tracker.Assign(tab.Page, new PageScreen("tab-1", true));
        var found = new FakePage();
        var recorder = new Recorder();
        tracker.Hold(found.Page);

        tracker.WithScreen(found.Page, PageLogKind.InfoOrDebug, 10, recorder.Deliver("after reconnect"));
        tracker.Remap(tab.Page, found.Page);
        tracker.Reconnected(found.Page, "own-target", false);

        Assert.Equal(["after reconnect@tab-1"], recorder.Delivered);
    }

    [Fact]
    public void Hands_on_what_a_persistent_browsers_page_logged_when_it_closes_after_the_attempt_took_it_as_one_the_app_opened()
    {
        var claimed = new HashSet<IPage>();
        var popup = new FakePage();
        var tracker = new E2E.Engine.PageLogTracker(each => !claimed.Contains(each));
        var recorder = new Recorder();
        tracker.Hold(popup.Page);

        tracker.WithScreen(popup.Page, PageLogKind.InfoOrDebug, 10, recorder.Deliver("closing"));
        claimed.Add(popup.Page);
        popup.Close();

        Assert.Equal(["closing@app"], recorder.Delivered);
    }
}
