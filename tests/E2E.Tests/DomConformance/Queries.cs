// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.DomConformance;

/// <summary>One locator query: the call as a test writes it, and the expression the engine resolves (upstream's <c>Query</c>).</summary>
/// <param name="Call">Locator call as written in a test, used to identify the query in expected files.</param>
/// <param name="Expression">The expression the engine resolves.</param>
public sealed record Query(string Call, LocatorExpression Expression);

/// <summary>
/// Builds the locator queries for a fixture page from the reference intake's read (upstream's <c>queries.ts</c>). Generates exact,
/// substring, and regex label queries from every node name and label, plus role, text, and placeholder queries. Running the same queries
/// on every intake catches engines that read the page the same way as the reference but resolve a query differently.
/// </summary>
public static class Queries
{
    /// <summary>Roles accepted by <c>getByRole</c>, excluding tree-only roles like <c>iframe</c> and <c>presentation</c> that typed tests can't query.</summary>
    private static readonly HashSet<string> Roles =
    [
        "button",
        "link",
        "textbox",
        "searchbox",
        "combobox",
        "listbox",
        "option",
        "checkbox",
        "radio",
        "radiogroup",
        "switch",
        "slider",
        "spinbutton",
        "progressbar",
        "meter",
        "image",
        "heading",
        "tab",
        "tablist",
        "tabpanel",
        "menu",
        "menubar",
        "menuitem",
        "menuitemcheckbox",
        "menuitemradio",
        "toolbar",
        "tooltip",
        "tree",
        "treeitem",
        "list",
        "listitem",
        "table",
        "grid",
        "row",
        "rowgroup",
        "rowheader",
        "cell",
        "gridcell",
        "columnheader",
        "separator",
        "group",
        "article",
        "figure",
        "form",
        "status",
        "alert",
        "dialog",
        "alertdialog",
        "main",
        "navigation",
        "banner",
        "contentinfo",
        "complementary",
        "region",
    ];

    private static string? StringOf(JsonNode? node) =>
        node is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Builds locator queries from a page read plus extra <paramref name="labels"/> for content the reference read skips, such as canvas fallback content.</summary>
    public static List<Query> QueriesOf(Semantics semantics, IReadOnlyList<string> labels)
    {
        var order = new List<string>();
        var queries = new Dictionary<string, LocatorExpression>(StringComparer.Ordinal);

        // A Map keeps the place of a key it sets again.
        void Set(string call, LocatorExpression expression)
        {
            if (!queries.ContainsKey(call))
            {
                order.Add(call);
            }

            queries[call] = expression;
        }

        void AddLabel(string label)
        {
            var word = label
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Aggregate((longest, each) => each.Length > longest.Length ? each : longest)
                .ToLowerInvariant();
            var source = Regex.Replace(label, @"[.*+?^${}()|[\]\\]", @"\$&");
            var pattern = new Regex(source, RegexOptions.None, TimeSpan.FromSeconds(5));
            Set(
                $"getByLabel({Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(label))})",
                LocatorExpression.For("label", label, new TextMatchOptions(), "label")
            );
            Set(
                $"getByLabel({Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(word))}, {{ exact: false }})",
                LocatorExpression.For("label", word, new TextMatchOptions { Exact = false }, "label")
            );
            Set(
                $"getByLabel(/{source}/)",
                LocatorExpression.For("label", TextMatch.FromRegex(pattern), new TextMatchOptions(), "label")
            );
        }

        foreach (var node in semantics.Tree)
        {
            var role = StringOf(node["role"]);
            var name = StringOf(node["name"]);
            var text = StringOf(node["text"]);
            if (name is not null && name.Trim() != "")
            {
                AddLabel(name);
                if (role is not null && Roles.Contains(role))
                {
                    Set(
                        $"getByRole({Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(role))}, {{ name: {Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(name))} }})",
                        LocatorExpression.ForRole(role, name, new RoleOptions())
                    );
                }
            }

            if (text is not null && text.Trim() != "")
            {
                Set(
                    $"getByText({Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(text))})",
                    LocatorExpression.For("text", text, new TextMatchOptions(), "text")
                );
            }

            if (node["attributes"] is JsonObject attributes && StringOf(attributes["placeholder"]) is { } placeholder)
            {
                Set(
                    $"getByPlaceholder({Normalize.Stringify(System.Text.Json.Nodes.JsonValue.Create(placeholder))})",
                    LocatorExpression.For("placeholder", placeholder, new TextMatchOptions(), "placeholder")
                );
            }
        }

        // Label queries match reader labels, which can differ from a node's name, such as an `aria-label` overriding a `<label>`.
        foreach (var node in semantics.Documents.SelectMany(nodes => nodes))
        {
            if (node["labels"] is not JsonArray found)
            {
                continue;
            }

            foreach (var label in found.Select(StringOf))
            {
                if (label is not null && label.Trim() != "")
                {
                    AddLabel(label);
                }
            }
        }

        foreach (var label in labels.Where(label => label.Trim() != ""))
        {
            AddLabel(label);
        }

        return [.. order.Select(call => new Query(call, queries[call]))];
    }
}
