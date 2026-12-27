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

    /// <summary>Upstream's <c>firstLeafText</c>: the text of the first leaf under a node that has some, depth first. <paramref name="exceptId"/> is the id of a node to skip.</summary>
    public static string? FirstLeafText(
        SemanticNode node,
        Redactor redactor,
        bool skipButtons = false,
        string? exceptId = null
    ) => FirstLeaf(node, redactor, skipButtons, exceptId) is { } leaf ? LeafText(leaf, redactor) : null;

    /// <summary>Upstream's <c>sectionHeading</c>: the text of the first heading of a section, looked for through unnamed wrappers.</summary>
    public static string? SectionHeading(SemanticNode node, Redactor redactor, string? exceptId = null)
    {
        foreach (var child in node.Children ?? [])
        {
            if (child.States?.Hidden == true)
            {
                continue;
            }

            if (child.Role == "heading")
            {
                if (exceptId is not null && Contains(child, exceptId))
                {
                    continue;
                }

                return OwnLabel(child, redactor) ?? FirstLeafText(child, redactor);
            }

            if (
                child.Role is null or "" or "generic" or "other"
                && SectionHeading(child, redactor, exceptId) is { Length: > 0 } heading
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
    public static string? RowTitle(SemanticNode row, Redactor redactor, string? exceptId = null)
    {
        var heading = row.Role == "article" ? SectionHeading(row, redactor, exceptId) : null;
        return heading ?? FirstLeafText(row, redactor, skipButtons: true, exceptId);
    }

    /// <summary>Upstream's <c>rowLabel</c>: the groups, the buttons that identify a row, its title and its own name, as one key.</summary>
    public static string? RowLabel(
        SemanticNode row,
        string? exceptId,
        string? leaf,
        Redactor redactor,
        IReadOnlyList<string>? groups = null
    )
    {
        var grouped = groups ?? [];
        var name = grouped.Count > 0 || string.IsNullOrEmpty(leaf) ? OwnLabel(row, redactor) : null;
        var buttons = IdentifyingButtons(
            RowButtons(row, redactor, exceptId),
            !string.IsNullOrEmpty(leaf ?? OwnLabel(row, redactor))
        );
        List<string> labels = [.. grouped, .. IdentifiedByTitle(row, buttons, redactor, exceptId) ? [] : buttons];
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

    /// <summary>Upstream's <c>resultScopeLabel</c>: the label a container shows after the action, so a reused row does not match.</summary>
    public static string? ResultScopeLabel(SemanticNode parent, string? resultId = null, Redactor? redactor = null)
    {
        var read = redactor ?? Redactor.None;
        if (IsRecord(parent.Role))
        {
            return RowLabel(parent, resultId, RowTitle(parent, read, resultId), read);
        }

        return OwnLabel(parent, read) is { } label ? TextRules.Collapse(label) : null;
    }

    /// <summary>Upstream's <c>priorScopeLabel</c>: the label a container showed before the action, when the action changed it.</summary>
    public static string? PriorScopeLabel(SemanticNode parent, Redactor? redactor = null)
    {
        var read = redactor ?? Redactor.None;
        return ResultScopeLabel(parent, FirstLeaf(parent, read, skipButtons: true, null)?.Ref.Id, read);
    }

    /// <summary>
    /// Upstream's <c>scopeBeforeTap</c>: the label a row showed before a tap changed it, or null when the tap changed the row in a way a
    /// replayed check cannot bind to. Only a known tap in a known row, whose other buttons and title stayed the same, has a prior label.
    /// </summary>
    public static string? ScopeBeforeTap(
        SemanticNode before,
        SemanticNode after,
        string tappedId,
        string? priorResultId,
        string resultId,
        Redactor? redactor = null
    )
    {
        var read = redactor ?? Redactor.None;
        if (before.Role != after.Role || !IsRecord(before.Role))
        {
            return null;
        }

        var prior = RowButtons(before, read, priorResultId);
        var index = prior.FindIndex(button => button.Id == tappedId);
        if (index < 0)
        {
            return null;
        }

        var next = RowButtons(after, read, resultId);
        if (next.Count == prior.Count)
        {
            next.RemoveAt(index);
        }

        prior.RemoveAt(index);
        var leaf = RowTitle(after, read, resultId);
        var kept = IdentifyingButtons(prior, !string.IsNullOrEmpty(leaf ?? OwnLabel(before, read)));
        var shown = IdentifyingButtons(next, !string.IsNullOrEmpty(leaf ?? OwnLabel(after, read)));
        var titled =
            IdentifiedByTitle(before, kept, read, priorResultId) && IdentifiedByTitle(after, shown, read, resultId);
        if (!titled && (kept.Count != shown.Count || kept.Where((label, i) => label != shown[i]).Any()))
        {
            return null;
        }

        if (
            string.IsNullOrEmpty(leaf)
            && (OwnLabel(before, read) != OwnLabel(after, read) || (kept.Count == 0 && OwnLabel(after, read) is null))
        )
        {
            return null;
        }

        if (RowTitle(before, read, priorResultId) != leaf)
        {
            if (
                priorResultId is not null
                || RowTitle(before, read, FirstLeaf(before, read, skipButtons: true, null)?.Ref.Id) != leaf
            )
            {
                return null;
            }
        }

        return RowLabel(before, priorResultId, leaf, read);
    }

    /// <summary>Upstream's <c>ownLabel</c>: a node's name, or its text, when it has one.</summary>
    public static string? OwnLabel(SemanticNode node, Redactor redactor)
    {
        var label = (Read(node.Name ?? node.Text, redactor) ?? "").Trim();
        return label.Length == 0 ? null : label;
    }

    private sealed record RowButton(string Id, string Label);

    private static List<string> IdentifyingButtons(IReadOnlyList<RowButton> buttons, bool titled) =>
        [
            .. buttons
                .Select(button => button.Label)
                .Where(label => label.Any(char.IsLetterOrDigit) && !(titled && Counter.IsMatch(label))),
        ];

    private static bool IdentifiedByTitle(
        SemanticNode row,
        IReadOnlyList<string> buttons,
        Redactor redactor,
        string? exceptId
    ) =>
        buttons.Count > MaxRowButtons || (row.Role == "article" && SectionHeading(row, redactor, exceptId) is not null);

    private static List<RowButton> RowButtons(SemanticNode row, Redactor redactor, string? exceptId)
    {
        var buttons = new List<RowButton>();
        void Visit(SemanticNode node)
        {
            if (node.States?.Hidden == true || node.Ref.Id == exceptId)
            {
                return;
            }

            if (node.Role == "button")
            {
                if ((OwnLabel(node, redactor) ?? FirstLeafText(node, redactor)) is { Length: > 0 } label)
                {
                    buttons.Add(new RowButton(node.Ref.Id, label));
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

    private static SemanticNode? FirstLeaf(SemanticNode node, Redactor redactor, bool skipButtons, string? exceptId)
    {
        foreach (var child in node.Children ?? [])
        {
            if (child.States?.Hidden == true || child.Ref.Id == exceptId || (skipButtons && child.Role == "button"))
            {
                continue;
            }

            if (child.Children is null or { Count: 0 } && LeafText(child, redactor).Length > 0)
            {
                return child;
            }

            if (FirstLeaf(child, redactor, skipButtons, exceptId) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    private static string LeafText(SemanticNode leaf, Redactor redactor) =>
        (Read(leaf.Text ?? leaf.Name, redactor) ?? "").Trim();

    private static bool Contains(SemanticNode node, string id) =>
        node.Ref.Id == id || (node.Children?.Any(child => Contains(child, id)) ?? false);

    // Upstream redacts each node field once, when it builds the observation; the port keeps raw nodes, so the text is redacted here.
    private static string? Read(string? text, Redactor redactor) =>
        E2E.Agent.RedactField(text, ObservationLimits.Text, redactor);
}
