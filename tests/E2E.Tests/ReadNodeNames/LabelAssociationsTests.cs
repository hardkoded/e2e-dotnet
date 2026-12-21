// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ReadNodeNames;

[Collection(BrowserCollection.Name)]
public sealed class LabelAssociationsTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_every_label_once_per_read_never_each_controls_labels_which_Chromium_finds_by_walking_the_whole_document()
    {
        var rows = string.Concat(
            Enumerable
                .Range(0, 300)
                .Select(index =>
                    $"<p><input type=\"checkbox\" aria-label=\"Select {index}\"><button>Details</button></p>"
                )
        );
        await chromium.Page.SetContentAsync(
            $$"""
            <label>Filter <input data-testid="filter"></label>
            <labelled-field id="host"></labelled-field>
            {{rows}}
            <script>
              document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<label for="code">Code</label><input id="code" data-testid="code">';
            </script>
            """
        );
        await chromium.Page.EvaluateAsync(
            """
            () => {
              const counter = { reads: 0 };
              globalThis.counter = counter;
              for (const type of [HTMLInputElement, HTMLButtonElement]) {
                const property = Object.getOwnPropertyDescriptor(type.prototype, 'labels');
                Object.defineProperty(type.prototype, 'labels', {
                  configurable: true,
                  get() {
                    counter.reads += 1;
                    return property.get.call(this);
                  },
                });
              }
            }
            """
        );
        async Task<JsonElement> ReadAsync(object filter) =>
            await chromium
                .Page.Locator("html")
                .EvaluateAsync<JsonElement>(
                    ReadSemantics.Function,
                    new
                    {
                        testIdAttribute = "data-testid",
                        secureFieldSelector = E2E.Engine.ReadNode.SecureFieldSelector,
                        mode = new
                        {
                            kind = "all",
                            maxNodes = 10_000,
                            idSeed = 1,
                            filter,
                        },
                    }
                );
        static string? StringOf(JsonElement node, string name) =>
            node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        var labelled = (await ReadAsync(new { kind = "label" }))
            .GetProperty("nodes")
            .EnumerateArray()
            .Where(node => StringOf(node, "testId") is not null)
            .Select(node => (StringOf(node, "testId")!, StringOf(node, "name")))
            .ToList();
        Assert.Equal(new[] { ("filter", (string?)"Filter"), ("code", (string?)"Code") }, labelled);
        var checkboxes = (await ReadAsync(new { kind = "role", role = "checkbox" }))
            .GetProperty("nodes")
            .EnumerateArray()
            .Count(node => StringOf(node, "role") == "checkbox");
        Assert.Equal(300, checkboxes);
        Assert.Equal(0, await chromium.Page.EvaluateAsync<int>("() => globalThis.counter.reads"));
    }

    [Fact]
    public async Task Reads_labels_on_a_page_that_replaced_the_global_Document_as_MooTools_does()
    {
        await chromium.Page.SetContentAsync(
            """
            <label>Name <input data-testid="name"></label>
            <label for="email">Email</label><input id="email" data-testid="email">
            <script>window.Document = function Document() {};</script>
            """
        );
        async Task<JsonElement> ReadAsync(object filter) =>
            await chromium
                .Page.Locator("html")
                .EvaluateAsync<JsonElement>(
                    ReadSemantics.Function,
                    new
                    {
                        testIdAttribute = "data-testid",
                        secureFieldSelector = E2E.Engine.ReadNode.SecureFieldSelector,
                        mode = new
                        {
                            kind = "all",
                            maxNodes = 1_000,
                            idSeed = 1,
                            filter,
                        },
                    }
                );
        static string? StringOf(JsonElement node, string name) =>
            node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        var labelled = (await ReadAsync(new { kind = "label" }))
            .GetProperty("nodes")
            .EnumerateArray()
            .Where(node => StringOf(node, "testId") is not null)
            .Select(node => (StringOf(node, "testId")!, StringOf(node, "name")))
            .ToList();
        Assert.Equal(new[] { ("name", (string?)"Name"), ("email", (string?)"Email") }, labelled);
    }
}
