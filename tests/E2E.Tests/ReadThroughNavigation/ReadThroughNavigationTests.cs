// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Web;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.ReadThroughNavigation;

/// <summary>
/// A read the page's own navigation cuts off, such as a WebMCP listing right after a tool that answered and then reloaded the page, is
/// read again on the new document instead of failing on the document being torn down (upstream
/// <c>read-through-navigation.test.ts</c>, <c>describe('readThroughNavigation')</c>). The screenshot tests in
/// <c>ScreenshotNavigation</c> cover the retry itself. These cover what a caller can choose, what the read throws, and cancellation. The
/// last covers <c>ThroughNavigation</c>, which shares the rule for a replaced document.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ReadThroughNavigationTests
{
    /// <summary>The race Playwright reports when the document a read runs in is replaced.</summary>
    private const string Race = "page.evaluate: Execution context was destroyed, most likely because of a navigation";

    /// <summary>How long <c>/slow-image</c> takes, which holds back the <c>load</c> of <c>/late-load</c>.</summary>
    private const int SlowImageMs = 300;

    private static OperationBudget Operation(CancellationToken cancellationToken, int timeoutMs = 10_000) =>
        new(TimeSpan.FromMilliseconds(timeoutMs), "read", cancellationToken);

    /// <summary>
    /// <c>/page?name=&lt;name&gt;</c> is titled <c>&lt;name&gt;</c>. <c>/late-load</c> is titled <c>loading</c> until its <c>load</c> event,
    /// which a slow image holds back. <c>/hung-load</c> never fires <c>load</c>: its image never answers. <c>/framed</c> holds a frame.
    /// </summary>
    private static Task<TinySite> StartServerAsync(CancellationToken stop) =>
        TinySite.StartAsync(async context =>
        {
            var path = context.Request.Url!.AbsolutePath;
            if (path == "/slow-image")
            {
                await Task.Delay(SlowImageMs, stop);
                context.Response.StatusCode = 204;
                context.Response.Close();
                return;
            }

            if (path == "/hung-image")
            {
                await Task.Delay(Timeout.Infinite, stop).ContinueWith(_ => { }, TaskScheduler.Default);
                return;
            }

            var html = path switch
            {
                "/late-load" => """
                    <!doctype html><title>loading</title><img src="/slow-image">
                    <script>addEventListener('load', () => { document.title = 'loaded'; });</script>
                    """,
                "/hung-load" => """<!doctype html><title>hung</title><img src="/hung-image">""",
                "/framed" => """<!doctype html><title>framed</title><iframe srcdoc="<p>frame</p>"></iframe>""",
                _ =>
                    $"<!doctype html><title>{HttpUtility.HtmlEncode(HttpUtility.ParseQueryString(context.Request.Url.Query)["name"] ?? "page")}</title>",
            };
            await TinySite.RespondAsync(context, html);
        });

    [Fact]
    public Task Reads_the_new_document_once_it_has_loaded_with_WaitForMainFrameLoad() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var reads = 0;
                var read = CutOffOnce(page, site, "/late-load", new PlaywrightException(Race), () => reads++);
                Assert.Equal(
                    "loaded",
                    await NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(cancellation),
                        cancellation,
                        "read",
                        read,
                        waitForMainFrameLoad: true
                    )
                );
                Assert.Equal(2, reads);
            }
        );

    [Fact]
    public Task Reads_the_new_document_at_once_without_WaitForMainFrameLoad() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var reads = 0;
                var read = CutOffOnce(page, site, "/late-load", new PlaywrightException(Race), () => reads++);
                Assert.Equal(
                    "loading",
                    await NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(cancellation),
                        cancellation,
                        "read",
                        read
                    )
                );
                Assert.Equal(2, reads);
            }
        );

    [Fact]
    public Task Counts_no_frame_inside_the_page_as_a_new_document_with_WaitForMainFrameLoad_read_once() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                await page.GotoAsync(site.Url + "framed");
                var reads = 0;
                await Assert.ThrowsAsync<PlaywrightException>(() =>
                    NavigationReads.ReadThroughNavigationAsync<string>(
                        page,
                        Operation(cancellation),
                        cancellation,
                        "read",
                        async _ =>
                        {
                            reads++;
                            await page.EvaluateAsync("() => { document.querySelector('iframe')?.remove(); }");
                            throw new PlaywrightException(Race);
                        },
                        waitForMainFrameLoad: true
                    )
                );
                Assert.Equal(1, reads);
            }
        );

    [Fact]
    public Task Times_out_when_the_new_document_never_finishes_loading_read_once() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var reads = 0;
                var read = CutOffOnce(page, site, "/hung-load", new PlaywrightException(Race), () => reads++);
                var failure = await Assert.ThrowsAsync<EngineException>(() =>
                    NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(cancellation, 1_000),
                        cancellation,
                        "read",
                        read,
                        waitForMainFrameLoad: true
                    )
                );
                Assert.Equal("OPERATION_TIMEOUT", failure.Code);
                Assert.False(failure.Retryable);
                Assert.Equal("read timed out after 1000ms while the page replaced its document", failure.Message);
                Assert.Equal(1, reads);
            }
        );

    [Fact]
    public Task Reads_again_after_any_failure_while_the_page_replaced_its_document() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var reads = 0;
                var read = CutOffOnce(
                    page,
                    site,
                    "/page?name=second",
                    new PlaywrightException("Protocol error: Cannot find context with specified id"),
                    () => reads++
                );
                Assert.Equal(
                    "second",
                    await NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(cancellation),
                        cancellation,
                        "read",
                        read
                    )
                );
                Assert.Equal(2, reads);
            }
        );

    [Fact]
    public Task Throws_a_classified_failure_as_it_is_even_when_the_page_replaced_its_document_read_once() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var failure = new EngineException(EngineErrorCodes.UnsupportedCapability, Race, retryable: false);
                var reads = 0;
                var read = CutOffOnce(page, site, "/page?name=second", failure, () => reads++);
                var thrown = await Assert.ThrowsAsync<EngineException>(() =>
                    NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(cancellation),
                        cancellation,
                        "read",
                        read
                    )
                );
                Assert.Same(failure, thrown);
                Assert.Equal(1, reads);
            }
        );

    [Fact]
    public Task Reads_no_more_once_the_operation_is_aborted_while_it_waits_for_the_navigation_event() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                using var controller = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                var reads = 0;
                await Assert.ThrowsAsync<PlaywrightException>(() =>
                    NavigationReads.ReadThroughNavigationAsync<string>(
                        page,
                        Operation(controller.Token),
                        controller.Token,
                        "read",
                        budget =>
                        {
                            reads++;
                            // As in the screenshot tests: on a timer, so the event lands while the catch waits for it. Playwright for .NET
                            // cannot emit its events, so a real navigation delivers the event the same way.
                            _ = Task.Run(async () =>
                            {
                                await controller.CancelAsync();
                                await page.GotoAsync(site.Url + "page?name=elsewhere");
                            });
                            throw new PlaywrightException(Race);
                        }
                    )
                );
                Assert.Equal(1, reads);
            }
        );

    [Fact]
    public Task Reads_no_more_once_the_operation_is_aborted_while_the_new_document_loads() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                using var controller = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                var reads = 0;
                await Assert.ThrowsAsync<PlaywrightException>(() =>
                    NavigationReads.ReadThroughNavigationAsync(
                        page,
                        Operation(controller.Token),
                        controller.Token,
                        "read",
                        async _ =>
                        {
                            if (++reads > 1)
                            {
                                return await page.TitleAsync();
                            }

                            await LeaveToAsync(page, site, "/late-load");
                            controller.CancelAfter(SlowImageMs / 3);
                            throw new PlaywrightException(Race);
                        },
                        waitForMainFrameLoad: true
                    )
                );
                Assert.Equal(1, reads);
            }
        );

    [Fact]
    public Task ThroughNavigation_throws_a_classified_failure_without_waiting_for_the_new_document_to_load() =>
        WithPageAsync(
            async (page, site, cancellation) =>
            {
                var failure = new EngineException(EngineErrorCodes.UnsupportedCapability, Race, retryable: false);
                var started = Stopwatch.StartNew();
                var thrown = await Assert.ThrowsAsync<EngineException>(() =>
                    NavigationReads.ThroughNavigationAsync<string>(
                        page,
                        Operation(cancellation, 5_000),
                        cancellation,
                        async () =>
                        {
                            await LeaveToAsync(page, site, "/hung-load");
                            throw failure;
                        }
                    )
                );
                Assert.Same(failure, thrown);
                // A wait for /hung-load to load would last the whole 5s budget.
                Assert.True(started.ElapsedMilliseconds < 2_000);
            }
        );

    /// <summary>Sends the page to <paramref name="pathname"/> from inside it and returns once the new document has committed, before it loads.</summary>
    private static async Task LeaveToAsync(IPage page, TinySite site, string pathname)
    {
        // The wait starts before the page leaves, so a commit that lands first is not missed.
        var committed = page.WaitForURLAsync(
            site.Url.TrimEnd('/') + pathname,
            new PageWaitForURLOptions { WaitUntil = WaitUntilState.Commit }
        );
        await page.EvaluateAsync("target => { location.href = target; }", pathname);
        await committed;
    }

    /// <summary>A read that fails with <paramref name="failure"/> after the page left for <paramref name="pathname"/> the first time, and reads the title after that.</summary>
    private static Func<OperationBudget, Task<string>> CutOffOnce(
        IPage page,
        TinySite site,
        string pathname,
        Exception failure,
        Action counted
    )
    {
        var calls = 0;
        return async _ =>
        {
            counted();
            if (++calls > 1)
            {
                return await page.TitleAsync();
            }

            await LeaveToAsync(page, site, pathname);
            throw failure;
        };
    }

    private static async Task WithPageAsync(Func<IPage, TinySite, CancellationToken, Task> body)
    {
        using var stop = new CancellationTokenSource();
        using var site = await StartServerAsync(stop.Token);
        var projectRoot = Directory.CreateTempSubdirectory("e2e-read-through-navigation-").FullName;
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                        new WebEngineAdapter(
                            new WebEngineOptions { Headless = true, Viewport = new WebViewport(320, 200) }
                        )
                    ),
                    BaseUrl = site.Url,
                    ProjectRoot = projectRoot,
                    TestTitle = "readThroughNavigation",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            );
            await WebEngineTests.RunAsync(session, async () =>
            {
                await session.Screen.NavigateAsync("/page?name=first");
                var page = WebEngineAdapter.SurfaceOf(session.Engine)!.Page();
                await page.GotoAsync(site.Url + "page?name=first");
                await body(page, site, CancellationToken.None);
            });
        }
        finally
        {
            await stop.CancelAsync();
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}
