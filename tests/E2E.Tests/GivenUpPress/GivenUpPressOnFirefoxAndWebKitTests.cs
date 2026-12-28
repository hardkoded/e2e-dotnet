// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TransformedFrames;
using Microsoft.Playwright;

namespace E2E.Tests.GivenUpPress;

/// <summary>
/// .NET-only: upstream's web engine drives Chromium only, so no upstream <c>it</c> covers a long press given up on Firefox or WebKit.
/// Chromium's is <c>releases a given-up press without a click</c> in <c>ChromiumPageRegressions</c>. Without the browser installed a test
/// returns at once.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class GivenUpPressOnFirefoxAndWebKitTests
{
    private const string Source = """
        <button data-testid="source">Source</button><script>
          for (const type of ['mousedown', 'mouseup', 'click']) {
            document.querySelector('button').addEventListener(type, () => { top.sourceEvents.push(type); });
          }
        </script>
        """;

    private static readonly string Page = $"""
        <!doctype html><script>var sourceEvents = [];</script>
        {Source}
        <iframe srcdoc="{Source.Replace("\"", "&quot;").Replace("testid=&quot;source", "testid=&quot;inner")}"></iframe>
        """;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static TheoryData<BrowserName, string> Targets =>
        new()
        {
            { BrowserName.Firefox, "node" },
            { BrowserName.Firefox, "frame" },
            { BrowserName.Firefox, "point" },
            { BrowserName.Webkit, "node" },
            { BrowserName.Webkit, "frame" },
            { BrowserName.Webkit, "point" },
        };

    [Theory]
    [MemberData(nameof(Targets))]
    public async Task Releases_a_long_press_the_timeout_cuts_short_without_a_click(BrowserName browser, string target)
    {
        var given = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(2) };
        await RunAsync(browser, target, async press =>
            await Assert.ThrowsAsync<EngineException>(() => press(given, CancellationToken.None))
        );
    }

    [Theory]
    [MemberData(nameof(Targets))]
    public async Task Releases_a_long_press_the_caller_cancels_without_a_click(BrowserName browser, string target) =>
        await RunAsync(browser, target, async press =>
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var error = await Record.ExceptionAsync(() =>
                press(OperationContext.Test with { Timeout = Timeout }, cancel.Token)
            );
            Assert.True(
                error is OperationCanceledException or EngineException { Code: EngineErrorCodes.Cancelled },
                $"not a cancellation: {error}"
            );
        });

    /// <summary>The held press replaced Playwright's click, which aimed a frame CSS scales by position.</summary>
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Holds_a_long_press_on_an_element_of_a_scaled_frame(BrowserName browser)
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        using var site = await TransformedFramesPages.ServeRoutesAsync();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "long press in a scaled frame",
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        foreach (var (route, depth) in new[] { ("/bordered-scaled", 1), ("/nested-scaled", 2) })
        {
            await session.Screen.NavigateAsync(route);
            var frame = session.Web().FrameLocator("iframe");
            if (depth == 2)
            {
                frame = frame.FrameLocator("iframe");
            }

            await frame.GetByRole("button", "Right").LongPressAsync();
            var clicked = await session.Web().EvaluateAsync<string[]>("() => window.clicked") ?? [];
            Assert.Equal(["Right"], clicked);
        }
    }

    private static async Task RunAsync(
        BrowserName browser,
        string target,
        Func<Func<OperationContext, CancellationToken, Task>, Task> giveUp
    )
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        var artifactsDir = Directory.CreateTempSubdirectory("e2e-given-up-press-").FullName;
        try
        {
            await using var session = await new WebEngineAdapter(
                new WebEngineOptions { Headless = true, BrowserName = browser }
            ).StartAsync(
                new EngineStartOptions { ArtifactsDir = artifactsDir, ActionTimeout = Timeout },
                CancellationToken.None
            );
            await session.OpenAsync("about:blank", CancellationToken.None);
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.GotoAsync($"data:text/html;charset=utf-8,{Uri.EscapeDataString(Page)}");

            var testId = LocatorExpression.For(
                "testid",
                target == "frame" ? "inner" : "source",
                new TextMatchOptions { Exact = true },
                "testid"
            );
            var expression = target == "frame" ? WebLocators.FrameNode("iframe", testId) : testId;
            var node = Assert.Single(await session.LocateAsync(expression, Timeout, CancellationToken.None));
            var box = await page.Locator("button").BoundingBoxAsync();
            var point = new Point(box!.X + (box.Width / 2), box.Y + (box.Height / 2));
            var held = new LocatorAction.LongPress(TimeSpan.FromSeconds(4));

            await giveUp(
                (context, cancellationToken) =>
                    target == "point"
                        ? session.PerformAtAsync(
                            point,
                            new PointerAction.LongPress(held.Duration),
                            context,
                            cancellationToken
                        )
                        : session.PerformAsync(node, held, context, cancellationToken)
            );

            // Past the whole hold: a press the call gave up on must not click late either.
            await page.WaitForTimeoutAsync(4000);
            Assert.Equal(["mousedown"], await page.EvaluateAsync<string[]>("() => sourceEvents"));

            // The button is up again: the next tap is a whole click.
            await page.EvaluateAsync("() => { sourceEvents = []; }");
            await session.PerformAsync(node, new LocatorAction.Tap(), CancellationToken.None);
            Assert.Equal(["mousedown", "mouseup", "click"], await page.EvaluateAsync<string[]>("() => sourceEvents"));
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }
}
