// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Surface;

/// <summary>Ported from <c>describe('BidiSurface history')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>.</summary>
public sealed class BidiSurfaceHistoryTests
{
    private static FakeAnswer Success(string result) =>
        FakeAnswer.Success("{\"type\":\"success\",\"result\":" + result + ",\"realm\":\"r\"}");

    [Fact]
    public async Task Waits_until_the_tab_shows_another_entry_not_for_the_document_it_leaves()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();

        // The page answers `complete` throughout; only the sandbox's mark tells the entry moved, on the third read.
        var states = new Queue<string>(["here", "here", "complete"]);
        fake.Answer("script.callFunction", parameters =>
        {
            var target = parameters.GetProperty("target");
            var sandbox = target.TryGetProperty("sandbox", out var found) ? found.GetString() : null;
            var declaration = parameters.GetProperty("functionDeclaration").GetString() ?? "";
            if (sandbox is null)
            {
                return Success(
                    "{\"type\":\"string\",\"value\":\""
                        + JsonSerializer.Serialize("complete").Replace("\"", "\\\"")
                        + "\"}"
                );
            }

            if (declaration.Contains("popstate", StringComparison.Ordinal))
            {
                return Success("{\"type\":\"undefined\"}");
            }

            lock (states)
            {
                return Success(
                    "{\"type\":\"string\",\"value\":\""
                        + (states.TryDequeue(out var state) ? state : "complete")
                        + "\"}"
                );
            }
        });
        await surface.TraverseAsync(surface.ShownTab()!, -1, Fake.Operation());
        Assert.Empty(states);
        Assert.Single(fake.Calls("browsingContext.traverseHistory"));
    }

    [Fact]
    public async Task Says_there_is_no_page_to_go_back_to()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        fake.Answer("browsingContext.traverseHistory", FakeAnswer.Error("no such history entry"));
        var failure = await Assert.ThrowsAsync<EngineException>(() => surface.BackAsync(Fake.Operation()));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("no page to go back to", failure.Message);
    }

    [Fact]
    public async Task Says_there_is_no_page_to_go_forward_to()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        fake.Answer("browsingContext.traverseHistory", FakeAnswer.Error("no such history entry"));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            surface.TraverseAsync(surface.ShownTab()!, 1, Fake.Operation())
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("no page to go forward to", failure.Message);
    }
}
