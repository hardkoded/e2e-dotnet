// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Bidi.Tests.Read.FakePage;
using BidiRead = E2E.Bidi.Read;

namespace E2E.Bidi.Tests.Read;

/// <summary>Ported from <c>describe('observeTab and frames')</c> in upstream's <c>packages/bidi/tests/unit/read.test.ts</c>.</summary>
public sealed class ObserveTabAndFramesTests
{
    private static Task<EngineSnapshot> ObserveAsync(FakeBrowser browser) =>
        BidiRead.ObserveTabAsync(
            new E2E.Bidi.Tab(browser.Driver, "top"),
            ReadContext(),
            DateTimeOffset.UtcNow.AddSeconds(5)
        );

    [Fact]
    public async Task Leaves_out_a_frame_document_that_turned_off_site_between_the_URL_check_and_the_read()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
                    Ids = ["1", "2"],
                    Frames = ["frame-1"],
                },
                ["frame-1"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "Pay")],
                    Ids = ["3", "4"],
                    Href = "https://elsewhere.example/",
                },
            },
            new Dictionary<string, string> { ["frame-1"] = "http://localhost/pay" }
        );
        var snapshot = await ObserveAsync(browser);
        Assert.False(snapshot.Truncated);
        Assert.Equal("iframe", snapshot.Root.Children?[0].Role);
        // The port's tree gives a node with no children an empty list where upstream's has none.
        Assert.True(snapshot.Root.Children?[0].Children is null or { Count: 0 });
    }

    /// <summary>A page whose frame holds a frame whose read answers <paramref name="fails"/>.</summary>
    private static Task<FakeBrowser> NestedFramePageAsync((string Error, string Message) fails) =>
        StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
                    Ids = ["1", "2"],
                    Frames = ["frame-1"],
                },
                ["frame-1"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
                    Ids = ["3", "4"],
                    Frames = ["frame-2"],
                },
                ["frame-2"] = new()
                {
                    Nodes = [],
                    Ids = [],
                    Fails = fails,
                },
            }
        );

    [Fact]
    public async Task Marks_the_tree_truncated_when_a_nested_frame_closes_under_the_read()
    {
        await using var browser = await NestedFramePageAsync(("no such frame", "Context frame-2 not found"));
        var snapshot = await ObserveAsync(browser);
        Assert.True(snapshot.Truncated);
        Assert.Equal("iframe", snapshot.Root.Children?[0].Children?[0].Children?[0].Role);
    }

    [Fact]
    public async Task Fails_the_read_when_a_nested_frame_answers_another_protocol_error()
    {
        await using var browser = await NestedFramePageAsync(("unknown error", "the script module crashed"));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => ObserveAsync(browser));
        Assert.Contains("the script module crashed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_the_read_when_a_nested_frame_answers_that_the_session_is_gone()
    {
        await using var browser = await NestedFramePageAsync(("unknown error", "Session with given id not found"));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => ObserveAsync(browser));
        Assert.Contains("Session with given id not found", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_siblings_in_document_order()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        Node(0, "list"),
                        Node(1, "listitem", "a"),
                        Node(1, "listitem", "b"),
                        Node(0, "button", "c"),
                    ],
                    Ids = ["1", "2", "3", "4", "5"],
                },
            }
        );
        var snapshot = await ObserveAsync(browser);
        Assert.Equal(["list", "button"], snapshot.Root.Children?.Select(child => child.Role));
        Assert.Equal(["a", "b"], snapshot.Root.Children?[0].Children?.Select(child => child.Name));
    }
}
