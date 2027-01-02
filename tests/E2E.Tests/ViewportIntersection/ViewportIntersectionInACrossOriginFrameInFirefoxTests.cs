// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.ClosingPopup.ClosingPopupPage;
using Intersection = E2E.Engine.ViewportIntersection;

namespace E2E.Tests.ViewportIntersection;

/// <summary>
/// Upstream's <c>describe('viewport intersection in a cross-origin frame, in Firefox')</c>
/// (<c>packages/web/tests/integration/viewport-intersection.test.ts</c>). Without Playwright's Firefox the test returns at once, as
/// upstream's <c>describe.skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ViewportIntersectionInACrossOriginFrameInFirefoxTests
{
    private static readonly OperationContext Operation = OperationContext.Test with
    {
        Timeout = TimeSpan.FromSeconds(10),
    };

    [Fact]
    public async Task Counts_what_the_page_around_the_frame_leaves_of_the_viewport()
    {
        if (!await InstalledAsync(BrowserName.Firefox))
        {
            return;
        }

        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var site = await TinySite.StartAsync(
            async context =>
            {
                requests.Enqueue($"{context.Request.UserHostName}{context.Request.Url!.AbsolutePath}");
                var other = $"http://localhost:{context.Request.Url!.Port}/framed";
                string Frame(string id) =>
                    $"<iframe id=\"{id}\" src=\"{other}\" style=\"width: 200px; height: 100px; border: 0\"></iframe>";
                await TinySite.RespondAsync(
                    context,
                    context.Request.Url.AbsolutePath == "/framed"
                        ? "<body style=\"margin: 0\"><button style=\"position: absolute; left: 0; top: 60px; width: 50px; height: 20px\">Pay</button>"
                        : $"<body style=\"margin: 0\">{Frame("shown")}<div style=\"height: 40px; overflow: hidden\">{Frame("clipped")}</div><div style=\"height: 3000px\"></div>{Frame("below")}"
                );
            },
            extraHosts: ["localhost"]
        );
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = BrowserName.Firefox }
        ).StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);

        async Task<Intersection> MeasureAsync(string frame)
        {
            // Upstream's vi.waitFor: the frame of another origin may still be loading.
            var deadline = DateTime.UtcNow.AddSeconds(10);
            IReadOnlyList<SemanticNode> found;
            while (true)
            {
                found = await session.LocateAsync(
                    WebLocators.FrameNode(frame, WebLocators.SelectorNode("button")),
                    TimeSpan.FromSeconds(10),
                    Operation,
                    CancellationToken.None
                );
                if (found.Count > 0 || DateTime.UtcNow >= deadline)
                {
                    break;
                }

                await Task.Delay(50);
            }

            if (found.Count == 0)
            {
                var frames = new List<string>();
                foreach (var shown in WebEngineAdapter.SurfaceOf(session)!.Page().Frames)
                {
                    frames.Add($"{shown.Url} buttons={await shown.Locator("button").CountAsync()}");
                }

                Assert.Fail(
                    $"no button in {frame}; frames: {string.Join(", ", frames)}; requests: {string.Join(", ", requests)}"
                );
            }

            var node = Assert.Single(found);
            return await session.ViewportIntersectionAsync(node, Operation, CancellationToken.None);
        }

        Assert.Equal(new Intersection(true, 1), await MeasureAsync("#shown"));
        Assert.Equal(new Intersection(false, 0), await MeasureAsync("#clipped"));
        Assert.Equal(new Intersection(false, 0), await MeasureAsync("#below"));
    }
}
