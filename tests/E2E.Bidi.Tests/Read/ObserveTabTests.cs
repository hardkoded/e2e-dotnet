// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Bidi.Tests.Read.FakePage;
using BidiRead = E2E.Bidi.Read;

namespace E2E.Bidi.Tests.Read;

/// <summary>Ported from <c>describe('observeTab')</c> in upstream's <c>packages/bidi/tests/unit/read.test.ts</c>.</summary>
public sealed class ObserveTabTests
{
    [Fact]
    public async Task Marks_the_tree_truncated_when_a_frame_closes_before_the_read_asks_for_its_URL()
    {
        // A page with one iframe, whose browsing context is gone by the time the read asks where it is.
        var document = new FakeDocument
        {
            Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
            Ids = ["1", "2"],
            Frames = ["frame-1"],
        };
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument> { ["top"] = document },
            tree: _ => FakeAnswer.Error("no such frame", "Context frame-1 not found")
        );
        var tab = new E2E.Bidi.Tab(browser.Driver, "top");
        long next = 1;
        var context = new ReadContext("data-testid", "http://localhost", false, count =>
        {
            var first = next;
            next += count;
            return first;
        });
        var snapshot = await BidiRead.ObserveTabAsync(tab, context, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.True(snapshot.Truncated);
        Assert.Equal("iframe", snapshot.Root.Children?[0].Role);
    }
}
