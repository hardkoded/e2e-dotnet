// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationTests;

/// <summary>
/// Lifetimes of the compiled reader and the observation metadata it returns: upstream's <c>packages/web/tests/integration/observation.test.ts</c>
/// (e2e-inc/e2e at <c>819c8e1</c>, #2982). Each test runs a real Chromium behind a <see cref="WebEngineAdapter"/> whose <see cref="DocumentReads"/> stand in for
/// upstream's <c>interceptDocumentReads</c> and <c>readerReleases</c>; <c>observe</c> is <see cref="IEngineSession.ObserveAsync(CancellationToken)"/>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ObservationTests
{
    // Partial: upstream's capture counts the document root as a second node; the port's observation lists the body's content alone.
    [Fact]
    public async Task Partial_Collects_captured_metadata_while_published_element_handles_stay_actionable()
    {
        var reads = new DocumentReads();
        await using var session = await StartAsync(reads);
        await session.OpenAsync("about:blank", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.SetContentAsync("<button onclick=\"this.textContent = 'Clicked'\">Click me</button>");
        var metadata = await PageWorld.EvaluateHandleAsync(page, "() => []");
        reads.Intercept = async (_, read) =>
        {
            var captured = await read();
            await captured.EvaluateAsync(
                "(observation, refs) => { refs.push(new WeakRef(observation.roots), new WeakRef(observation.ids)); }",
                metadata
            );
            return captured;
        };
        Observation? snapshot = null;
        for (var index = 0; index < 3; index++)
        {
            snapshot = await session.ObserveAsync(CancellationToken.None);
            // Upstream counts the document root among its two nodes; the port's observation lists the body's content alone.
            Assert.Single(snapshot.Roots);
        }

        var cdp = await page.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("HeapProfiler.collectGarbage");
        var collected = await metadata.EvaluateAsync<bool[]>("(refs) => refs.map((ref) => ref.deref() === undefined)");
        Assert.Equal(new[] { true, true, true, true, true, true }, collected);
        var button = Assert.Single(snapshot!.Roots, node => node.Role == "button");
        await session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        Assert.Equal("Clicked", await page.GetByRole(AriaRole.Button).InnerTextAsync());
        await metadata.DisposeAsync();
    }

    [Fact]
    public async Task Keeps_the_main_and_child_readers_through_same_document_changes_during_observation()
    {
        var reads = new DocumentReads();
        await using var session = await StartAsync(reads, "https://app.test/");
        await session.OpenAsync("about:blank", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.RouteAsync("https://app.test/**", route =>
        {
            var path = new Uri(route.Request.Url).AbsolutePath;
            var body =
                path == "/"
                    ? "<button>Main button</button><iframe title=\"Controls\" src=\"/child\"></iframe>"
                    : $"<button>{(path == "/child" ? "Child button" : "New child document")}</button>";
            return route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = body });
        });
        await session.OpenAsync("https://app.test/", CancellationToken.None);
        // Upstream's goto waits for the load, which includes the iframe's document.
        await page.WaitForLoadStateAsync(LoadState.Load);
        var childFrame = page.Frames[1];
        string? change = null;
        reads.Intercept = async (frame, read) =>
        {
            if (change is not null)
            {
                var navigated = DocumentReads.NavigatedAsync(frame);
                await frame.EvaluateAsync(
                    "(kind) => { if (kind === 'replaceState') history.replaceState(null, '', '?changed=1'); else location.hash = 'section'; }",
                    change
                );
                await navigated;
            }

            return await read();
        };

        Assert.Contains("Child button", Serialize(await session.ObserveAsync(CancellationToken.None)));
        foreach (var kind in new[] { "replaceState", "hash" })
        {
            change = kind;
            var snapshot = await session.ObserveAsync(CancellationToken.None);
            var tree = Serialize(snapshot);
            Assert.Contains("Main button", tree);
            Assert.Contains("Child button", tree);
            Assert.False(snapshot.Truncated);
        }

        var main = reads.For(page.MainFrame);
        var child = reads.For(childFrame);
        Assert.Single(main);
        Assert.Single(child);
        Assert.Equal(0, main[0].Disposals);
        Assert.Equal(0, child[0].Disposals);

        change = null;
        await childFrame.GotoAsync("https://app.test/new-child");
        Assert.Equal(0, child[0].Disposals);
        var changed = await session.ObserveAsync(CancellationToken.None);
        Assert.Contains("New child document", Serialize(changed));
        Assert.False(changed.Truncated);
        Assert.Single(reads.For(page.MainFrame));
        Assert.Equal(2, reads.For(childFrame).Count);
        Assert.Equal(1, reads.For(childFrame)[0].Disposals);
        Assert.Equal(Stable(changed), Stable(await session.ObserveAsync(CancellationToken.None)));
        Assert.Equal(2, reads.For(childFrame).Count);
    }

    [Fact]
    public async Task Reuses_readers_under_strict_CSP_replaces_them_lazily_after_reload_and_releases_them_on_detach_and_close()
    {
        var reads = new DocumentReads();
        await using var session = await StartAsync(reads, "https://app.test/");
        await session.OpenAsync("about:blank", CancellationToken.None);
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var label = "First document";
        await page.RouteAsync("https://app.test/", route => route.FulfillAsync(
                new RouteFulfillOptions
                {
                    ContentType = "text/html",
                    Headers = new Dictionary<string, string>
                    {
                        ["content-security-policy"] = "default-src 'none'; script-src 'none'",
                    },
                    Body =
                        $"<button>{label}</button><iframe title=\"Controls\" srcdoc=\"<button>Child button</button>\"></iframe>",
                }
            ));
        await session.OpenAsync("https://app.test/", CancellationToken.None);
        // Upstream's goto waits for the load, which includes the iframe's document.
        await page.WaitForLoadStateAsync(LoadState.Load);
        var childFrame = page.Frames[1];

        var first = await session.ObserveAsync(CancellationToken.None);
        Assert.Contains("Child button", Serialize(first));
        Assert.Equal(Stable(first), Stable(await session.ObserveAsync(CancellationToken.None)));
        Assert.Single(reads.For(page.MainFrame));
        Assert.Single(reads.For(childFrame));
        await page.GetByRole(AriaRole.Button, new() { Name = label })
            .EvaluateAsync("(button) => { button.textContent = 'Updated in place'; }");
        Assert.Contains("Updated in place", Serialize(await session.ObserveAsync(CancellationToken.None)));
        Assert.Single(reads.For(page.MainFrame));

        var detached = new TaskCompletionSource<IFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.FrameDetached += (_, frame) => detached.TrySetResult(frame);
        await page.Locator("iframe").EvaluateAsync("(element) => { element.remove(); }");
        await detached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, reads.For(childFrame)[0].Disposals);
        Assert.Equal(0, reads.For(page.MainFrame)[0].Disposals);

        label = "Reloaded document";
        await page.ReloadAsync();
        Assert.Equal(0, reads.For(page.MainFrame)[0].Disposals);
        var reloaded = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal(1, reads.For(page.MainFrame)[0].Disposals);
        Assert.Contains(label, Serialize(reloaded));
        Assert.Equal(Stable(reloaded), Stable(await session.ObserveAsync(CancellationToken.None)));
        Assert.Equal(2, reads.For(page.MainFrame).Count);
        Assert.Equal(0, reads.For(page.MainFrame)[1].Disposals);
        await page.CloseAsync();
        await DocumentReads.UntilAsync(() => reads.For(page.MainFrame)[1].Disposals == 1);
        Assert.Equal(1, reads.For(page.MainFrame)[1].Disposals);
    }

    private static string Serialize(Observation observation) => JsonSerializer.Serialize(observation.Roots);

    /// <summary>Every field of an observation that stays the same between two reads of one unchanged page (upstream compares whole snapshots).</summary>
    private static string Stable(Observation observation) =>
        JsonSerializer.Serialize(
            new
            {
                observation.Roots,
                observation.Truncated,
                observation.Viewport,
                observation.Location,
                observation.Route,
            }
        );

    private static Task<IEngineSession> StartAsync(DocumentReads reads, string? baseUrl = null) =>
        new WebEngineAdapter(headless: true) { CompileReader = reads.Compile, ReadFrame = reads.Read }.StartAsync(
            new EngineStartOptions { BaseUrl = baseUrl, ActionTimeout = TimeSpan.FromSeconds(15) },
            CancellationToken.None
        );
}
