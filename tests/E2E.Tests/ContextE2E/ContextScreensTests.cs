// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using E2E.Engine;

namespace E2E.Tests.ContextE2E;

/// <summary>
/// Upstream's <c>describe('context screens')</c> of the testbed's <c>context.e2e.ts</c> (<c>apps/testbed/tests/context.e2e.ts</c>): a popup is its
/// own screen while <c>Screen</c> stays on the opener, on the web engine in a real browser. The testbed's <c>content</c> pages are served here by a
/// site of the test's own. The directory is <c>ContextE2E</c>, since <c>Context</c> is a type of the library.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ContextScreensTests : IAsyncLifetime
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(400);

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

    private string Receipt =>
        Content(
            """
            <title>Receipt</title>
            <h1>Receipt</h1>
            <label>Note <input id="note"></label>
            <button onclick="opener.document.getElementById('status').textContent = 'Paid: ' + note.value">Confirm</button>
            """
        );

    private string Checkout =>
        Content(
            $$"""
            <title>Checkout</title>
            <button onclick="window.open('{{Receipt}}')">Pay</button>
            <p id="status" role="status">Unpaid</p>
            """
        );

    private async Task RunAsync(Func<E2ESession, WindowContext, Task> test)
    {
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(_origin + "/"),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = _origin + "/",
                TestTitle = "context screens",
            }
        );
        await session.Screen.NavigateAsync(Checkout);
        await test(session, (WindowContext)session.Context.Context!);
        session.Complete(null);
    }

    [Fact]
    public async Task Fails_as_ACTION_FAILED_when_the_trigger_opens_no_screen()
    {
        await RunAsync(
            async (session, context) =>
            {
                var failure = await Assert.ThrowsAsync<TestException>(() =>
                    context.WaitForScreenAsync(
                        () => session.Screen.GetByRole("status").TapAsync(),
                        new ActionOptions { Timeout = Short }
                    )
                );
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Contains("no new screen was open in time", failure.Message, StringComparison.Ordinal);
            }
        );
    }

    [Fact]
    public async Task Drives_a_popup_as_its_own_screen_while_screen_stays_on_the_opener()
    {
        await RunAsync(
            async (session, context) =>
            {
                var screen = context.Screen;
                var popup = await context.WaitForScreenAsync(() => screen.GetByRole("button", "Pay").TapAsync());

                // A popup is listed once its navigation commits, which is before its document has a title.
                Assert.Equal("Receipt", await TitleEventuallyAsync(popup, "Receipt"));
                Assert.Contains("/content?html=", await popup.Members<WebScreenMembers>().UrlAsync());

                // Opening it did not make it the active tab.
                await Expect.That((WebContext)context).ToHaveTitleAsync("Checkout");
                Assert.Equal(
                    new[] { true, false },
                    new[] { await screen.IsActiveAsync(), await popup.IsActiveAsync() }
                );

                // A matcher finds the open popup by its URL or title, and waits for one that is not open yet.
                Assert.Same(
                    popup,
                    await context.WaitForScreenAsync(
                        new ScreenMatcher
                        {
                            Title = "Receipt",
                            Url = new System.Text.RegularExpressions.Regex(@"/content\?html="),
                        }
                    )
                );
                var missing = await Assert.ThrowsAsync<TestException>(() =>
                    context.WaitForScreenAsync(
                        new ScreenMatcher { Title = "Refund" },
                        new ActionOptions { Timeout = Short }
                    )
                );
                Assert.Equal("ACTION_FAILED", missing.Code);
                Assert.Equal(
                    "context.waitForScreen: no screen with title \"Refund\" was open in time; open: \"Checkout\", \"Receipt\"",
                    missing.Message
                );
                await popup.GetByRole("textbox", "Note").FillAsync("order 7");
                await popup.GetByRole("button", "Confirm").TapAsync();

                await popup.ActivateAsync();
                Assert.Equal(
                    new[] { false, true },
                    new[] { await screen.IsActiveAsync(), await popup.IsActiveAsync() }
                );
                await Expect.That((WebContext)context).ToHaveTitleAsync("Receipt");

                // The popup is the active tab, and `screen` still reads the opener.
                await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("Paid: order 7");
                await Expect.That(screen.GetByRole("heading", "Receipt")).ToHaveCountAsync(0);
                Assert.Equal("Checkout", await screen.TitleAsync());
                // Every listed screen is its own object, the first tab's included: it is not the `screen` fixture.
                Assert.Equal(
                    ["other", "popup"],
                    (await context.ScreensAsync()).Select(each =>
                        ReferenceEquals(each, screen) ? "screen"
                        : ReferenceEquals(each, popup) ? "popup"
                        : "other"
                    )
                );
                Assert.Equal(
                    [true],
                    (
                        await context.ScreensAsync(
                            new ScreenMatcher { Title = new System.Text.RegularExpressions.Regex("^Rec") }
                        )
                    ).Select(each => ReferenceEquals(each, popup))
                );

                await popup.CloseAsync();
                Assert.True(await popup.IsClosedAsync());
                var remaining = await context.ScreensAsync();
                Assert.Equal("Checkout", await Assert.Single(remaining).TitleAsync());
                await Expect.That((WebContext)context).ToHaveTitleAsync("Checkout");
                await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("Paid: order 7");
            }
        );
    }

    [Fact]
    public async Task Types_into_the_screen_it_is_called_on_whichever_tab_is_active()
    {
        await RunAsync(
            async (session, context) =>
            {
                var popup = await context.WaitForScreenAsync(() =>
                    session.Screen.GetByRole("button", "Pay").TapAsync()
                );
                await popup.GetByRole("textbox", "Note").FocusAsync();
                await popup.Keyboard.TypeAsync("by keys");
                await popup.Keyboard.PressAsync("Backspace");
                await Expect.That(popup.GetByRole("textbox", "Note")).ToHaveValueAsync("by key");
            }
        );
    }

    /// <summary>The title of <paramref name="screen"/> once it says <paramref name="expected"/>, for up to ten seconds (upstream's <c>expect.poll</c>).</summary>
    private static async Task<string> TitleEventuallyAsync(WindowScreen screen, string expected)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var title = await screen.TitleAsync();
            if (title == expected || started.Elapsed > TimeSpan.FromSeconds(10))
            {
                return title;
            }

            await Task.Delay(50);
        }
    }
}
