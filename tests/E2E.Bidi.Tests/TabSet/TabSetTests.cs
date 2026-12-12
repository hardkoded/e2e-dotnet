// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.TabSet;

/// <summary>Ported from <c>describe('TabSet')</c> in upstream's <c>packages/bidi/tests/unit/tab-set.test.ts</c>.</summary>
public sealed class TabSetTests
{
    private static readonly WebDriverBiDi.BiDiDriver s_driver = SilentDriver.Create();

    private static E2E.Bidi.Tab Tab(string context) => new(s_driver, context);

    private static void AssertFailed(Action act, string code, string? message = null)
    {
        var failure = Assert.ThrowsAny<E2EException>(act);
        Assert.Equal(code, failure.Code);
        if (message is not null)
        {
            Assert.Equal(message, failure.Message);
        }
    }

    [Fact]
    public void Makes_a_tab_of_the_attempt_the_first_when_there_has_been_none_or_none_is_open_and_a_tab_of_the_app_never()
    {
        var tabs = new E2E.Bidi.TabSet();
        var (app, own, later, afterAll) = (Tab("app"), Tab("own"), Tab("later"), Tab("after"));
        tabs.Add(app, TabOrigin.App);
        Assert.False(tabs.IsFirst(app));
        tabs.Add(own, TabOrigin.Attempt);
        Assert.Same(own, tabs.Named(OperationContext.FirstScreen));
        tabs.Add(later, TabOrigin.Attempt);
        Assert.False(tabs.IsFirst(later));
        foreach (var each in new[] { app, own, later })
        {
            tabs.Drop(each);
        }

        Assert.False(tabs.AnyOpen);
        var none = Assert.ThrowsAny<E2EException>(() => tabs.Named(OperationContext.FirstScreen));
        Assert.Equal("INVALID_STATE", none.Code);
        Assert.Contains("no app page is open", none.Message);
        tabs.Add(app, TabOrigin.App);
        AssertFailed(
            () => tabs.Named(OperationContext.FirstScreen),
            "ACTION_FAILED",
            "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones"
        );
        tabs.Drop(app);
        tabs.Add(afterAll, TabOrigin.Attempt);
        Assert.Same(afterAll, tabs.Named(OperationContext.FirstScreen));
    }

    [Fact]
    public void Shows_open_tabs_only()
    {
        var tabs = new E2E.Bidi.TabSet();
        var (open, unknown) = (Tab("open"), Tab("unknown"));
        tabs.Add(open, TabOrigin.Attempt);
        tabs.Show(open);
        AssertFailed(() => tabs.Show(unknown), "ACTION_FAILED");
        AssertFailed(() => tabs.StartOver(unknown), "ACTION_FAILED");
        Assert.Same(open, tabs.Shown);
        Assert.False(tabs.IsFirst(unknown));
        tabs.Drop(open);
        Assert.Null(tabs.Shown);
        AssertFailed(() => tabs.Show(open), "ACTION_FAILED");
    }

    [Fact]
    public void Gives_each_open_tab_one_id_and_none_to_a_tab_it_does_not_hold()
    {
        var tabs = new E2E.Bidi.TabSet();
        var (first, second) = (Tab("first"), Tab("second"));
        tabs.Add(first, TabOrigin.Attempt);
        tabs.Add(second, TabOrigin.App);
        Assert.Equal(["tab-1", "tab-2"], [tabs.IdOf(first), tabs.IdOf(second)]);
        tabs.Drop(second);

        // Dropped twice: once by the engine closing it, once by the browser saying it closed.
        tabs.Drop(second);
        AssertFailed(() => tabs.IdOf(second), "ACTION_FAILED");

        // A tab that closed and an id that never named one read the same.
        foreach (var id in new[] { "tab-2", "tab-99" })
        {
            AssertFailed(
                () => tabs.Named(id),
                "ACTION_FAILED",
                "the screen has closed; context.screens() lists the open ones"
            );
        }

        AssertFailed(() => tabs.IdOf(Tab("unknown")), "ACTION_FAILED");
        Assert.Equal([first], tabs.Open);
    }
}
