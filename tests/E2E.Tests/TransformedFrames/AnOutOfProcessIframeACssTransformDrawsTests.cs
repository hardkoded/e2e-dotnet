// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TransformedFrames;

/// <summary>
/// Upstream's <c>describe('an out-of-process iframe a CSS transform draws')</c> of <c>packages/web/tests/integration/transformed-frames.test.ts</c>:
/// frames from another site, in a Chrome that isolates every site, keep their boxes and taps where a transform draws them.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AnOutOfProcessIframeACssTransformDrawsTests
{
    private const string Listen =
        "<!doctype html><style>body{margin:0}</style><script>window.clicked = []; addEventListener('message', (event) => clicked.push(event.data))</script>";

    [Fact]
    public async Task Taps_a_position_in_an_element_of_a_frame_a_transform_draws_upright()
    {
        await using var host = await HostAsync();
        await host.Session.Screen.NavigateAsync("/");
        var right = host.Session.Web().FrameLocator("iframe").GetByRole("button", "Right");
        TransformedFramesPages.AssertBox("/", (150, 50, 100, 40), await right.BoundingBoxAsync());
        await right.TapAsync(new TapOptions { Position = new Point(10, 10) });
        await host.PollClickedAsync();
    }

    [Fact]
    public async Task Places_and_taps_an_element_of_a_frame_inside_a_scaled_frame_from_another_site()
    {
        await using var host = await HostAsync();
        await host.Session.Screen.NavigateAsync("/scaled-nested");
        var right = host.Session.Web().FrameLocator("iframe").FrameLocator("iframe").GetByRole("button", "Right");
        TransformedFramesPages.AssertBox("/scaled-nested", (270, 50, 200, 80), await right.BoundingBoxAsync());
        await right.TapAsync(new TapOptions { Position = new Point(10, 10) });
        await host.PollClickedAsync();
    }

    [Fact]
    public async Task Taps_a_position_in_an_element_of_upright_turned_frames_inside_a_frame_from_another_site()
    {
        await using var host = await HostAsync();
        await host.Session.Screen.NavigateAsync("/nested");
        var right = host
            .Session.Web()
            .FrameLocator("iframe")
            .FrameLocator("iframe")
            .FrameLocator("iframe")
            .GetByRole("button", "Right");
        TransformedFramesPages.AssertBox("/nested", (180, 80, 100, 40), await right.BoundingBoxAsync());
        await right.TapAsync(new TapOptions { Position = new Point(10, 10) });
        await host.PollClickedAsync();
    }

    private static async Task<Host> HostAsync()
    {
        TinySite? site = null;
        RemoteChrome? chrome = null;
        try
        {
            site = await TinySite.StartAsync(Respond, extraHosts: ["localhost"]);
            chrome = await RemoteChrome.LaunchAsync(["--site-per-process"]);
            var endpoint = chrome.Endpoint;
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(
                        WebEngine.Create(
                            new WebEngineOptions
                            {
                                Headless = true,
                                Connect = new WebConnectOptions
                                {
                                    CdpEndpoint = _ => Task.FromResult<CdpTarget>(endpoint),
                                },
                            }
                        )
                    ),
                    HookApp = HookApps.At(site.Url),
                    Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                    BaseUrl = site.Url,
                    TestTitle = "an out-of-process iframe a CSS transform draws",
                    ActionTimeout = TimeSpan.FromSeconds(5),
                    AssertionTimeout = TimeSpan.FromSeconds(4),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            );
            return new Host(site, chrome, session);
        }
        catch
        {
            if (chrome is not null)
            {
                await chrome.DisposeAsync();
            }

            site?.Dispose();
            throw;
        }
    }

    private static async Task Respond(System.Net.HttpListenerContext context)
    {
        var port = context.Request.LocalEndPoint.Port;
        var other = $"http://localhost:{port}";
        var pages = new Dictionary<string, string>
        {
            ["/"] =
                $"{Listen}<iframe style=\"display:block;border:0;width:200px;height:40px;margin:50px;rotate:360deg\" src=\"{other}/frame\"></iframe>",
            ["/nested"] =
                $"{Listen}<iframe style=\"display:block;border:0;width:400px;height:200px;margin:10px\" src=\"{other}/outer\"></iframe>",
            ["/scaled-nested"] =
                $"{Listen}<iframe style=\"display:block;border:0;width:400px;height:200px;margin:10px;transform:scale(2);transform-origin:0 0\" src=\"{other}/holder\"></iframe>",
            ["/holder"] =
                "<!doctype html><style>body{margin:0}</style><iframe style=\"display:block;border:0;width:200px;height:40px;margin:20px 30px\" src=\"/frame\"></iframe>",
            ["/outer"] =
                "<!doctype html><style>body{margin:0}</style><iframe style=\"display:block;border:0;width:300px;height:140px;margin:20px;rotate:360deg\" src=\"/middle\"></iframe>",
            ["/middle"] =
                "<!doctype html><style>body{margin:0}</style><iframe style=\"display:block;border:0;width:200px;height:40px;margin:50px;rotate:360deg\" src=\"/frame\"></iframe>",
            ["/frame"] =
                "<style>body{margin:0}button{display:block;float:left;width:100px;height:40px;margin:0;border:0}</style>"
                + "<button onclick='top.postMessage(this.textContent, \"*\")'>Left</button>"
                + "<button onclick='top.postMessage(this.textContent, \"*\")'>Right</button>",
        };
        await TinySite.RespondAsync(
            context,
            pages.TryGetValue(context.Request.Url!.AbsolutePath, out var html) ? html : "not found"
        );
    }

    private sealed class Host(TinySite site, RemoteChrome chrome, E2ESession session) : IAsyncDisposable
    {
        public E2ESession Session { get; } = session;

        /// <summary>Upstream's <c>expect.poll(() => session.screen.evaluate('window.clicked')).toEqual(['Right'])</c>.</summary>
        public async Task PollClickedAsync()
        {
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            string[] clicked;
            do
            {
                clicked = await Session.Web().EvaluateAsync<string[]>("() => window.clicked") ?? [];
                if (clicked is ["Right"])
                {
                    return;
                }

                await Task.Delay(50);
            } while (DateTime.UtcNow < until);

            Assert.Equal(["Right"], clicked);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Session.DisposeAsync();
            }
            finally
            {
                try
                {
                    await chrome.DisposeAsync();
                }
                finally
                {
                    site.Dispose();
                }
            }
        }
    }
}
