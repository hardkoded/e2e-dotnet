// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.NestedFrames;

/// <summary>The <c>it</c> outside any <c>describe</c> of upstream's <c>packages/web/tests/integration/nested-frames.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class NestedFramesTests
{
    [Fact]
    public async Task Taps_a_button_inside_nested_cross_site_iframes_at_deviceScaleFactor_2_when_only_the_full_Chromium_build_is_installed()
    {
        using var site = await TinySite.StartAsync(
            context =>
            {
                var port = context.Request.Url!.Port;
                var page = context.Request.Url.AbsolutePath switch
                {
                    "/" =>
                        $"<script>window.clicked = []; addEventListener('message', (event) => clicked.push(event.data))</script><iframe style=\"position:absolute;left:40px;top:60px;border:0;width:600px;height:450px\" src=\"http://localhost:{port}/middle\"></iframe>",
                    "/middle" =>
                        $"<iframe style=\"position:absolute;left:40px;top:60px;border:0;width:500px;height:370px\" src=\"http://127.0.0.1:{port}/inner\"></iframe>",
                    "/inner" =>
                        "<button style=\"position:absolute;left:100px;top:80px;width:60px;height:20px\" onclick=\"top.postMessage(this.textContent, `*`)\">Go</button>",
                    _ => "",
                };
                return TinySite.RespondAsync(context, "<!doctype html><style>body{margin:0}</style>" + page);
            },
            extraHosts: ["localhost"]
        );

        // Upstream hides the headless shell from its installed-browser lookup. Playwright picks the full build by channel.
        bool? headed = null;
        var engine = new WebEngineAdapter(new WebEngineOptions { DeviceScaleFactor = 2, Headless = true })
        {
            LaunchLocal = (playwright, options) =>
            {
                headed = options.Headed;
                return playwright.Chromium.LaunchAsync(
                    new BrowserTypeLaunchOptions
                    {
                        Channel = "chromium",
                        Timeout = (float)options.Timeout.TotalMilliseconds,
                        ChromiumSandbox = options.ChromiumSandbox,
                        Args = BrowserConnection.ChromiumArgs(options, fullBuild: true),
                    }
                );
            },
        };
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = site.Url },
            CancellationToken.None
        );
        Assert.False(headed);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var button = Assert.Single(
            await session.LocateAsync(
                WebLocators.FrameNode(
                    "iframe",
                    WebLocators.FrameNode(
                        "iframe",
                        LocatorExpression.ForRole("button", TextMatch.FromString("Go"), new RoleOptions())
                    )
                ),
                TimeSpan.FromSeconds(10),
                CancellationToken.None
            )
        );
        await session.PerformAsync(
            button,
            new LocatorAction.Tap(),
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(10),
            },
            CancellationToken.None
        );

        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.WaitForFunctionAsync("() => window.clicked.length > 0");
        Assert.Equal(["Go"], await page.EvaluateAsync<string[]>("() => window.clicked"));
    }
}
