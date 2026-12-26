// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.SurfaceOf;

/// <summary>
/// <c>SurfaceOf</c> hands test code the live page and context behind a web session, and nothing for any other engine.
/// Not ported: "refuses the page and the context before an attempt is running". The port has no handle without a
/// session: a session opens its context at start, so only the page refuses, with <c>INVALID_STATE</c> until the first open.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class SurfaceOfTests
{
    [Fact]
    public async Task Declares_support_for_blur_multiTap_and_scrollTo_on_web()
    {
        await using var web = await StartAsync();
        Assert.Contains("blur", web.ActionKinds);
        Assert.Contains("multiTap", web.ActionKinds);
        Assert.Contains("scrollTo", web.ActionKinds);
    }

    [Fact]
    public async Task Returns_a_live_surface_for_a_playwright_handle_and_undefined_for_a_foreign_one()
    {
        await using var web = await StartAsync();
        Assert.NotNull(WebEngineAdapter.SurfaceOf(web));

        await using var other = new ForeignSession();
        Assert.Null(WebEngineAdapter.SurfaceOf(other));
    }

    private sealed class ForeignSession : IEngineSession
    {
        public string Route => "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(
                new Observation
                {
                    Route = "/",
                    Location = "/",
                    Roots = [],
                }
            );

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
