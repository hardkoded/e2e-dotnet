// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.DomConformance;

/// <summary>The web engine's intake: Playwright carries the reader into Chromium (upstream's <c>web-intake.ts</c>).</summary>
public sealed class WebIntake : IIntake
{
    public string Name => "web";

    public async Task<IIntakeSession> OpenAsync(string site)
    {
        var session = new WebIntakeSession(site);
        try
        {
            await session.StartAsync();
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    private sealed class WebIntakeSession(string site) : IIntakeSession
    {
        private readonly object _gate = new();
        private List<List<JsonObject>> _documents = [];
        private IEngineSession? _session;

        public async Task StartAsync()
        {
            // The engine opens an attempt with the reader's scripts and nothing else, so timers run as they do on every other intake.
            // The capture below sits at the one place every document's raw answer passes: the call that runs the reader in a frame.
            var engine = new WebEngine(
                new WebEngineOptions
                {
                    Headless = true,
                    Viewport = new WebViewport(IntakeSettings.ViewportWidth, IntakeSettings.ViewportHeight),
                    TestIdAttribute = IntakeSettings.TestIdAttribute,
                }
            )
            {
                ReadFrame = ReadAndCaptureAsync,
            };
            _session = await engine.StartAsync(
                new EngineStartOptions { BaseUrl = site, ActionTimeout = IntakeSettings.ReadTimeout },
                CancellationToken.None
            );
        }

        public async Task<IntakeObservation> ReadAsync(string url)
        {
            await _session!.OpenAsync(url, CancellationToken.None);
            lock (_gate)
            {
                _documents = [];
            }

            var observation = await _session.ObserveAsync(CancellationToken.None);
            List<List<JsonObject>> read;
            lock (_gate)
            {
                read = _documents;
            }

            return new IntakeObservation(
                [.. read.Select(slot => (IReadOnlyList<JsonObject>)[.. slot])],
                [.. observation.Roots.Select(WithoutReferenceTags)]
            );
        }

        // The engine reads the observation through Playwright's JSON, which tags each object with a reference id (`$id`) that comes into a
        // node's attributes and differs on every read (#3440). Nothing of the page says it, so the intake leaves it out.
        private static SemanticNode WithoutReferenceTags(SemanticNode node) =>
            node with
            {
                // A node with none lists an empty record, as it did when the `$id` tag was the one it carried.
                Attributes = (node.Attributes ?? new Dictionary<string, string>())
                    .Where(pair => pair.Key != "$id")
                    .ToDictionary(pair => pair.Key, pair => pair.Value),
                Children = node.Children?.Select(WithoutReferenceTags).ToList(),
            };

        public async Task<IReadOnlyList<IReadOnlyList<SemanticNode>>> LocateAsync(
            string url,
            IReadOnlyList<LocatorExpression> expressions
        )
        {
            await _session!.OpenAsync(url, CancellationToken.None);
            await _session.ObserveAsync(CancellationToken.None);
            var matches = new List<IReadOnlyList<SemanticNode>>();
            foreach (var expression in expressions)
            {
                matches.Add(await _session.LocateAsync(expression, IntakeSettings.ReadTimeout, CancellationToken.None));
            }

            return matches;
        }

        public async ValueTask DisposeAsync()
        {
            if (_session is not null)
            {
                await _session.DisposeAsync();
            }
        }

        private async Task<IJSHandle> ReadAndCaptureAsync(IFrame frame, IJSHandle reader, object arguments)
        {
            // A document's place is taken when its read starts, so the list keeps the order the engine walked in.
            List<JsonObject> slot = [];
            lock (_gate)
            {
                _documents.Add(slot);
            }

            IJSHandle? handle = null;
            try
            {
                handle = await reader.EvaluateHandleAsync(DocumentReader.ReadExpression, arguments);
                // As text: Playwright for .NET tags each object it returns with a reference id (`$id`), which differs on every read.
                var read = await handle.EvaluateAsync<string>("(read) => JSON.stringify({ roots: read.roots })");
                using var document = JsonDocument.Parse(read);
                slot.AddRange(RawNodes(document.RootElement));
            }
            catch
            {
                // A read on a reader the page outlived is made again on a new one (the reader is cached per frame): only the read that answered is a document.
                lock (_gate)
                {
                    _documents.Remove(slot);
                }

                if (handle is not null)
                {
                    await handle.DisposeAsync();
                }

                throw;
            }

            return handle;
        }

        /// <summary>The reader's nested nodes as one flat list in document order, each with its <c>parent</c> index and without the id it stamped.</summary>
        private static List<JsonObject> RawNodes(JsonElement read)
        {
            var nodes = new List<JsonObject>();
            void Walk(JsonElement node, int parent)
            {
                var entry = (JsonObject)JsonNode.Parse(node.GetRawText())!;
                entry.Remove("ref");
                entry.Remove("children");
                entry.Remove("inline");
                entry["parent"] = parent;
                var at = nodes.Count;
                nodes.Add(entry);
                foreach (var key in new[] { "children", "inline" })
                {
                    if (node.TryGetProperty(key, out var inner) && inner.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var child in inner.EnumerateArray())
                        {
                            Walk(child, at);
                        }
                    }
                }
            }

            if (read.TryGetProperty("roots", out var roots))
            {
                foreach (var root in roots.EnumerateArray())
                {
                    Walk(root, -1);
                }
            }

            return nodes;
        }
    }
}
