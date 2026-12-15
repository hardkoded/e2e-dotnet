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

    [Fact]
    public async Task Fetches_multiple_sibling_frame_URLs_with_one_maxDepth_1_getTree_call()
    {
        List<string> getTrees = [];
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        IframeAt(Node(0, "iframe"), "#a", 0),
                        IframeAt(Node(0, "iframe"), "#b", 1, 160),
                    ],
                    Ids = ["1", "2", "3"],
                    Frames = ["frame-a", "frame-b"],
                },
                ["frame-a"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "A")],
                    Ids = ["4", "5"],
                    Href = "http://localhost/a",
                },
                ["frame-b"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "B")],
                    Ids = ["6", "7"],
                    Href = "http://localhost/b",
                },
            },
            onCommandSeen: command =>
            {
                if (command.Method == "browsingContext.getTree")
                {
                    lock (getTrees)
                    {
                        getTrees.Add(
                            $"{command.Params.GetProperty("root").GetString()}:{command.Params.GetProperty("maxDepth").GetInt32()}"
                        );
                    }
                }
            },
            tree: _ =>
                FakeAnswer.Success(
                    """
                    {"contexts":[{"context":"top","url":"http://localhost/","children":[
                      {"context":"frame-a","url":"http://localhost/a","children":null,"userContext":"default","clientWindow":"w","originalOpener":null,"parent":"top"},
                      {"context":"frame-b","url":"https://offsite.example/b","children":null,"userContext":"default","clientWindow":"w","originalOpener":null,"parent":"top"}
                    ],"userContext":"default","clientWindow":"w","originalOpener":null,"parent":null}]}
                    """
                )
        );
        var tab = new E2E.Bidi.Tab(browser.Driver, "top");
        var snapshot = await BidiRead.ObserveTabAsync(tab, ReadContext(), DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Equal(["top:1"], getTrees);

        // frame-a was entered, frame-b was skipped as off-site.
        Assert.Equal("A", snapshot.Root.Children?[0].Children?[0].Children?[0].Name);
        Assert.True(snapshot.Root.Children?[1].Children is null or { Count: 0 });
    }
}
