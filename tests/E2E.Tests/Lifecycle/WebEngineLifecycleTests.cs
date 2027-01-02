// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Video;
using E2E.Tests.VideoEncoding;
using Microsoft.Playwright;

namespace E2E.Tests.Lifecycle;

[Collection(BrowserCollection.Name)]
public sealed class WebEngineLifecycleTests
{
    [Fact]
    public async Task Serves_consecutive_attempts_from_one_browser_and_survives_an_attempt_close()
    {
        using var site = await FixtureApp.StartAsync();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });

        await using (var first = await OpenAttemptAsync(engine, site.Url))
        {
            Assert.Equal("Home", await HeadingAsync(first));
            Assert.Equal("/", (await first.ObserveAsync(CancellationToken.None)).Route);
        }

        // The next attempt starts on the same engine once the first one closed.
        await using var second = await OpenAttemptAsync(engine, site.Url);
        Assert.Equal("Home", await HeadingAsync(second));
    }

    [Fact]
    public async Task Relaunches_after_dispose_and_stays_idempotent()
    {
        using var site = await FixtureApp.StartAsync();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        var first = await OpenAttemptAsync(engine, site.Url);
        Assert.Equal("Home", await HeadingAsync(first));
        await first.DisposeAsync();
        await first.DisposeAsync();

        await using var second = await OpenAttemptAsync(engine, site.Url);
        Assert.Equal("Home", await HeadingAsync(second));
    }

    [Fact]
    public async Task Opens_a_second_startAttempt_beside_the_first_and_keeps_the_first_intact()
    {
        using var site = await FixtureApp.StartAsync();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        await using var first = await OpenAttemptAsync(engine, site.Url);

        // `context.create()` asks for a second handle of the same engine: the worker holds both, each in a browser context of its own.
        await using var second = await OpenAttemptAsync(engine, site.Url);
        await first.OpenAsync(site.Url, CancellationToken.None);
        await second.OpenAsync(site.Url, CancellationToken.None);
        Assert.Equal("Home", await HeadingAsync(first));
        Assert.Equal("Home", await HeadingAsync(second));
        Assert.Equal("/", (await first.ObserveAsync(CancellationToken.None)).Route);

        // Closing the first leaves the second working.
        await first.DisposeAsync();
        Assert.Equal("Home", await HeadingAsync(second));
    }

    [Fact]
    public async Task Reports_a_pages_events_and_a_dialog_no_step_took_to_the_handle_it_happened_on_the_dialog_once_at_flush()
    {
        using var site = await FixtureApp.StartAsync();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        var firstLogs = new ConcurrentQueue<AppLogEntry>();
        var firstErrors = new ConcurrentQueue<Exception>();
        var secondLogs = new ConcurrentQueue<AppLogEntry>();
        var secondErrors = new ConcurrentQueue<Exception>();
        await using var first = await OpenAttemptWithSinksAsync(engine, site.Url, firstLogs, firstErrors);
        await using var second = await OpenAttemptWithSinksAsync(engine, site.Url, secondLogs, secondErrors);
        await ((IBrowserSession)first).EvaluateAsync(
            "() => { console.warn('from the first'); setTimeout(() => alert('nobody handles this'), 0); return null; }",
            null,
            false,
            CancellationToken.None
        );

        // The dialog has no handler: the attempt's flush reports it once, on the handle it happened on.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (firstErrors.Count != 1 && DateTime.UtcNow < deadline)
        {
            await first.SettleAttemptAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
            if (firstErrors.Count != 1)
            {
                await Task.Delay(25);
            }
        }

        var dialog = Assert.IsType<EngineException>(Assert.Single(firstErrors));
        Assert.Equal("INVALID_STATE", dialog.Code);
        Assert.Equal("unhandled alert dialog: nobody handles this", dialog.Message);
        var console = Assert.Single(firstLogs, entry =>
            entry.Source == AppLogSource.Console && entry.Level == AppLogLevel.Warning && entry.Text == "from the first"
        );
        Assert.Matches(@"^tab-\d+$", console.ScreenId ?? "");
        Assert.True(console.FirstScreen);

        // Reported once: neither the next flush nor the next step sees it again.
        await first.SettleAttemptAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.Single(firstErrors);
        await first.OpenAsync(site.Url, CancellationToken.None);
        Assert.Equal("Home", await HeadingAsync(first));
        await second.SettleAttemptAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.Empty(secondErrors);
        Assert.DoesNotContain(secondLogs, entry => entry.Source == AppLogSource.Console);
    }

    [Fact]
    public async Task Partial_round_trips_persisted_state_through_capture_and_restore_and_reset_drops_it()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await OpenAttemptAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            site.Url
        );

        await session.OpenAsync(site.Url + "state?set=abc", CancellationToken.None);
        Assert.Equal("abc", await HeadingAsync(session));
        var state = await session.CaptureStateAsync(CancellationToken.None);
        var captured = JsonNode.Parse(Encoding.UTF8.GetString(await state.Data.ToArrayAsync()))!.AsObject();
        Assert.Equal("playwright-storage-state", (string?)captured["format"]);
        Assert.Equal(2, (int?)captured["version"]);

        await session.ClearStateAsync(CancellationToken.None);
        await session.OpenAsync(site.Url + "state", CancellationToken.None);
        Assert.Equal("none", await HeadingAsync(session));

        await session.RestoreStateAsync(state, CancellationToken.None);
        await session.OpenAsync(site.Url + "state", CancellationToken.None);
        Assert.Equal("abc", await HeadingAsync(session));

        // A restart keeps the persisted state and shows nothing until the harness reopens the app.
        await session.RestartAsync(CancellationToken.None);
        Assert.Equal("about:blank", WebEngineAdapter.SurfaceOf(session)!.Page().Url);
        // The port's Route is the URL without its origin, so about:blank reads "blank" where upstream's location reads the whole URL.
        Assert.Equal("blank", (await session.ObserveAsync(CancellationToken.None)).Route);
        await session.OpenAsync(site.Url + "state", CancellationToken.None);
        Assert.Equal("abc", await HeadingAsync(session));

        var invalid = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.RestoreStateAsync(
                new EngineStorageData(
                    Blob.FromBytes(
                        Encoding.UTF8.GetBytes(
                            """{"format":"playwright-storage-state","version":1,"state":"/etc/passwd"}"""
                        )
                    )
                ),
                CancellationToken.None
            )
        );
        Assert.Equal("SESSION_INVALID", invalid.Code);
        var notJson = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.RestoreStateAsync(
                new EngineStorageData(Blob.FromBytes(Encoding.UTF8.GetBytes("not json"))),
                CancellationToken.None
            )
        );
        Assert.Equal("SESSION_INVALID", notJson.Code);
    }

    [Fact]
    public async Task Fails_with_ENGINE_FAILURE_after_Chromium_is_killed_then_reopens_the_app_on_a_fresh_browser_also_when_a_state_reset_comes_first()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                BaseUrl = site.Url,
                HookApp = HookApps.At(site.Url),
                TestTitle = "web engine lifecycle",
                TestTimeout = TimeSpan.FromSeconds(60),
            }
        );
        await WebEngineTests.RunAsync(session, async () =>
        {
            async Task KillAsync()
            {
                var browser = WebEngineAdapter.SurfaceOf(session.WebSession())!.Context().Browser!;
                var cdp = await browser.NewBrowserCDPSessionAsync();
                var info = await cdp.SendAsync("SystemInfo.getProcessInfo");
                var pid = info!
                    .Value.GetProperty("processInfo")
                    .EnumerateArray()
                    .First(process => process.GetProperty("type").GetString() == "browser")
                    .GetProperty("id")
                    .GetInt32();
                var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                browser.Disconnected += (_, _) => disconnected.TrySetResult();
                using (var process = System.Diagnostics.Process.GetProcessById(pid))
                {
                    process.Kill();
                }

                await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }

            await session.App.OpenAsync();
            await KillAsync();

            var lost = await Assert.ThrowsAsync<EngineException>(() =>
                session.Screen.GetByRole("heading").CountAsync()
            );
            Assert.Equal(EngineErrorCodes.EngineFailure, lost.Code);
            Assert.Contains("CDP transport disconnected", lost.Message, StringComparison.Ordinal);

            await session.App.OpenAsync();
            await Expect.That(session.Screen.GetByRole("heading")).ToHaveTextAsync("Home");
            Assert.Single(WebEngineAdapter.SurfaceOf(session.WebSession())!.Context().Pages);

            await KillAsync();
            await session.Context.Storage.ClearAsync();
            await session.App.OpenAsync();
            await Expect.That(session.Screen.GetByRole("heading")).ToHaveTextAsync("Home");
        });
    }

    [Fact]
    public async Task Refuses_a_malformed_cookie_origin_or_IndexedDB_database_before_it_replaces_the_live_context()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await OpenAttemptAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            site.Url
        );
        await session.OpenAsync(site.Url + "state?set=kept", CancellationToken.None);
        Assert.Equal("kept", await HeadingAsync(session));

        static EngineStorageData Malformed(string state) =>
            new(
                Blob.FromBytes(
                    Encoding.UTF8.GetBytes($$"""{"format":"playwright-storage-state","version":1,"state":{{state}}}""")
                )
            );

        foreach (
            var state in new[]
            {
                """{"cookies":[null],"origins":[]}""",
                """{"cookies":[{"name":"a","value":"b","domain":"localhost"}],"origins":[]}""",
                """{"cookies":[],"origins":[{"origin":"http://localhost","localStorage":[null]}]}""",
                """{"cookies":[],"origins":[{"origin":"https://example.com","localStorage":[],"indexedDB":[{}]}]}""",
                """{"cookies":[],"origins":[{"origin":"https://example.com","localStorage":[],"indexedDB":[{"name":"db","version":1,"stores":[{"name":"s","autoIncrement":false,"records":[null],"indexes":[]}]}]}]}""",
            }
        )
        {
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(Malformed(state), CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
        }

        // The refused write left the context as it was: its storage still reads, and the app still shows what it set.
        var captured = JsonNode
            .Parse(
                Encoding.UTF8.GetString(
                    await (await session.CaptureStateAsync(CancellationToken.None)).Data.ToArrayAsync()
                )
            )!
            .AsObject();
        Assert.Equal("playwright-storage-state", (string?)captured["format"]);
        Assert.Equal(2, (int?)captured["version"]);
        await session.OpenAsync(site.Url + "state", CancellationToken.None);
        Assert.Equal("kept", await HeadingAsync(session));
    }

    [Fact]
    public async Task Keeps_the_live_page_cookies_and_storage_when_Chromium_rejects_a_restore()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await OpenAttemptAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            site.Url
        );
        await session.OpenAsync(site.Url + "state?set=kept", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.EvaluateAsync(
            "() => { document.cookie = 'user=alice'; sessionStorage.setItem('draft', 'unsaved'); }"
        );
        var saved = await session.CaptureStateAsync(CancellationToken.None);
        var origin = site.Url.TrimEnd('/');
        const string cookie = """{"name":"user","value":"private-value","domain":"localhost","path":"/"}""";
        foreach (
            var state in new[]
            {
                $$"""{"cookies":[],"origins":[{"origin":"{{origin}}","localStorage":[],"indexedDB":[{"name":"private-value","version":0,"stores":[]}]}]}""",
                $$"""{"cookies":[],"origins":[{"origin":"{{origin}}","localStorage":[],"opfs":[{}]}]}""",
                $$"""{"cookies":[{"name":"user","value":"private-value","domain":"localhost","path":"/","expires":-5}],"origins":[]}""",
                $$"""{"cookies":[{{cookie}}],"origins":[{"origin":"invalid-private-value","localStorage":[]}]}""",
            }
        )
        {
            var data = new EngineStorageData(
                Blob.FromBytes(
                    Encoding.UTF8.GetBytes($$"""{"format":"playwright-storage-state","version":1,"state":{{state}}}""")
                )
            );
            var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.RestoreStateAsync(data, CancellationToken.None)
            );
            Assert.Equal("SESSION_INVALID", error.Code);
            Assert.DoesNotContain("private-value", error.Message);
            Assert.Null(error.InnerException);
            Assert.Same(page, WebEngineAdapter.SurfaceOf(session)!.Page());
            Assert.Equal(
                ["user=alice", "kept", "unsaved"],
                await page.EvaluateAsync<string[]>(
                    "() => [document.cookie, localStorage.getItem('token'), sessionStorage.getItem('draft')]"
                )
            );
            Assert.Equal(
                Encoding.UTF8.GetString(await saved.Data.ToArrayAsync()),
                Encoding.UTF8.GetString(
                    await (await session.CaptureStateAsync(CancellationToken.None)).Data.ToArrayAsync()
                )
            );
            Assert.Equal([page.Context], page.Context.Browser!.Contexts);
        }

        await session.RestoreStateAsync(saved, CancellationToken.None);
        Assert.True(page.IsClosed);
    }

    /// <summary>
    /// Partial: upstream also refuses the restore when the provider refuses a second browser context, which this test cannot
    /// stage on a live Playwright browser (its <c>IBrowser.NewContextAsync</c> takes no test seam); the reset after a refused
    /// restore is checked here.
    /// </summary>
    [Fact]
    public async Task Partial_Keeps_the_page_usable_when_the_provider_refuses_a_second_context_and_still_allows_reset()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await OpenAttemptAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            site.Url
        );
        await session.OpenAsync(site.Url + "state?set=kept", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await session.CaptureStateAsync(CancellationToken.None);
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.RestoreStateAsync(
                new EngineStorageData(Blob.FromBytes(Encoding.UTF8.GetBytes("not json"))),
                CancellationToken.None
            )
        );
        Assert.Equal("SESSION_INVALID", error.Code);
        Assert.Same(page, WebEngineAdapter.SurfaceOf(session)!.Page());
        Assert.Equal("kept", await page.EvaluateAsync<string>("() => localStorage.getItem('token')"));
        await session.ClearStateAsync(CancellationToken.None);
        Assert.True(page.IsClosed);
    }

    [Fact]
    public async Task Waits_for_the_web_fonts_the_page_is_loading_for_the_whole_timeout_before_a_screenshot_and_an_observations_pixels()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        Task<string> LoadFontAsync(string url) =>
            page.EvaluateAsync<string>(
                """
                (source) => {
                  const face = new FontFace('Late', `url(${source})`);
                  document.fonts.add(face);
                  face.load().catch(() => undefined);
                  return document.fonts.status;
                }
                """,
                url
            );
        Task<string> FontsStatusAsync() => page.EvaluateAsync<string>("() => document.fonts.status");

        Assert.Equal("loading", await LoadFontAsync("/late-font?shot"));
        await session.ScreenshotAsync(CancellationToken.None);
        Assert.Equal("loaded", await FontsStatusAsync());

        Assert.Equal("loading", await LoadFontAsync("/late-font?observe"));
        var snapshot = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        Assert.NotNull(snapshot.Pixels);
        Assert.Equal("loaded", await FontsStatusAsync());

        await page.EvaluateAsync(
            """
            () => new Promise((resolve) => {
              const frame = document.createElement('iframe');
              frame.srcdoc = '<p>framed</p>';
              frame.addEventListener('load', () => resolve(), { once: true });
              document.body.append(frame);
            })
            """
        );
        Task<string> LoadFrameFontAsync(string url) =>
            page.EvaluateAsync<string>(
                """
                (source) => {
                  const view = document.querySelector('iframe').contentWindow;
                  const face = new view.FontFace('Late', `url(${source})`);
                  view.document.fonts.add(face);
                  face.load().catch(() => undefined);
                  return view.document.fonts.status;
                }
                """,
                site.Url.TrimEnd('/') + url
            );
        Task<string> FrameFontsStatusAsync() =>
            page.EvaluateAsync<string>("() => document.querySelector('iframe').contentDocument.fonts.status");

        Assert.Equal("loading", await LoadFrameFontAsync("/late-font?frame"));
        await session.ScreenshotAsync(CancellationToken.None);
        Assert.Equal("loaded", await FrameFontsStatusAsync());

        // Long enough never to load within the test, short enough not to outlive the run.
        Assert.Equal("loading", await LoadFrameFontAsync("/late-font?ms=60000&frame"));
        await session.ScreenshotAsync(
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(6),
            },
            CancellationToken.None
        );
        Assert.Equal("loading", await FrameFontsStatusAsync());

        Assert.Equal("loading", await LoadFontAsync("/late-font?ms=6000"));
        await session.ScreenshotAsync(
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromSeconds(15),
            },
            CancellationToken.None
        );
        Assert.Equal("loaded", await FontsStatusAsync());

        // Long enough never to load within the test, short enough not to outlive the run.
        Assert.Equal("loading", await LoadFontAsync("/late-font?ms=60000"));
        var timedOut = await Assert.ThrowsAsync<EngineException>(() =>
            session.ScreenshotAsync(
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(1),
                },
                CancellationToken.None
            )
        );
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);
        Assert.Equal("loading", await FontsStatusAsync());
    }

    [Fact]
    public async Task Renders_at_deviceScaleFactor_screen_screenshot_is_at_device_pixels_the_observation_at_CSS_pixels()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "form",
            new WebEngineOptions
            {
                Headless = true,
                Viewport = new WebViewport(400, 300),
                DeviceScaleFactor = 2,
            }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        Assert.Equal(2, await page.EvaluateAsync<double>("() => devicePixelRatio"));

        var screenshot = await session.ScreenshotAsync(CancellationToken.None);
        Assert.Equal((800, 600), Pixels.ReadPngSize(screenshot.Png));

        var snapshot = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        Assert.Equal(new TraceViewport(400, 300), snapshot.Viewport);
        Assert.NotNull(snapshot.Pixels);
        Assert.Equal((400, 300), Pixels.ReadPngSize(snapshot.Pixels.Png));
    }

    [Fact]
    public async Task Keeps_deviceScaleFactor_on_the_contexts_that_replace_the_first_a_state_reset_and_a_session_restore()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "form",
            new WebEngineOptions
            {
                Headless = true,
                Viewport = new WebViewport(400, 300),
                DeviceScaleFactor = 2,
            }
        );
        Task<double> Ratio() =>
            WebEngineAdapter.SurfaceOf(session)!.Page().EvaluateAsync<double>("() => devicePixelRatio");
        var state = await session.CaptureStateAsync(CancellationToken.None);

        await session.ClearStateAsync(CancellationToken.None);
        await session.OpenAsync(site.Url + "form", CancellationToken.None);
        Assert.Equal(2, await Ratio());

        await session.RestoreStateAsync(state, CancellationToken.None);
        await session.OpenAsync(site.Url + "form", CancellationToken.None);
        Assert.Equal(2, await Ratio());
    }

    [Fact]
    public async Task Follows_the_window_under_viewport_null_and_swipes_by_it()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "form",
            new WebEngineOptions { Headless = true, Viewport = null }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        Assert.Null(page.ViewportSize);
        var measured = await page.EvaluateAsync<int[]>("() => [innerWidth, innerHeight]");
        Assert.True(measured[0] > 0);

        await page.SetContentAsync("<div style=\"height: 5000px\">tall</div>");
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await page.WaitForFunctionAsync("() => window.scrollY > 0");
        Assert.Equal(measured[1] / 2, await page.EvaluateAsync<int>("() => window.scrollY"));
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Up, 0.8, TimeSpan.FromMilliseconds(150)),
            CancellationToken.None
        );
        await page.WaitForFunctionAsync("() => window.scrollY == 0");
    }

    private static async Task WaitForAsync(Func<Task<bool>> ready)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await ready())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.True(await ready(), "the condition did not hold in time");
    }

    [Fact]
    public async Task Swipes_the_scroll_container_under_the_viewport_centre_by_a_share_of_that_container_in_the_document_and_inside_a_shadow_root()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var swipe = new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400));
        async Task<(int, int)> OffsetsAsync() =>
            (
                await page.EvaluateAsync<int>("() => document.querySelector('#pane')?.scrollTop ?? -1"),
                await page.EvaluateAsync<int>("() => window.scrollY")
            );
        async Task<(int, int)> ShadowOffsetsAsync() =>
            (
                await page.EvaluateAsync<int>(
                    "() => document.querySelector('#host')?.shadowRoot?.querySelector('#pane')?.scrollTop ?? -1"
                ),
                await page.EvaluateAsync<int>("() => window.scrollY")
            );
        async Task<(int, int)> BodyOffsetsAsync() =>
            (
                await page.EvaluateAsync<int>("() => document.body.scrollTop"),
                await page.EvaluateAsync<int>("() => window.scrollY")
            );

        await page.SetContentAsync(
            """
            <body style="margin: 0; height: 3000px">
              <div id="pane" style="position: fixed; top: 200px; left: 0; right: 0; height: 300px; overflow: auto">
                <div style="height: 3000px"></div>
              </div>
            </body>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () => await OffsetsAsync() == (150, 0));

        // The same pane is found and measured inside an open shadow root.
        await page.SetContentAsync("""<body style="margin: 0; height: 3000px"><div id="host"></div></body>""");
        await page.EvaluateAsync(
            """
            () => {
              const root = document.querySelector('#host')?.attachShadow({ mode: 'open' });
              if (root !== undefined) root.innerHTML = '<div id="pane" style="position: fixed; top: 200px; left: 0; right: 0; height: 300px; overflow: auto"><div style="height: 3000px"></div></div>';
            }
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () => await ShadowOffsetsAsync() == (150, 0));

        // `body` scrolls independently when the root element sets `overflow`.
        await page.SetContentAsync(
            """
            <!DOCTYPE html>
            <html style="overflow: hidden">
              <body style="margin: 250px 0 0; height: 300px; overflow: auto"><div style="height: 3000px"></div></body>
            </html>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () => await BodyOffsetsAsync() == (150, 0));

        // It does too when the root element clips only the other axis.
        await page.SetContentAsync(
            """
            <!DOCTYPE html>
            <html style="overflow-x: clip">
              <body style="margin: 250px 0 0; height: 300px; overflow: auto"><div style="height: 3000px"></div></body>
            </html>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () => await BodyOffsetsAsync() == (150, 0));

        // A distance shorter than a pixel of the container still scrolls one pixel.
        await page.SetContentAsync(
            """
            <body style="margin: 0; height: 3000px">
              <div id="pane" style="position: fixed; top: 200px; left: 0; right: 0; height: 300px; overflow: auto">
                <div style="height: 3000px"></div>
              </div>
            </body>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Down, 0.001, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await WaitForAsync(async () => await OffsetsAsync() == (1, 0));
    }

    [Fact]
    public async Task Swipes_the_viewport_by_its_own_size_when_the_pane_under_the_centre_is_at_its_end_unless_the_pane_stops_the_scroll_from_chaining_in_either_text_direction_writing_mode_or_flex_order()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var swipe = new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400));
        async Task AtEndAsync(string overscroll)
        {
            await page.SetContentAsync(
                $"""
                <body style="margin: 0; height: 5000px">
                  <div id="pane" style="position: fixed; top: 310px; left: 0; right: 0; height: 100px; overflow: auto; overscroll-behavior: {overscroll}">
                    <div style="height: 1000px"></div>
                  </div>
                </body>
                """
            );
            // Replacing the content keeps the window's scroll offset.
            await page.EvaluateAsync(
                """
                () => {
                  window.scrollTo(0, 0);
                  const pane = document.querySelector('#pane');
                  if (pane !== null) pane.scrollTop = pane.scrollHeight;
                }
                """
            );
            await session.ObserveAsync(CancellationToken.None);
        }

        // The browser chains the wheel to the window, which scrolls half the viewport rather than half the pane.
        await AtEndAsync("auto");
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () => await page.EvaluateAsync<int>("() => window.scrollY") == 360);

        await AtEndAsync("contain");
        await session.SwipeAsync(swipe, CancellationToken.None);
        await WaitForAsync(async () =>
            (
                await page.EvaluateAsync<int>("() => document.querySelector('#pane')?.scrollTop ?? -1"),
                await page.EvaluateAsync<int>("() => window.scrollY")
            ) == (900, 0)
        );

        // A right-to-left pane starts at its right edge, with its content to the left.
        await page.SetContentAsync(
            """
            <body style="margin: 0">
              <div id="pane" dir="rtl" style="position: fixed; top: 0; left: 340px; width: 600px; height: 720px; overflow: auto">
                <div style="width: 3000px; height: 10px"></div>
              </div>
            </body>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await WaitForAsync(async () =>
            await page.EvaluateAsync<int>("() => document.querySelector('#pane')?.scrollLeft") == -300
        );

        // Vertical Japanese text starts at the right edge too, with later columns to the left.
        await page.SetContentAsync(
            """
            <body style="margin: 0">
              <div id="pane" style="position: fixed; top: 0; left: 340px; width: 600px; height: 720px; overflow: auto; writing-mode: vertical-rl">
                <div style="width: 3000px; height: 10px"></div>
              </div>
            </body>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await WaitForAsync(async () =>
            await page.EvaluateAsync<int>("() => document.querySelector('#pane')?.scrollLeft") == -300
        );

        // A bottom-anchored feed starts at its bottom edge, with its earlier entries above.
        await page.SetContentAsync(
            """
            <body style="margin: 0">
              <div id="pane" style="position: fixed; top: 310px; left: 0; right: 0; height: 100px; overflow: auto; display: flex; flex-direction: column-reverse">
                <div style="flex: 0 0 1000px"></div>
              </div>
            </body>
            """
        );
        await session.ObserveAsync(CancellationToken.None);
        await session.SwipeAsync(
            new LocatorAction.Swipe(ScrollDirection.Up, 0.5, TimeSpan.FromMilliseconds(400)),
            CancellationToken.None
        );
        await WaitForAsync(async () =>
            await page.EvaluateAsync<int>("() => document.querySelector('#pane')?.scrollTop") == -50
        );
    }

    [Fact]
    public async Task Reports_an_unopened_page_as_INVALID_STATE_never_as_a_missing_node()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(10) },
            CancellationToken.None
        );
        var error = await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", error.Code);
    }

    [Fact]
    public async Task Cancels_an_in_flight_operation_when_its_signal_aborts_instead_of_waiting_out_Playwright()
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(10) },
            CancellationToken.None
        );
        using var controller = new CancellationTokenSource();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var pending = session.OpenAsync(site.Url + "slow", controller.Token);
        controller.CancelAfter(TimeSpan.FromMilliseconds(100));
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => pending);
        Assert.Equal("CANCELLED", error.Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Reports_the_configured_test_id_attribute_as_testId_on_observed_and_located_nodes_alike()
    {
        using var site = await TinySite.StartAsync(
            """
            <!DOCTYPE html>
            <html><body><button data-qa="go">Go</button><button data-testid="stop">Stop</button></body></html>
            """
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, TestIdAttribute = "data-qa" })
                ),
                BaseUrl = site.Url,
                HookApp = HookApps.At(site.Url),
                TestTitle = "web engine lifecycle > test id",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
        Exception? failure = null;
        try
        {
            await session.Screen.NavigateAsync("/");
            var observed = WebSemanticsTests
                .Flatten((await session.Screen.ObserveAsync(CancellationToken.None)).Roots)
                .ToList();
            var go = observed.Single(node => node.Name == "Go");
            var stop = observed.Single(node => node.Name == "Stop");
            Assert.Equal("go", go.TestId);
            Assert.Null(stop.TestId);
            // The tree carries the id as a field, not as an attribute.
            Assert.False(go.Attributes?.ContainsKey("data-qa") ?? false);

            Assert.Equal(
                ["go"],
                (await session.Screen.GetByTestId("go").ResolveAsync(CancellationToken.None)).Select(node =>
                    node.TestId
                )
            );
            Assert.Empty(await session.Screen.GetByTestId("stop").ResolveAsync(CancellationToken.None));
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            session.Complete(failure);
        }
    }

    [Fact]
    public async Task Partial_Declares_the_full_deterministic_tier_plus_the_browser_fixture()
    {
        using var site = await FixtureApp.StartAsync();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        Assert.Equal("web", ((IEngine)engine).Name);
        // The port's capabilities are flags with no pointer, artifacts, or browser member: the pointer kinds are the session's own list,
        // and the browser fixture (Browser) is always there.
        const EngineCapabilities Tier =
            EngineCapabilities.Observation
            | EngineCapabilities.Actions
            | EngineCapabilities.Location
            | EngineCapabilities.Keyboard
            | EngineCapabilities.ViewportIntersection
            | EngineCapabilities.State;
        Assert.Equal(Tier, engine.Capabilities & Tier);
        Assert.True(engine.Capabilities.HasFlag(EngineCapabilities.Screenshot | EngineCapabilities.Video));
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(10) },
            CancellationToken.None
        );
        Assert.NotEmpty(session.PointerActionKinds);
    }

    [Fact]
    public async Task Partial_Treats_endAttempt_before_startAttempt_and_dispose_on_a_cold_engine_as_no_ops()
    {
        using var site = await FixtureApp.StartAsync();
        // The port has no endAttempt: a session is the attempt (a deliberate .NET design, see COMPATIBILITY.md). The cold engine's dispose, and a session that serves the page after it, are ported.
        var cold = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        await cold.DisposeAsync();
        await cold.DisposeAsync();

        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        await engine.DisposeAsync();
        await using var session = await OpenAttemptAsync(engine, site.Url);
        Assert.Equal("Home", await HeadingAsync(session));
    }

    [Fact]
    public async Task Records_a_video_per_page_at_the_viewport_size_a_restart_and_a_state_reset_each_continue_in_a_new_segment()
    {
        using var site = await FixtureApp.StartAsync();
        using var dir = new TempDirectory();
        await using var session = await StartWithArtifactsAsync(site.Url, dir.Path);
        await session.OpenAsync(site.Url + "form", CancellationToken.None);
        await session.StartVideoAsync(CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var viewport = page.ViewportSize!;
        // Observations, actions, and captures run as they would without a recording.
        var observed = WebSemanticsTests
            .Flatten(
                (
                    await session.ObserveAsync(
                        new ObserveOptions { Pixels = true },
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None
                    )
                ).Roots
            )
            .ToList();
        var textbox = observed.First(node => node.Role == "textbox" && node.Name == "First");
        await session.PerformAsync(textbox, new LocatorAction.Fill("recorded"), CancellationToken.None);
        await session.ScreenshotArtifactAsync("shot", CancellationToken.None);
        await SettleAsync(WebEngineAdapter.SurfaceOf(session)!.Page());
        // A restart closes the page and opens another, blank until the harness reopens the app: the recording continues in a second segment.
        await session.RestartAsync(CancellationToken.None);
        Assert.NotSame(page, WebEngineAdapter.SurfaceOf(session)!.Page());
        Assert.Equal("about:blank", WebEngineAdapter.SurfaceOf(session)!.Page().Url);
        await session.OpenAsync(site.Url + "form", CancellationToken.None);
        await SettleAsync(WebEngineAdapter.SurfaceOf(session)!.Page());
        // A state reset recreates the context; the recording continues in a third.
        await session.ClearStateAsync(CancellationToken.None);
        Assert.Empty(WebEngineAdapter.SurfaceOf(session)!.Context().Pages);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await SettleAsync(WebEngineAdapter.SurfaceOf(session)!.Page());
        var segments = VideoFiles(await session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(
            ["video/video.webm", "video/video-part2.webm", "video/video-part3.webm"],
            segments.Select(segment => segment.Relative())
        );
        var viewer = WebEngineAdapter.SurfaceOf(session)!.Page();
        foreach (var segment in segments)
        {
            await AssertSegmentAtViewportAsync(viewer, dir.Path, segment, viewport.Width, viewport.Height);
        }
    }

    [Fact]
    public async Task Records_a_video_started_mid_attempt_at_the_viewport_size_with_a_frame_every_40_ms_each_time_it_starts()
    {
        using var site = await FixtureApp.StartAsync();
        using var dir = new TempDirectory();
        await using var session = await StartWithArtifactsAsync(site.Url, dir.Path);
        // A host that records on demand, after the page is open.
        await session.OpenAsync(site.Url, CancellationToken.None);
        var viewer = WebEngineAdapter.SurfaceOf(session)!.Page();
        var viewport = viewer.ViewportSize!;
        List<VideoFile> segments = [];
        foreach (var url in new[] { site.Url + "form", site.Url })
        {
            await session.StartVideoAsync(CancellationToken.None);
            await session.OpenAsync(url, CancellationToken.None);
            await SettleAsync(viewer);
            segments.AddRange(VideoFiles(await session.StopVideoAsync(CancellationToken.None)));
        }

        Assert.Equal(["video/video.webm", "video/video-part2.webm"], segments.Select(segment => segment.Relative()));
        foreach (var segment in segments)
        {
            // toPassVideoReview reads one frame in every 40 ms of a recording. Passes unread on a machine with no ffprobe.
            if (VideoTools.Supported)
            {
                var times = FrameTimes(segment.Absolute());
                Assert.True(times.Count > 1, segment.Relative());
                Assert.Equal(Enumerable.Range(0, times.Count).Select(frame => frame * 40L), times);
            }

            var frame = await LastFrameAsync(viewer, await File.ReadAllBytesAsync(segment.Absolute()));
            Assert.True(frame.Width == viewport.Width && frame.Height == viewport.Height, segment.Relative());
            Assert.True(frame.Padded < 0.01, segment.Relative() + " padded");
            Assert.True(frame.Inked > 0.0005, segment.Relative() + " inked");
        }
    }

    [Fact]
    public async Task Partial_Rejects_a_video_that_cannot_start_and_leaves_the_session_working()
    {
        using var site = await FixtureApp.StartAsync();
        using var dir = new TempDirectory();
        await using var session = await StartWithArtifactsAsync(site.Url, dir.Path);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        // Upstream spies on page.screencast.start to reject it with "screencast unavailable". The port cannot mock Playwright, so the start fails
        // for real: a screencast the test already runs on the page refuses a second one, and the failure reads Playwright's own message.
        await page.Screencast.StartAsync(new ScreencastStartOptions { Path = Path.Combine(dir.Path, "held.webm") });
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => session.StartVideoAsync(CancellationToken.None));
        }
        finally
        {
            await page.Screencast.StopAsync();
        }

        await session.OpenAsync(site.Url + "form", CancellationToken.None);
        Assert.Equal(site.Url + "form", WebEngineAdapter.SurfaceOf(session)!.Page().Url);
    }

    [Fact]
    public async Task Waits_for_a_navigation_to_attach_video_to_the_first_page()
    {
        using var site = await FixtureApp.StartAsync();
        using var dir = new TempDirectory();
        await using var session = await StartWithArtifactsAsync(site.Url, dir.Path);
        await session.StartVideoAsync(CancellationToken.None);
        // No tab opens before a navigation: the first page attaches its recorder as it opens.
        Assert.Empty(WebEngineAdapter.SurfaceOf(session)!.Context().Pages);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await SettleAsync(WebEngineAdapter.SurfaceOf(session)!.Page());
        var segments = VideoFiles(await session.StopVideoAsync(CancellationToken.None));
        var file = new FileInfo(Path.Combine(dir.Path, "engine", "video", "video.webm"));
        var video = Assert.Single(segments);
        Assert.Equal(file.Length, (await video.Data.ToArrayAsync(CancellationToken.None)).Length);
        Assert.True(file.Length > 0);
    }

    /// <summary>The segments as files: a local recording never links, so a link here is a failure.</summary>
    private static List<VideoFile> VideoFiles(IReadOnlyList<VideoSegment> segments) =>
        [
            .. segments.Select(segment =>
                segment as VideoFile ?? throw new InvalidOperationException("expected a video file, got a link")
            ),
        ];

    // Upstream waits for a painted frame its spy on page.screencast.start saw. The port cannot spy, and the recorder exposes no frame signal, so
    // the wait is on what the page shows: it has loaded and has produced two animation frames, and a screenshot forces the repaint that makes
    // the screencast deliver a frame. The recorder itself then waits for that first frame (bounded by VideoRecorder.FirstFrameWait) before it ends the segment.
    private static async Task SettleAsync(IPage page)
    {
        await page.WaitForLoadStateAsync(LoadState.Load);
        await page.EvaluateAsync(
            "() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))"
        );
        await page.ScreenshotAsync();
    }

    private static async Task AssertSegmentAtViewportAsync(
        IPage viewer,
        string dir,
        VideoFile segment,
        int width,
        int height
    )
    {
        var absolute = segment.Absolute();
        Assert.True(File.Exists(absolute), segment.Relative());
        Assert.True(new FileInfo(absolute).Length > 0);
        var bytes = await File.ReadAllBytesAsync(absolute);
        // Every WebM file opens with the EBML magic.
        Assert.Equal("1a45dfa3", Convert.ToHexStringLower(bytes.AsSpan(0, 4)));
        Assert.True(
            DateTimeOffset.TryParse(
                segment.StartedAt,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out _
            )
        );
        // Every segment shows the page at the attempt's viewport size: no grey padding from a screencast another client sized smaller,
        // and some ink, so the page painted into it.
        var frame = await LastFrameAsync(viewer, bytes);
        Assert.True(frame.Width == width && frame.Height == height, segment.Relative());
        Assert.True(frame.Padded < 0.01, segment.Relative() + " padded");
        Assert.True(frame.Inked > 0.0005, segment.Relative() + " inked");
    }

    private sealed record Frame(int Width, int Height, double Padded, double Inked);

    /// <summary>Decodes a recording inside the page and reads its last frame: its size, how much of it is the grey a screencast pads a smaller frame with, and how much is content.</summary>
    private static async Task<Frame> LastFrameAsync(IPage page, byte[] webm)
    {
        var result = await page.EvaluateAsync<System.Text.Json.JsonElement>(
            """
            async (encoded) => {
              const bytes = Uint8Array.from(atob(encoded), (c) => c.charCodeAt(0));
              const video = document.createElement('video');
              video.muted = true;
              video.src = URL.createObjectURL(new Blob([bytes], { type: 'video/webm' }));
              await new Promise((resolve, reject) => {
                video.addEventListener('loadedmetadata', () => resolve(), { once: true });
                video.addEventListener('error', () => reject(new Error('the recording did not decode')), { once: true });
              });
              await video.play();
              await new Promise((resolve) => {
                video.addEventListener('ended', () => resolve(), { once: true });
                setTimeout(resolve, 5000);
              });
              const canvas = document.createElement('canvas');
              canvas.width = video.videoWidth;
              canvas.height = video.videoHeight;
              const context = canvas.getContext('2d');
              context.drawImage(video, 0, 0);
              const { data } = context.getImageData(0, 0, canvas.width, canvas.height);
              let padded = 0;
              let inked = 0;
              for (let i = 0; i < data.length; i += 4) {
                const r = data[i];
                const g = data[i + 1];
                const b = data[i + 2];
                if (r === g && g === b && r > 120 && r < 136) padded += 1;
                else if (r < 200 || g < 200 || b < 200) inked += 1;
              }
              const total = data.length / 4;
              return { width: canvas.width, height: canvas.height, padded: padded / total, inked: inked / total };
            }
            """,
            Convert.ToBase64String(webm)
        );
        return new Frame(
            result.GetProperty("width").GetInt32(),
            result.GetProperty("height").GetInt32(),
            result.GetProperty("padded").GetDouble(),
            result.GetProperty("inked").GetDouble()
        );
    }

    private static Task<IEngineSession> StartWithArtifactsAsync(string url, string artifactsDir) =>
        StartWithArtifactsAsync(new WebEngineAdapter(new WebEngineOptions { Headless = true }), url, artifactsDir);

    private static Task<IEngineSession> StartWithArtifactsAsync(
        WebEngineAdapter engine,
        string url,
        string artifactsDir
    ) =>
        engine.StartAsync(
            new EngineStartOptions
            {
                BaseUrl = url,
                ActionTimeout = TimeSpan.FromSeconds(10),
                ArtifactsDir = artifactsDir,
            },
            CancellationToken.None
        );

    private static List<long> FrameTimes(string file) =>
        [
            .. Encoding
                .UTF8.GetString(
                    VideoTools.Run(
                        VideoTools.Ffprobe,
                        ["-v", "error", "-show_entries", "packet=pts_time", "-of", "csv=p=0", file]
                    )
                )
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => (long)Math.Round(double.Parse(line.TrimEnd(','), CultureInfo.InvariantCulture) * 1000)),
        ];

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("e2e-lifecycle-").FullName;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // A recording the browser still flushes (Windows) must not hide the test's own result.
            }
        }
    }

    /// <summary>Starts an attempt on <paramref name="engine"/> and opens the home page.</summary>
    private static async Task<IEngineSession> OpenAttemptAsync(WebEngineAdapter engine, string url)
    {
        var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = url, ActionTimeout = TimeSpan.FromSeconds(10) },
            CancellationToken.None
        );
        await session.OpenAsync(url, CancellationToken.None);
        return session;
    }

    /// <summary>Starts an attempt on <paramref name="engine"/> whose app log and error events the test reads, and opens the home page.</summary>
    private static async Task<IEngineSession> OpenAttemptWithSinksAsync(
        WebEngineAdapter engine,
        string url,
        ConcurrentQueue<AppLogEntry> logs,
        ConcurrentQueue<Exception> errors
    )
    {
        var session = await engine.StartAsync(
            new EngineStartOptions
            {
                BaseUrl = url,
                ActionTimeout = TimeSpan.FromSeconds(10),
                AppLog = logs.Enqueue,
                OnEvent = engineEvent =>
                {
                    if (engineEvent is EngineEvent.Failure failure)
                    {
                        errors.Enqueue(failure.Cause);
                    }
                },
            },
            CancellationToken.None
        );
        await session.OpenAsync(url, CancellationToken.None);
        return session;
    }

    private static async Task<string?> HeadingAsync(IEngineSession session) =>
        WebSemanticsTests
            .Flatten((await session.ObserveAsync(CancellationToken.None)).Roots)
            .First(node => node.Role == "heading")
            .Name;
}
