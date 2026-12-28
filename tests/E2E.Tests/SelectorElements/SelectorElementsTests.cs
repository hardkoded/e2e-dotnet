// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.SelectorElements;

/// <summary>
/// .NET-only: upstream has no <c>it</c> for a <c>selector</c> that names an element the agent's tree does not list. Upstream resolves
/// every selector with Playwright and reads each match through its <c>e2e-read</c> engine, so any element is a node, and so does the port.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class SelectorElementsTests
{
    [Theory]
    [InlineData("body", 1)]
    [InlineData("html", 1)]
    [InlineData(":root", 1)]
    [InlineData("head", 1)]
    [InlineData("title", 1)]
    [InlineData("#outer, .inner", 2)]
    [InlineData("#outer", 1)]
    [InlineData("section.card", 1)]
    [InlineData("a", 1)]
    [InlineData("main#empty", 1)]
    [InlineData("button i.glyph", 1)]
    [InlineData("#shadow-menu i.in-shadow", 1)]
    [InlineData("#absent", 0)]
    public async Task Counts_every_element_a_selector_names(string selector, int expected)
    {
        await RunAsync(async session => Assert.Equal(expected, await session.Web().Locator(selector).CountAsync()));
    }

    [Fact]
    public async Task Asserts_the_visibility_of_body_and_of_a_wrapper()
    {
        await RunAsync(async session =>
        {
            await Expect.That(session.Web().Locator("body")).ToBeVisibleAsync();
            await Expect.That(session.Web().Locator("section.card")).ToBeVisibleAsync();
            await Expect.That(session.Web().Locator("head")).ToBeVisibleAsync(visible: false);
        });
    }

    [Fact]
    public async Task Scopes_a_query_to_the_children_of_an_element_the_tree_did_not_list()
    {
        await RunAsync(async session =>
        {
            Assert.Equal(1, await session.Web().Locator("#outer").GetByRole("link", "Open about").CountAsync());
            Assert.Equal(0, await session.Web().Locator("main#empty").GetByRole("link").CountAsync());
            Assert.Equal(1, await session.Web().Locator("div.inner").Filter(hasText: "Open about").CountAsync());
        });
    }

    [Fact]
    public async Task Reads_an_attribute_of_an_unlisted_element_and_acts_on_a_listed_one_after_it()
    {
        await RunAsync(async session =>
        {
            Assert.Equal("card", await session.Web().Locator("section.card").GetAttributeAsync("class"));
            await session.Web().Locator("a").TapAsync();
            await Expect.That(session.Screen).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/about$"));
        });
    }

    [Fact]
    public async Task Taps_an_unlisted_element()
    {
        await RunAsync(async session =>
        {
            await session.Web().Locator("#pad").TapAsync();
            await Expect.That(session.Screen).ToHaveTitleAsync("Pad clicked");
        });
    }

    [Fact]
    public async Task Reaches_an_unlisted_element_inside_a_frame()
    {
        await RunAsync(async session =>
        {
            Assert.Equal(1, await session.Web().FrameLocator("#box").Locator("#in-frame").CountAsync());
            Assert.Equal(
                1,
                await session
                    .Web()
                    .FrameLocator("#box")
                    .Locator("#in-frame")
                    .GetByRole("link", "Inside link")
                    .CountAsync()
            );
            var wrapper = session.Web().Locator("div.inner");
            await Expect.That(wrapper).ToBeVisibleAsync();
            await wrapper.TapAsync();
        });
    }

    [Fact]
    public async Task Reaches_an_unlisted_element_past_the_node_cap()
    {
        await RunAsync(
            async session =>
            {
                Assert.Equal(1, await session.Web().Locator("div.tail-wrap i.tail").CountAsync());
                Assert.Equal(1, await session.Web().Locator("div.tail-wrap").CountAsync());
            },
            "/crowded",
            "Crowded"
        );
    }

    private static async Task RunAsync(Func<E2ESession, Task> body, string path = "/wrappers", string? ready = null)
    {
        using var site = await WebPlatform.FixtureApp.StartAsync();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "selector elements",
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(4),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        await session.Screen.NavigateAsync(path);
        if (ready is null)
        {
            await Expect.That(session.Screen.GetByRole("link", "Open about")).ToBeVisibleAsync();
        }
        else
        {
            await Expect.That(session.Screen).ToHaveTitleAsync(ready);
        }

        await body(session);
    }
}
