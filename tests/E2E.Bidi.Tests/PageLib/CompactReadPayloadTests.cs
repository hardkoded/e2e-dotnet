// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Bidi.InPage;
using E2E.Engine;
using WebDriverBiDi;

namespace E2E.Bidi.Tests.PageLib;

/// <summary>
/// Ported from <c>describe('compact read payload')</c> in upstream's <c>packages/bidi/tests/unit/page-lib.test.ts</c>. Upstream runs
/// <c>createPageLibrary</c> in <c>node:vm</c>; here it runs in <see cref="JsPage"/>. The nodes are the port reader's flat shape
/// (<see cref="RawObservedNode"/>), not upstream's nested states.
/// </summary>
public sealed class CompactReadPayloadTests
{
    private static readonly ReadOptions s_options = new()
    {
        TestIdAttribute = "data-testid",
        SecureFieldSelector = ReadNode.SecureFieldSelector,
        Mode = new ReadModeOptions("all", 100, 1),
    };

    private static RawObservedNode Plain(
        int parent,
        string? role,
        string? name,
        string? text,
        double x,
        double y,
        double width,
        double height
    ) =>
        new()
        {
            Parent = parent,
            Role = role,
            Name = name,
            Text = text,
            Rect = new RawRect
            {
                X = x,
                Y = y,
                Width = width,
                Height = height,
            },
        };

    /// <summary>Runs the library's <c>read</c> over <paramref name="nodes"/> and answers the JSON text it sends.</summary>
    private static string WireOf(IReadOnlyList<RawObservedNode> nodes, string[] ids, int frames)
    {
        var frameList = string.Join(",", Enumerable.Repeat("{}", frames));
        using var page = new JsPage();
        page.Run(
            $$"""
            globalThis.document = { documentElement: {}, title: 'Home', baseURI: 'http://app/' };
            globalThis.location = { href: 'http://app/' };
            globalThis.innerWidth = 1280;
            globalThis.innerHeight = 720;
            globalThis.build = ({{InPageLibrary.CreatePageLibrary}});
            globalThis.lib = build({
              readSemantics: () => ({
                nodes: {{JsonSerializer.Serialize(nodes, E2E.Bidi.PageLib.WireOptions)}},
                ids: {{JsonSerializer.Serialize(ids)}},
                truncated: false,
                frames: [{{frameList}}],
              }),
              encodeJsonTransfer: {{Transfer.EncodeJsonTransfer}},
              nodeOp: () => null,
              activeUnder: () => null,
              placeMasks: () => ({ count: 0, boxes: '', placed: true }),
              removeMasks: () => ({ count: 0, boxes: '', placed: true }),
              nextFrame: () => Promise.resolve(),
              closedShadowRootsKey: {{JsonSerializer.Serialize(DocumentScripts.ClosedShadowRootsKey)}},
              registryKey: {{JsonSerializer.Serialize(ReadNode.RegistryKey)}},
            });
            """
        );
        var options = JsonSerializer.Serialize(s_options, E2E.Bidi.PageLib.WireOptions);
        return JsonSerializer.Deserialize<string>(page.Json($"lib.read({options}, [], false)[0]"))!;
    }

    /// <summary>Answers <paramref name="encoded"/> as a read's data, and <paramref name="frames"/> as its iframes' windows.</summary>
    private static async Task<ReadAnswer> ReadThroughAsync(string encoded, params string[] frames)
    {
        var items = new[] { $$"""{"type":"string","value":{{JsonSerializer.Serialize(encoded)}}}""" }.Concat(
            frames.Select(frame => $$$"""{"type":"window","value":{"context":"{{{frame}}}"}}""")
        );
        await using var browser = await FakeBrowser.StartAsync(received =>
        {
            var install =
                !received.Params.TryGetProperty("arguments", out var arguments) || arguments.GetArrayLength() == 0;
            var result = install
                ? """{"type":"object","handle":"lib"}"""
                : $$"""{"type":"array","value":[{{string.Join(",", items)}}]}""";
            return FakeAnswer.Success($$"""{"type":"success","realm":"r","result":{{result}}}""");
        });
        return await E2E.Bidi.PageLib.PageReadAsync(browser.Driver, "top", s_options, [], false);
    }

    private static string Wire(object value) => JsonSerializer.Serialize(value, E2E.Bidi.PageLib.WireOptions);

    [Fact]
    public async Task Round_trips_every_observed_node_field_and_tristate_through_createPageLibrary_read_and_pageRead()
    {
        var parent = Plain(-1, "document", "Home", "Welcome home", 0, 0, 1280, 720);
        var main = Plain(0, "main", null, "Welcome home", 0, 0, 1280, 720);
        var button = Plain(1, "button", "Save", "Save", 10, 10, 60, 24);
        button.Labels = ["Save"];
        var password = new RawObservedNode
        {
            Parent = 0,
            Role = "textbox",
            Name = "Password",
            Labels = ["Password", "Secret"],
            Text = "",
            Value = "",
            Selection = "sel",
            InputPurpose = "password",
            Checked = true,
            CheckedReported = true,
            Mixed = true,
            Disabled = true,
            Selected = true,
            Expanded = true,
            ExpandedAbsent = true,
            Pressed = true,
            Focused = true,
            Hidden = true,
            Secure = true,
            Readonly = true,
            Empty = false,
            Level = 2,
            Attributes = new Dictionary<string, string> { ["type"] = "password" },
            TestId = "pw",
            Placeholder = "Secret",
            DomText = "dom",
            WholeHref = "/login",
            Rect = new RawRect
            {
                X = 10,
                Y = 20,
                Width = 200,
                Height = 30,
            },
            Origin = new RawPoint { X = 12, Y = 22 },
            IsFrame = true,
            FrameIndex = 0,
            FrameSelector = "iframe#auth",
            FrameInset = new RawRect
            {
                X = 1,
                Y = 1,
                Width = 198,
                Height = 28,
            },
            AriaHidden = true,
        };
        RawObservedNode[] nodes = [parent, main, button, password];
        var encoded = WireOf(nodes, ["e1", "e2", "e3", "e4"], 1);
        using var wire = JsonDocument.Parse(encoded);
        var root = wire.RootElement;
        Assert.True(root.TryGetProperty("packed", out var packed));
        Assert.False(root.TryGetProperty("nodes", out _));
        Assert.Equal(1, root.GetProperty("idBase").GetInt32());
        Assert.False(root.TryGetProperty("ids", out _));
        Assert.Equal(1, packed[1].GetProperty("t").GetInt32());
        Assert.Equal(2, packed[2].GetProperty("t").GetInt32());
        Assert.Equal(1, packed[2].GetProperty("la").GetInt32());

        var answer = await ReadThroughAsync(encoded, "child-1");
        Assert.Equal(["child-1"], answer.Frames);
        Assert.Equal(["e1", "e2", "e3", "e4"], answer.Ids);
        Assert.Equal(Wire(nodes), Wire(answer.Nodes));
    }

    [Fact]
    public async Task Falls_back_to_explicit_ids_when_node_ids_are_non_contiguous()
    {
        RawObservedNode[] nodes =
        [
            Plain(-1, "document", "Home", null, 0, 0, 1280, 720),
            Plain(0, "button", "Save", "Save", 10, 10, 60, 24),
        ];
        string[] ids = ["e1", "e7"];
        var encoded = WireOf(nodes, ids, 0);
        using var wire = JsonDocument.Parse(encoded);
        Assert.False(wire.RootElement.TryGetProperty("idBase", out _));
        Assert.Equal(ids, wire.RootElement.GetProperty("ids").EnumerateArray().Select(id => id.GetString()));

        var answer = await ReadThroughAsync(encoded);
        Assert.Equal(ids, answer.Ids);
        Assert.Equal(Wire(nodes), Wire(answer.Nodes));
    }
}
