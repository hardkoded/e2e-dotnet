// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Upstream's <c>agent/container-label.ts</c>: what names the row, section or group a control sits in. Upstream reads redacted nodes; the
/// port keeps raw ones, so every text is read through the <see cref="Redactor"/>.
/// </summary>
internal static class ContainerLabel
{
    /// <summary>A row with more buttons than this is named by its title alone.</summary>
    private const int MaxRowButtons = 6;

    /// <summary>A button label that counts something, which changes while the row stays the same row. <c>(?&lt;![A-Za-z0-9_])</c> is JavaScript's <c>\b</c>.</summary>
    private static readonly Regex Counter = new(
        @"(?<![\p{L}\p{N}])[0-9]+(?:[.,][0-9]+)?[KMB](?![\p{L}\p{N}])"
            + @"|[([][+-]?[0-9]+(?:[.,][0-9]+)?[KMB]?[)\]]"
            + @"|^[+-]?[0-9]+(?:[.,][0-9]+)?[KMB]?\+?(?=\z)"
            + @"|^[0-9]+(?:[.,][0-9]+)?[KMB]?\+?\s+\p{L}"
            + @"|(?<![A-Za-z0-9_])(?:likes?|unlike|loves?|hearts?|upvotes?|downvotes?|votes?|stars?|unstar|bookmarks?|saves?|shares?|reposts?|retweets?|comments?|replies|views?|watch(?:ers?)?|follow(?:ers?)?|claps?|react(?:ions?)?|show|hide|load|more|unread|notifications?|items?)\s+[0-9]+(?:[.,][0-9]+)?[KMB]?\+?(?![A-Za-z0-9_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2)
    );

    /// <summary>Upstream's <c>withinParts</c>: the labels a container key holds, the key itself when it is one label.</summary>
    public static IReadOnlyList<string> WithinParts(string within)
    {
        ArgumentNullException.ThrowIfNull(within);
        if (!within.StartsWith('['))
        {
            return [within];
        }

        try
        {
            using var parsed = JsonDocument.Parse(within);
            var root = parsed.RootElement;
            return
                root.ValueKind == JsonValueKind.Array
                && root.GetArrayLength() > 0
                && root.EnumerateArray().All(part => part.ValueKind == JsonValueKind.String)
                ? [.. root.EnumerateArray().Select(part => part.GetString()!)]
                : [within];
        }
        catch (JsonException)
        {
            return [within];
        }
    }

    /// <summary>Upstream's <c>firstLeafText</c>: the text of the first leaf under a node that has some, depth first.</summary>
    public static string? FirstLeafText(
        SemanticNode node,
        Redactor redactor,
        bool skipButtons = false,
        SemanticNode? except = null
    ) => FirstLeaf(node, redactor, skipButtons, except) is { } leaf ? LeafText(leaf, redactor) : null;

    /// <summary>Upstream's <c>sectionHeading</c>: the text of the first heading of a section, looked for through unnamed wrappers.</summary>
    public static string? SectionHeading(SemanticNode node, Redactor redactor, SemanticNode? except = null)
    {
        foreach (var child in node.Children ?? [])
        {
            if (child.States?.Hidden == true)
            {
                continue;
            }

            if (child.Role == "heading")
            {
                if (except is not null && Contains(child, except))
                {
                    continue;
                }

                return OwnLabel(child, redactor) ?? FirstLeafText(child, redactor);
            }

            if (
                child.Role is null or "" or "generic" or "other"
                && SectionHeading(child, redactor, except) is { Length: > 0 } heading
            )
            {
                return heading;
            }
        }

        return null;
    }

    /// <summary>Upstream's <c>enclosingRow</c>: the row, list item or article a node sits in, none past a dialog or alert.</summary>
    public static SemanticNode? EnclosingRow(SemanticNode node, IReadOnlyDictionary<SemanticNode, SemanticNode> parents)
    {
        var current = node;
        while (parents.TryGetValue(current, out var parent))
        {
            if (parent.Role is "dialog" or "alert" or "alertdialog")
            {
                break;
            }

            if (IsRecord(parent.Role))
            {
                return parent;
            }

            current = parent;
        }

        return null;
    }

    /// <summary>Whether a role is one record of a list: a row, a list item or an article.</summary>
    public static bool IsRecord(string? role) => role is "row" or "listitem" or "article";

    /// <summary>Upstream's <c>rowTitle</c>: an article's heading, else the row's first text outside its buttons.</summary>
    public static string? RowTitle(SemanticNode row, Redactor redactor, SemanticNode? except = null)
    {
        var heading = row.Role == "article" ? SectionHeading(row, redactor, except) : null;
        return heading ?? FirstLeafText(row, redactor, skipButtons: true, except);
    }

    /// <summary>Upstream's <c>rowLabel</c>: the groups, the buttons that identify a row, its title and its own name, as one key.</summary>
    public static string? RowLabel(
        SemanticNode row,
        SemanticNode? except,
        string? leaf,
        Redactor redactor,
        IReadOnlyList<string>? groups = null
    )
    {
        var grouped = groups ?? [];
        var name = grouped.Count > 0 || string.IsNullOrEmpty(leaf) ? OwnLabel(row, redactor) : null;
        var buttons = IdentifyingButtons(
            RowButtons(row, redactor, except),
            !string.IsNullOrEmpty(leaf ?? OwnLabel(row, redactor))
        );
        List<string> labels = [.. grouped, .. IdentifiedByTitle(row, buttons, redactor, except) ? [] : buttons];
        foreach (var label in new[] { leaf, name })
        {
            if (!string.IsNullOrEmpty(label))
            {
                labels.Add(label);
            }
        }

        var key =
            labels.Count > 1 ? "[" + string.Join(",", labels.Select(UploadPaths.Quote)) + "]" : labels.FirstOrDefault();
        return string.IsNullOrEmpty(key) ? null : TextRules.Collapse(key);
    }

    /// <summary>Upstream's <c>ownLabel</c>: a node's name, or its text, when it has one.</summary>
    public static string? OwnLabel(SemanticNode node, Redactor redactor)
    {
        var label = (Read(node.Name ?? node.Text, redactor) ?? "").Trim();
        return label.Length == 0 ? null : label;
    }

    private static List<string> IdentifyingButtons(IReadOnlyList<string> buttons, bool titled) =>
        [.. buttons.Where(label => label.Any(char.IsLetterOrDigit) && !(titled && Counter.IsMatch(label)))];

    private static bool IdentifiedByTitle(
        SemanticNode row,
        IReadOnlyList<string> buttons,
        Redactor redactor,
        SemanticNode? except
    ) => buttons.Count > MaxRowButtons || (row.Role == "article" && SectionHeading(row, redactor, except) is not null);

    private static List<string> RowButtons(SemanticNode row, Redactor redactor, SemanticNode? except)
    {
        var buttons = new List<string>();
        void Visit(SemanticNode node)
        {
            if (node.States?.Hidden == true || ReferenceEquals(node, except))
            {
                return;
            }

            if (node.Role == "button")
            {
                if ((OwnLabel(node, redactor) ?? FirstLeafText(node, redactor)) is { Length: > 0 } label)
                {
                    buttons.Add(label);
                }

                return;
            }

            foreach (var child in node.Children ?? [])
            {
                Visit(child);
            }
        }

        Visit(row);
        return buttons;
    }

    private static SemanticNode? FirstLeaf(SemanticNode node, Redactor redactor, bool skipButtons, SemanticNode? except)
    {
        foreach (var child in node.Children ?? [])
        {
            if (
                child.States?.Hidden == true
                || ReferenceEquals(child, except)
                || (skipButtons && child.Role == "button")
            )
            {
                continue;
            }

            if (child.Children is null or { Count: 0 } && LeafText(child, redactor).Length > 0)
            {
                return child;
            }

            if (FirstLeaf(child, redactor, skipButtons, except) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    private static string LeafText(SemanticNode leaf, Redactor redactor) =>
        (Read(leaf.Text ?? leaf.Name, redactor) ?? "").Trim();

    private static bool Contains(SemanticNode node, SemanticNode other) =>
        ReferenceEquals(node, other) || (node.Children?.Any(child => Contains(child, other)) ?? false);

    // Upstream redacts each node field once, when it builds the observation; the port keeps raw nodes, so the text is redacted here.
    private static string? Read(string? text, Redactor redactor) =>
        E2E.Agent.RedactField(text, ObservationLimits.Text, redactor);
}
