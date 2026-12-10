// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AttemptSession;
using Microsoft.Playwright;
using EngineTabSet = E2E.Engine.TabSet;

namespace E2E.Tests.TabSet;

/// <summary>Upstream's <c>describe('TabSet')</c> (<c>packages/web/tests/unit/tab-set.test.ts</c>): the first tab, the ids, and the closed tabs of an attempt.</summary>
public sealed class TabSetTests
{
    private const string FirstScreen = OperationContext.FirstScreen;

    /// <summary>A tab whose page closes when <c>Close</c> is called, as the browser closes it a turn before the session drops the tab, and whose refs say whether they were cleared.</summary>
    private sealed class Tab
    {
        private readonly bool[] _closed = [false];
        private readonly IElementHandle _handle;
        private int _disposed;

        public Tab()
        {
            var (page, pageFake) = Fake<IPage>.New();
            pageFake.Members["get_IsClosed"] = _ => _closed[0];
            var (handle, handleFake) = Fake<IElementHandle>.New();
            handleFake.Members["DisposeAsync"] = _ =>
            {
                Interlocked.Increment(ref _disposed);
                return ValueTask.CompletedTask;
            };
            _handle = handle;
            Made = new AttemptTab(page, null, null, new RefIds());
            Made.Refs.StoreLocated(new ElementTarget(_handle));
        }

        public AttemptTab Made { get; }

        /// <summary>Whether the refs of the tab were released: <c>clear</c> of upstream's fake registry.</summary>
        public bool Cleared => Volatile.Read(ref _disposed) > 0;

        public void Close() => _closed[0] = true;
    }

    [Fact]
    public void Makes_a_tab_of_the_attempt_the_first_when_there_has_been_none_or_none_is_open_and_a_tab_of_the_app_never()
    {
        var tabs = new EngineTabSet();
        Tab[] made = [new(), new(), new(), new()];
        var (app, own, later, last) = (made[0], made[1], made[2], made[3]);
        tabs.Add(app.Made, TabOrigin.App);
        Assert.False(tabs.IsFirst(app.Made));
        tabs.Add(own.Made, TabOrigin.Attempt);
        Assert.Same(own.Made, tabs.Named(FirstScreen));
        tabs.Add(later.Made, TabOrigin.Attempt);
        Assert.False(tabs.IsFirst(later.Made));
        foreach (var each in new[] { app, own, later })
        {
            tabs.Drop(each.Made);
        }

        var refused = Assert.Throws<EngineException>(() => tabs.Named(FirstScreen));
        Assert.Equal(EngineErrorCodes.InvalidState, refused.Code);
        Assert.Contains("no app page is open", refused.Message);
        tabs.Add(last.Made, TabOrigin.Attempt);
        Assert.Same(last.Made, tabs.Named(FirstScreen));
    }

    [Fact]
    public void Gives_the_same_first_screen_whether_a_tab_of_the_app_joined_before_or_after_the_last_tab_closed()
    {
        foreach (var order in new[] { "joined, then closed", "closed, then joined" })
        {
            var tabs = new EngineTabSet();
            Tab own = new(),
                app = new();
            tabs.Add(own.Made, TabOrigin.Attempt);
            if (order == "joined, then closed")
            {
                tabs.Add(app.Made, TabOrigin.App);
            }

            own.Close();
            tabs.Drop(own.Made);
            if (order == "closed, then joined")
            {
                tabs.Add(app.Made, TabOrigin.App);
            }

            Assert.False(tabs.IsFirst(app.Made), order);
            var closed = Assert.Throws<TestException>(() => tabs.Named(FirstScreen));
            Assert.Equal("ACTION_FAILED", closed.Code);
            Assert.Equal(
                "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones",
                closed.Message
            );
        }
    }

    [Fact]
    public void Counts_a_tab_whose_page_closed_as_not_open_before_it_is_dropped()
    {
        var tabs = new EngineTabSet();
        Tab own = new(),
            next = new();
        tabs.Add(own.Made, TabOrigin.Attempt);
        own.Close();
        Assert.False(tabs.AnyOpen);
        Assert.Equal(EngineErrorCodes.InvalidState, Assert.Throws<EngineException>(() => tabs.Named(FirstScreen)).Code);
        tabs.Add(next.Made, TabOrigin.Attempt);
        Assert.Same(next.Made, tabs.Named(FirstScreen));
    }

    [Fact]
    public void Gives_each_tab_one_id_for_the_attempt_and_none_to_a_tab_it_does_not_hold()
    {
        var tabs = new EngineTabSet();
        Tab first = new(),
            second = new(),
            third = new();
        tabs.Add(first.Made, TabOrigin.Attempt);
        tabs.Add(second.Made, TabOrigin.App);
        Assert.Equal(["tab-1", "tab-2"], [tabs.IdOf(first.Made), tabs.IdOf(second.Made)]);
        Assert.Same(second.Made, tabs.Named("tab-2"));
        tabs.Drop(second.Made);
        tabs.Drop(second.Made);
        Assert.True(second.Cleared);
        Assert.False(tabs.Has(second.Made));
        Assert.Equal("ACTION_FAILED", Assert.Throws<TestException>(() => tabs.IdOf(second.Made)).Code);

        // A tab that closed and an id that never named one read the same.
        foreach (var id in new[] { "tab-2", "tab-99" })
        {
            var closed = Assert.Throws<TestException>(() => tabs.Named(id));
            Assert.Equal("ACTION_FAILED", closed.Code);
            Assert.Equal("the screen has closed; context.screens() lists the open ones", closed.Message);
        }

        tabs.Add(third.Made, TabOrigin.Attempt);
        Assert.Equal("tab-3", tabs.IdOf(third.Made));
        Assert.Equal([first.Made, third.Made], tabs.Open);
    }

    [Fact]
    public void Forgets_every_tab_and_the_first_with_them()
    {
        var tabs = new EngineTabSet();
        Tab own = new(),
            app = new(),
            next = new();
        tabs.Add(own.Made, TabOrigin.Attempt);
        tabs.DropAll();
        Assert.True(own.Cleared);
        Assert.Empty(tabs.Open);

        // A tab of the app that joins before the attempt's next page does not hold the first place against it.
        tabs.Add(app.Made, TabOrigin.App);
        tabs.Add(next.Made, TabOrigin.Attempt);
        Assert.Same(next.Made, tabs.Named(FirstScreen));
    }
}
