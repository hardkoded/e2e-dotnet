// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Bidi.Tests.Read;

/// <summary>One document a fake page answers a read of: its nodes, their ids, and what each selector matched. Upstream's <c>FakeDocument</c> in <c>read.test.ts</c>.</summary>
internal sealed record FakeDocument
{
    /// <summary>The document's nodes.</summary>
    public required IReadOnlyList<RawObservedNode> Nodes { get; init; }

    /// <summary>The id of each node.</summary>
    public required IReadOnlyList<string> Ids { get; init; }

    /// <summary>The document's address.</summary>
    public string? Href { get; init; }

    /// <summary>Whether the read stopped at its cap.</summary>
    public bool Truncated { get; init; }

    /// <summary>The ids each selector matched.</summary>
    public IReadOnlyDictionary<string, string[]>? Selected { get; init; }

    /// <summary>The browsing context of each iframe node, by its <c>frame</c> index.</summary>
    public IReadOnlyList<string>? Frames { get; init; }

    /// <summary>A protocol error the read of this document answers instead of its nodes.</summary>
    public (string Error, string Message)? Fails { get; init; }

    /// <summary>The selectors the page cannot query, with the message it answers each with, when a read asks for it.</summary>
    public IReadOnlyDictionary<string, string>? Invalid { get; init; }
}

/// <summary>The helpers at the top of upstream's <c>read.test.ts</c>.</summary>
internal static class FakePage
{
    /// <summary>The iframe fields every iframe node of the tests carries. Upstream's <c>IFRAME</c>.</summary>
    public static RawObservedNode Iframe(RawObservedNode node)
    {
        node.FrameSelector = "#f";
        node.FrameIndex = 0;
        node.FrameInset = new RawRect
        {
            X = 0,
            Y = 0,
            Width = 300,
            Height = 150,
        };
        return node;
    }

    /// <summary>An iframe node at <paramref name="selector"/>, the <paramref name="frame"/>th the read lists, <paramref name="top"/> units down. Upstream's inline <c>frameSelector</c>, <c>frame</c> and <c>frameInset</c> of a <c>node</c>.</summary>
    public static RawObservedNode IframeAt(RawObservedNode node, string selector, int frame, double top = 0)
    {
        node.FrameSelector = selector;
        node.FrameIndex = frame;
        node.FrameInset = new RawRect
        {
            X = 0,
            Y = top,
            Width = 300,
            Height = 150,
        };
        return node;
    }

    /// <summary>A raw node with the defaults the tests leave out. Upstream's <c>node</c>.</summary>
    public static RawObservedNode Node(
        int parent,
        string role,
        string? name = null,
        bool ariaHidden = false,
        List<string>? labels = null,
        string? text = null
    ) =>
        new()
        {
            Parent = parent,
            Role = role,
            Name = name,
            AriaHidden = ariaHidden,
            Labels = labels,
            Text = text,
            Rect = new RawRect
            {
                X = 0,
                Y = 0,
                Width = 800,
                Height = 600,
            },
        };

    /// <summary>A read context that reserves ids from 1. Upstream's <c>readContext</c>.</summary>
    public static ReadContext ReadContext()
    {
        long next = 1;
        return new ReadContext("data-testid", "localhost", false, count =>
        {
            var first = next;
            next += count;
            return first;
        });
    }

    /// <summary>The selectors a <c>read</c> call asked for: its second argument is the JSON of <c>[options, selectors]</c>. Upstream's <c>requested</c>.</summary>
    private static IReadOnlyList<string> Requested(JsonElement parameters)
    {
        if (!parameters.TryGetProperty("arguments", out var arguments))
        {
            return [];
        }

        using var read = JsonDocument.Parse(arguments[1].GetProperty("value").GetString()!);
        return read.RootElement[1].EnumerateArray().Select(each => each.GetString()!).ToList();
    }

    /// <summary>A page whose browsing contexts answer reads with <paramref name="documents"/>, and <c>browsingContext.getTree</c> with <paramref name="urls"/>. Upstream's <c>fakePage</c>.</summary>
    public static Task<FakeBrowser> StartAsync(
        IReadOnlyDictionary<string, FakeDocument> documents,
        IReadOnlyDictionary<string, string>? urls = null,
        Action? onCommand = null,
        Func<string, FakeAnswer?>? tree = null,
        Action<FakeCommand>? onCommandSeen = null
    ) =>
        FakeBrowser.StartAsync(command =>
        {
            onCommand?.Invoke();
            onCommandSeen?.Invoke(command);
            if (command.Method == "script.callFunction")
            {
                // The library's own install, which this fake gives no handle: each read then sends the whole library.
                if (!command.Params.TryGetProperty("arguments", out _))
                {
                    return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"undefined"}}""");
                }

                var document = documents[command.Params.GetProperty("target").GetProperty("context").GetString()!];
                if (document.Fails is { } fails)
                {
                    return FakeAnswer.Error(fails.Error, fails.Message);
                }

                var requested = Requested(command.Params);
                var meta = new
                {
                    nodes = document.Nodes,
                    ids = document.Ids,
                    truncated = document.Truncated,
                    href = document.Href ?? "http://localhost/",
                    title = "",
                    baseURI = "http://localhost/",
                    viewport = new { width = 800, height = 600 },

                    // Only what the read asked for: a selector the engine left out of the request answers nothing.
                    selected = (document.Selected ?? new Dictionary<string, string[]>())
                        .Where(entry => requested.Contains(entry.Key))
                        .ToDictionary(entry => entry.Key, entry => entry.Value),
                    invalid = (document.Invalid ?? new Dictionary<string, string>())
                        .Where(entry => requested.Contains(entry.Key))
                        .ToDictionary(entry => entry.Key, entry => entry.Value),
                };
                var items = new List<object>
                {
                    new { type = "string", value = JsonSerializer.Serialize(meta, E2E.Bidi.PageLib.WireOptions) },
                };
                items.AddRange(
                    (document.Frames ?? []).Select(context => (object)new { type = "window", value = new { context } })
                );
                return FakeAnswer.Success(
                    JsonSerializer.Serialize(
                        new
                        {
                            type = "success",
                            realm = "r",
                            result = new { type = "array", value = items },
                        }
                    )
                );
            }

            var root = command.Params.GetProperty("root").GetString()!;
            if (tree?.Invoke(root) is { } answer)
            {
                return answer;
            }

            return FakeAnswer.Success(
                JsonSerializer.Serialize(
                    new
                    {
                        contexts = new[]
                        {
                            new
                            {
                                context = root,
                                url = urls?.GetValueOrDefault(root) ?? "",
                                children = (object?)null,
                                userContext = "default",
                                clientWindow = "w",
                                originalOpener = (string?)null,
                                parent = (string?)null,
                            },
                        },
                    }
                )
            );
        });
}
