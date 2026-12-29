// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TransformedFrames;
using Microsoft.Playwright;

namespace E2E.Tests.GivenUpPress;

/// <summary>
/// .NET-only: upstream releases over CDP, which its own Firefox and WebKit bridge takes, so no upstream <c>it</c> covers a long press given up there.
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

    public static TheoryData<BrowserName, string> Sources =>
        new()
        {
            { BrowserName.Firefox, "draggable" },
            { BrowserName.Firefox, "link" },
            { BrowserName.Firefox, "dialog" },
            { BrowserName.Webkit, "draggable" },
            { BrowserName.Webkit, "link" },
            { BrowserName.Webkit, "dialog" },
        };

    /// <summary>The page must not see the held pointer leave: that starts a drag of a draggable source or a link (issue #4786).</summary>
    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Releases_a_given_up_long_press_without_a_drag_or_a_click(BrowserName browser, string kind)
    {
        var source = kind switch
        {
            "draggable" => "<div data-testid=\"source\" draggable=\"true\">Source</div>",
            "link" => "<a data-testid=\"source\" href=\"#gone\">Source</a>",
            _ =>
                "<dialog><button data-testid=\"source\">Source</button></dialog><script>const dialog = document.querySelector('dialog');"
                    + " dialog.addEventListener('click', (event) => { if (event.target === dialog) dialog.close(); }); dialog.showModal()</script>",
        };
        var html = $$"""
            <!doctype html><style>e2e-release-cover, [popover] { clip-path: inset(0 0 0 25%) !important; }</style>{{source}}<script>
              var sourceEvents = [];
              for (const type of ['mousedown', 'mouseup', 'click', 'mousemove', 'dragstart', 'dragend', 'pointercancel']) {
                addEventListener(type, (event) => {
                  if (type !== 'mousemove' || event.buttons !== 0) {
                    sourceEvents.push(type + (event.target.dataset?.testid === 'source' ? '' : ' elsewhere'));
                  }
                }, true);
              }
            </script>
            """;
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
            await page.GotoAsync($"data:text/html;charset=utf-8,{Uri.EscapeDataString(html)}");
            var testId = LocatorExpression.For("testid", "source", new TextMatchOptions { Exact = true }, "testid");
            var node = Assert.Single(await session.LocateAsync(testId, Timeout, CancellationToken.None));

            await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(
                    node,
                    new LocatorAction.LongPress(TimeSpan.FromSeconds(4)),
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(2),
                    },
                    CancellationToken.None
                )
            );
            await page.WaitForTimeoutAsync(500);

            var events = await page.EvaluateAsync<string[]>("() => sourceEvents");
            Assert.Equal(["mousedown", "mouseup elsewhere", "click elsewhere"], events);
            Assert.DoesNotContain("#gone", page.Url);
            if (kind == "dialog")
            {
                Assert.True(await page.EvaluateAsync<bool>("() => document.querySelector('dialog').open"));
            }

            Assert.Equal(0, await page.Locator("e2e-release-cover").CountAsync());
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }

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
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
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

    /// <summary>A modal the cover cannot reach leaves it inert: the press is then released off the page.</summary>
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Releases_a_given_up_long_press_in_a_modal_of_a_closed_shadow_root(BrowserName browser)
    {
        const string Html = """
            <!doctype html><div></div><script>
              var clicks = 0;
              var presses = 0;
              const root = document.querySelector('div').attachShadow({ mode: 'closed' });
              root.innerHTML = '<dialog><button>Source</button></dialog>';
              root.querySelector('button').addEventListener('mousedown', () => presses++);
              root.querySelector('button').addEventListener('click', () => clicks++);
              var held = -1;
              root.querySelector('button').addEventListener('mousemove', (event) => held = event.buttons);
              root.querySelector('dialog').showModal();
              var at = () => { const r = root.querySelector('button').getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; };
            </script>
            """;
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
            await page.GotoAsync($"data:text/html;charset=utf-8,{Uri.EscapeDataString(Html)}");
            var at = await page.EvaluateAsync<double[]>("() => at()");

            await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAtAsync(
                    new Point(at![0], at[1]),
                    new PointerAction.LongPress(TimeSpan.FromSeconds(4)),
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(2),
                    },
                    CancellationToken.None
                )
            );
            await page.WaitForTimeoutAsync(500);

            Assert.Equal("1 0", await page.EvaluateAsync<string>("() => presses + ' ' + clicks"));

            // The button is up again: a move over the source holds none.
            await page.Mouse.MoveAsync((float)at![0] + 1, (float)at[1]);
            Assert.Equal(0, await page.EvaluateAsync<int>("() => held"));
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }

    /// <summary>A frame under a perspective, which the port cannot place on the page.</summary>
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Holds_a_long_press_on_an_element_of_a_frame_under_a_perspective(BrowserName browser)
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
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "long press in a frame under a perspective",
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var routes = new[] { "/bordered-perspective", "/in-perspective", "/in-perspective-pushed", "/in-dialog" };
        foreach (var route in routes)
        {
            await session.Screen.NavigateAsync(route);
            var right = session.Web().FrameLocator("iframe").GetByRole("button", "Right");
            await right.LongPressAsync();
            var clicked = await session.Web().EvaluateAsync<string[]>("() => window.clicked") ?? [];
            Assert.Equal(["Right"], clicked);

            // Given up, the same press clicks nothing more.
            var error = await Assert.ThrowsAnyAsync<Exception>(() =>
                right.LongPressAsync(
                    new LongPressOptions { Duration = TimeSpan.FromSeconds(8), Timeout = TimeSpan.FromSeconds(2) }
                )
            );
            Assert.Contains("the press was released after", error.ToString(), StringComparison.Ordinal);
            clicked = await session.Web().EvaluateAsync<string[]>("() => window.clicked") ?? [];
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
