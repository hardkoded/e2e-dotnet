// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Bidi.Tests.Read.FakePage;
using BidiRead = E2E.Bidi.Read;

namespace E2E.Bidi.Tests.Read;

/// <summary>Ported from <c>describe('locateInTab')</c> in upstream's <c>packages/bidi/tests/unit/read.test.ts</c>.</summary>
public sealed class LocateInTabTests
{
    private static readonly LocatorExpression Button = new() { Kind = "role", Role = "button" };

    private static LocatorExpression Selector(string value, LocatorExpression? scope = null) =>
        new()
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = value,
            Parent = scope,
        };

    private static LocatorExpression Frame(string value, LocatorExpression source) =>
        new()
        {
            Kind = "custom",
            Type = "frame",
            CustomValue = value,
            Source = source,
        };

    /// <summary>A page with one iframe <c>#f</c>, whose document holds a form with a button and a button outside it.</summary>
    private static Task<FakeBrowser> FramedPageAsync(Action? onCommand = null) =>
        StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
                    Ids = ["1", "2"],
                    Frames = ["frame-1"],
                    Selected = new Dictionary<string, string[]>
                    {
                        ["#f"] = ["2"],
                        ["form"] = [],
                        ["button"] = [],
                    },
                },
                ["frame-1"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        Node(0, "form"),
                        Node(1, "button", "Pay"),
                        Node(0, "button", "Cancel"),
                    ],
                    Ids = ["3", "4", "5", "6"],
                    Selected = new Dictionary<string, string[]>
                    {
                        ["#f"] = [],
                        ["form"] = ["4"],
                        ["button"] = ["5", "6"],
                    },
                },
            },
            onCommand: onCommand
        );

    private static Task<TabLocated> LocateAsync(FakeBrowser browser, LocatorExpression expression) =>
        BidiRead.LocateInTabAsync(
            new E2E.Bidi.Tab(browser.Driver, "top"),
            ReadContext(),
            expression,
            DateTimeOffset.UtcNow.AddSeconds(5)
        );

    [Fact]
    public async Task Answers_a_page_selector_within_a_frame_locator_in_the_frame_document()
    {
        await using var browser = await FramedPageAsync();
        var expression = Selector("button", Frame("#f", Selector("form")));
        var located = await LocateAsync(browser, expression);
        Assert.Equal(["Pay"], located.Nodes.Select(found => found.Name));
    }

    [Fact]
    public async Task Answers_a_query_scoped_to_a_frame_locator_in_the_frame_document()
    {
        await using var browser = await FramedPageAsync();
        var expression = Button with { Parent = Frame("#f", Selector("form")) };
        var located = await LocateAsync(browser, expression);
        Assert.Equal(["Pay"], located.Nodes.Select(found => found.Name));
    }

    [Fact]
    public async Task Matches_labelled_elements_and_skips_a_button_named_by_its_own_text()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        Node(0, "button", "Contacts", text: "Contacts"),
                        Node(0, "tab", "Contacts", labels: ["Contacts"], text: "C"),
                    ],
                    Ids = ["1", "2", "3"],
                },
            }
        );
        var label = new LocatorExpression
        {
            Kind = "label",
            Value = "Contacts",
            Exact = true,
        };
        Assert.Equal(["3"], (await LocateAsync(browser, label)).Nodes.Select(found => found.Ref.Id));
    }

    [Fact]
    public async Task Matches_label_queries_inside_a_frame_using_labels_from_that_frame()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe"))],
                    Ids = ["1", "2"],
                    Frames = ["frame-1"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = ["2"] },
                },
                ["frame-1"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        Node(0, "textbox", "Card number", labels: ["Card number"]),
                        Node(0, "button", "Card number"),
                    ],
                    Ids = ["3", "4", "5"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = [] },
                },
            }
        );
        var label = Frame(
            "#f",
            new LocatorExpression
            {
                Kind = "label",
                Value = "card",
                Exact = false,
            }
        );
        Assert.Equal(["4"], (await LocateAsync(browser, label)).Nodes.Select(found => found.Ref.Id));
    }

    [Fact]
    public async Task Refuses_a_query_chained_from_or_of_locators_in_two_documents()
    {
        await using var browser = await FramedPageAsync();
        var union = new LocatorExpression
        {
            Kind = "union",
            Left = Frame("#f", Selector("form")),
            Right = Selector("form"),
        };
        var expression = Button with { Parent = union };
        var error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, expression));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    [Fact]
    public async Task Refuses_or_of_locators_through_different_frames_before_it_reads_the_page()
    {
        var sent = 0;
        await using var browser = await FramedPageAsync(() => Interlocked.Increment(ref sent));
        var union = new LocatorExpression
        {
            Kind = "union",
            Left = Frame("#f", Selector("div")),
            Right = Frame("#missing", Selector("span")),
        };
        var error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, union));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.False(error.Retryable);
        Assert.Contains("same document", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, sent);
    }

    [Fact]
    public async Task Answers_or_of_locators_through_the_same_frame_with_the_matches_of_both_sides()
    {
        await using var browser = await FramedPageAsync();
        var union = new LocatorExpression
        {
            Kind = "union",
            Left = Frame("#f", Selector("form")),
            Right = Frame("#f", Button),
        };
        var located = await LocateAsync(browser, union);
        Assert.Equal(["form", "Pay", "Cancel"], located.Nodes.Select(found => found.Name ?? found.Role));
    }

    [Fact]
    public async Task Answers_a_filter_of_a_frame_locator_in_the_frame_document()
    {
        await using var browser = await FramedPageAsync();
        var expression = new LocatorExpression
        {
            Kind = "filter",
            Source = Frame("#f", Selector("form")),
            Has = Button,
        };
        var located = await LocateAsync(browser, expression);
        Assert.Equal(["form"], located.Nodes.Select(found => found.Role));
    }

    [Fact]
    public async Task Leaves_a_node_under_aria_hidden_out_of_a_role_query_in_the_page_and_in_a_frame_and_in_no_other_query()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes =
                    [
                        Node(-1, "document"),
                        Node(0, "button", "Copy", ariaHidden: true),
                        Node(0, "button", "Save"),
                        Iframe(Node(0, "iframe")),
                    ],
                    Ids = ["1", "2", "3", "4"],
                    Frames = ["frame-1"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = ["4"], ["button"] = ["2", "3"] },
                },
                ["frame-1"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "Inner", ariaHidden: true)],
                    Ids = ["5", "6"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = [], ["button"] = ["6"] },
                },
            }
        );
        async Task<IEnumerable<string?>> Locate(LocatorExpression expression) =>
            (await LocateAsync(browser, expression)).Nodes.Select(found => found.Name);

        Assert.Equal(["Save"], await Locate(Button));
        Assert.Empty(await Locate(Frame("#f", Button)));
        Assert.Equal(["Copy", "Save"], await Locate(Selector("button")));
        Assert.Equal(["Inner"], await Locate(Frame("#f", Selector("button"))));
    }

    [Fact]
    public async Task Leaves_a_frame_under_aria_hidden_out_of_a_role_query_with_every_frame_inside_it()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Iframe(Node(0, "iframe", ariaHidden: true))],
                    Ids = ["1", "2"],
                    Frames = ["frame-1"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = ["2"], ["button"] = [] },
                },
                ["frame-1"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "Inner"), Iframe(Node(0, "iframe"))],
                    Ids = ["3", "4", "5"],
                    Frames = ["frame-2"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = ["5"], ["button"] = ["4"] },
                },
                ["frame-2"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "Deep")],
                    Ids = ["6", "7"],
                    Selected = new Dictionary<string, string[]> { ["#f"] = [], ["button"] = ["7"] },
                },
            }
        );
        async Task<IEnumerable<string?>> Locate(LocatorExpression expression) =>
            (await LocateAsync(browser, expression)).Nodes.Select(found => found.Name);

        Assert.Empty(await Locate(Button));
        Assert.Empty(await Locate(Frame("#f", Button)));
        Assert.Equal(["Inner"], await Locate(Frame("#f", Selector("button"))));
    }

    [Fact]
    public async Task Refuses_a_custom_locator_of_a_type_it_did_not_make_or_a_selector_that_is_no_string_before_it_reads_the_page()
    {
        var sent = 0;
        await using var browser = await FramedPageAsync(() => Interlocked.Increment(ref sent));
        var webview = new LocatorExpression
        {
            Kind = "custom",
            Type = "webview",
            CustomValue = "main",
        };
        var error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, webview));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains("type \"webview\"", error.Message, StringComparison.Ordinal);
        var objectSelector = new LocatorExpression
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = new CustomLocatorValue(JsonNode.Parse("""{"css":"form"}""")),
        };
        error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, objectSelector));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        var frameWithNothingInside = new LocatorExpression
        {
            Kind = "custom",
            Type = "frame",
            CustomValue = "#f",
        };
        error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, frameWithNothingInside));
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Equal(0, sent);
    }

    [Fact]
    public async Task Reads_again_when_a_truncated_read_found_no_match()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document")],
                    Ids = ["1"],
                    Truncated = true,
                    Selected = new Dictionary<string, string[]> { ["#late"] = [] },
                },
            }
        );
        var error = await Assert.ThrowsAsync<EngineException>(() => LocateAsync(browser, Selector("#late")));
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
    }

    [Fact]
    public async Task Answers_with_the_matches_a_truncated_read_found()
    {
        await using var browser = await StartAsync(
            new Dictionary<string, FakeDocument>
            {
                ["top"] = new()
                {
                    Nodes = [Node(-1, "document"), Node(0, "button", "Go")],
                    Ids = ["1", "2"],
                    Truncated = true,
                },
            }
        );
        var located = await LocateAsync(browser, Button);
        Assert.Equal(["Go"], located.Nodes.Select(found => found.Name));
        Assert.True(located.Screen.Truncated);
    }
}
