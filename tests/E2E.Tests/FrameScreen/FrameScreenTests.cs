// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FrameScreen;

/// <summary>
/// Upstream's <c>describe('frame screen')</c> of <c>packages/web/tests/unit/frame-screen.test.ts</c>: <c>browser.frameLocator</c> returns a
/// frame-scoped screen that keeps the web-only escape hatches, <c>locator</c> and <c>frameLocator</c>. Both compose the same <c>frame</c>
/// expression every query in that scope compiles through.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FrameScreenTests
{
    [Fact]
    public async Task FrameLocator_nests_outermost_first()
    {
        await using var host = await HostAsync();
        var inner = host.Browser.FrameLocator("#outer").FrameLocator("#inner");

        Assert.Equal(
            new LocatorExpression
            {
                Kind = "frame",
                Selector = "#outer",
                Source = new LocatorExpression
                {
                    Kind = "frame",
                    Selector = "#inner",
                    Source = new LocatorExpression { Kind = "selector", Selector = "#drag1" },
                },
            },
            inner.Locator("#drag1").Query
        );
        Assert.Equal(
            new LocatorExpression
            {
                Kind = "frame",
                Selector = "#outer",
                Source = new LocatorExpression
                {
                    Kind = "frame",
                    Selector = "#inner",
                    Source = new LocatorExpression { Kind = "role", Role = "button" },
                },
            },
            inner.GetByRole("button").Query
        );
    }

    [Fact]
    public async Task Rejects_an_empty_selector_at_every_level()
    {
        await using var host = await HostAsync();
        var frame = host.Browser.FrameLocator("#result");

        Assert.Contains(
            "browser.frameLocator() requires a nonempty selector",
            Assert.Throws<TestException>(() => host.Browser.FrameLocator("")).Message,
            StringComparison.Ordinal
        );
        Assert.StartsWith(
            "locator() requires a nonempty selector",
            Assert.Throws<TestException>(() => frame.Locator("")).Message,
            StringComparison.Ordinal
        );
        Assert.StartsWith(
            "frameLocator() requires a nonempty selector",
            Assert.Throws<TestException>(() => frame.FrameLocator("")).Message,
            StringComparison.Ordinal
        );
    }

    // Partial: upstream's `refuses an unknown option and a locator passed as the options` and `refuses a frame's locator() any options,
    // rather than drop a within` pass a value the port's types cannot take (an unknown option key, a locator as the options, a second
    // argument to a frame's Locator), so the compiler refuses them.
    [Fact]
    public async Task Scopes_browser_locator_within_another_locator_keeping_that_locators_frame()
    {
        await using var host = await HostAsync();
        var row = host.Browser.FrameLocator("#grid").GetByRole("row");

        Assert.Equal(
            new LocatorExpression
            {
                Kind = "selector",
                Selector = "td.price",
                Parent = new LocatorExpression
                {
                    Kind = "frame",
                    Selector = "#grid",
                    Source = new LocatorExpression { Kind = "role", Role = "row" },
                },
            },
            host.Browser.Locator("td.price", new BrowserLocatorOptions { Within = row }).Query
        );
        Assert.Equal(
            new LocatorExpression { Kind = "selector", Selector = "td" },
            host.Browser.Locator("td", new BrowserLocatorOptions { Within = null }).Query
        );
    }

    private sealed class Host(IEngineSession session, Browser browser) : IAsyncDisposable
    {
        public Browser Browser { get; } = browser;

        public ValueTask DisposeAsync() => session.DisposeAsync();
    }

    private static async Task<Host> HostAsync()
    {
        var session = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        try
        {
            var screen = new Screen(
                _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
                (_, _, _) => Task.CompletedTask,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1)
            );
            var browser = new Browser(
                E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
                "web",
                null,
                Directory.GetCurrentDirectory(),
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1),
                () => CancellationToken.None,
                () => { },
                new SoftFailures()
            )
            {
                Context = new EngineFixtureContext(screen),
            };
            return new Host(session, browser);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }
}
