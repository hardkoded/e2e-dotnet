// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ContextE2E;

/// <summary>
/// Upstream's <c>test.describe('a locator built on a screen\'s locator')</c> of the testbed's <c>context.e2e.ts</c> (<c>apps/testbed/tests/context.e2e.ts</c>),
/// on the web engine in a real browser. The testbed's <c>content</c> pages are served here by a site of the test's own.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ALocatorBuiltOnAScreensLocatorTests : IAsyncLifetime
{
    private TinySite _site = null!;
    private string _origin = "";

    public async Task InitializeAsync()
    {
        _site = await TinySite.StartAsync(async context =>
        {
            if (context.Request.Url!.AbsolutePath == "/content")
            {
                await TinySite.RespondAsync(context, context.Request.QueryString["html"] ?? "");
                return;
            }

            context.Response.StatusCode = 404;
            context.Response.Close();
        });
        _origin = _site.Url.TrimEnd('/');
    }

    public Task DisposeAsync()
    {
        _site.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>The testbed's <c>content(html)</c>: a path that serves <paramref name="html"/>.</summary>
    private static string Content(string html) => "/content?html=" + Uri.EscapeDataString(html);

    private static readonly string OtherTab = Content(
        """
        <title>Other</title>
        <section data-testid="box"><span>Other</span><button onclick="this.textContent = 'Tapped'">Act</button></section>
        """
    );

    private static readonly string FirstTab = Content(
        $$"""
        <title>Main</title>
        <button onclick="window.open('{{OtherTab}}')">Open</button>
        <section data-testid="box"><span>Main</span><button onclick="this.textContent = 'Tapped'">Act</button></section>
        """
    );

    [Fact]
    public async Task Reads_and_acts_on_the_screen_its_part_came_from_while_another_tab_is_active()
    {
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(_origin + "/"),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = _origin + "/",
                TestTitle = "a locator built on a screen's locator",
            }
        );
        var screen = session.Screen;
        var context = (WindowContext)session.Context.Context!;
        await session.Screen.NavigateAsync(FirstTab);
        var other = await context.WaitForScreenAsync(() => screen.GetByRole("button", "Open").TapAsync());
        await other.ActivateAsync();
        await Expect.That((WebContext)context).ToHaveTitleAsync("Other");

        var members = ((WindowScreen)screen).Members<WebScreenMembers>();
        var otherMembers = other.Members<WebScreenMembers>();
        var first = screen.GetByTestId("box");
        // The other tab is active, but a selector within `screen`'s locator keeps the first tab, as `within.locator(selector)` would.
        await Expect
            .That(members.Locator("span", new BrowserLocatorOptions { Within = first }))
            .ToHaveTextAsync("Main");
        await members.Locator("button", new BrowserLocatorOptions { Within = first }).TapAsync();
        await Expect.That(screen.GetByRole("button", "Tapped")).ToHaveCountAsync(1);
        await Expect.That(other.GetByRole("button", "Act")).ToHaveCountAsync(1);
        // A held screen's selector reads that screen, and refuses a part from another one.
        await Expect
            .That(otherMembers.Locator("span", new BrowserLocatorOptions { Within = other.GetByTestId("box") }))
            .ToHaveTextAsync("Other");
        var refused = Assert.Throws<TestException>(() =>
            otherMembers.Locator("span", new BrowserLocatorOptions { Within = first })
        );
        Assert.Equal("INVALID_LOCATOR", refused.Code);
        // `filter({ has })` and `or` keep the screen their parts name.
        await Expect.That(members.Locator("section").Filter(screen.GetByText("Main"))).ToHaveCountAsync(1);
        await Expect.That(members.Locator("h1").Or(first.GetByText("Main"))).ToHaveTextAsync("Main");
        session.Complete(null);
    }
}
