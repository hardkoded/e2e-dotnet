// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

internal static class SnapshotText
{
    /// <summary>Link target UTF-16 units a line shows; a longer target is cut there and ends with <c>…</c>.</summary>
    private const int MaxHrefLength = 256;

    /// <summary>Appended when the node walk stopped at the observation byte budget (upstream's <c>TRUNCATION_MARKER</c>).</summary>
    internal const string TruncationMarker = "[observation truncated at the resolved observation byte limit]";

    /// <summary>
    /// The screen as the model reads it (upstream's <c>prepareObservation</c> text): one <c>#id role "name"</c> line per node
    /// (<see cref="FailureEvidence.Listing(SessionObservation, Redactor, string?, int)"/>). A link target on <paramref name="appOrigin"/>, the app base URL's, shows as its path.
    /// </summary>
    public static string Render(SessionObservation observation, Redactor redactor, string? appOrigin = null) =>
        Render(observation, redactor, appOrigin, int.MaxValue, out _);

    /// <summary><see cref="Render(SessionObservation, Redactor, string?)"/> within <paramref name="maxBytes"/>. <paramref name="cut"/> says whether the budget cut it.</summary>
    public static string Render(
        SessionObservation observation,
        Redactor redactor,
        string? appOrigin,
        int maxBytes,
        out bool cut
    )
    {
        var (lines, nodes) = FailureEvidence.Listing(observation, redactor, appOrigin, maxBytes);
        cut = lines.Count > nodes && lines[^1] == TruncationMarker;
        return string.Join('\n', lines);
    }

    /// <summary>Levels of indent a <see cref="FormatNode"/> line keeps; deeper nodes line up with the tenth.</summary>
    private const int MaxIndentDepth = 10;

    /// <summary>
    /// One node as <c>#id role "name" text="…" value="…" selection="…" [states]</c>, indented by its depth (upstream's <c>formatNode</c>,
    /// <c>agent/observation.ts</c>). A node with no role reads as <c>text</c>, as in the lines the model reads. Focus is listed.
    /// </summary>
    internal static string FormatNode(SemanticNode node, int depth, Redactor redactor, string? appOrigin) =>
        new string(' ', Math.Min(depth, MaxIndentDepth))
        + "#"
        + node.Ref.Id
        + " "
        + Describe(node, redactor, appOrigin, focus: true);

    /// <summary>
    /// One node as a line names it, after its <c>- </c> and indent: role, name, text, the disambiguators, value, and the states
    /// that hold. Upstream's <c>describeNode</c> (<c>agent/observation.ts</c>). The line is the node as a reader comparing two screens
    /// counts it: ids are minted per observation and focus moves with every action. <paramref name="focus"/> lists focus.
    /// </summary>
    internal static string Describe(SemanticNode node, Redactor redactor, string? appOrigin, bool focus = false)
    {
        var builder = new StringBuilder();
        // The role is page text too (a secret can be used as one), redacted like every other string field of the node.
        builder.Append(node.Role is null ? "text" : AgentObservation.RedactText(node.Role, redactor));
        // A node with no accessible name, such as one listed for its text
        // or its test id, shows the text it owns, so a container does not repeat its children's.
        // A named node shows its text too, when it differs.
        var shown = node.Text;
        var name = TextRules.Collapse(
            string.IsNullOrEmpty(node.Name)
                ? AgentObservation.RedactText(shown ?? "", redactor, ObservationLimits.Text)
                : AgentObservation.RedactText(node.Name!, redactor, ObservationLimits.Name)
        );
        if (name.Length > 0)
        {
            builder.Append(" \"").Append(name).Append('"');
        }

        if (!string.IsNullOrEmpty(node.Name))
        {
            var text = TextRules.Collapse(AgentObservation.RedactText(shown ?? "", redactor, ObservationLimits.Text));
            if (text.Length > 0 && text != name)
            {
                builder.Append(" text=\"").Append(text).Append('"');
            }
        }

        // The disambiguators the model needs when role and name repeat. The tree has already reduced the href to origin and path.
        if (!string.IsNullOrEmpty(node.TestId))
        {
            builder
                .Append(" testid=\"")
                .Append(TextRules.Collapse(AgentObservation.RedactText(node.TestId, redactor)))
                .Append('"');
        }

        if (node.Attributes is not null && node.Attributes.TryGetValue("href", out var href) && href.Length > 0)
        {
            builder.Append(" href=\"").Append(Href(href, redactor, appOrigin)).Append('"');
        }

        if (
            node.Attributes?.GetValueOrDefault("placeholder") is { Length: > 0 } placeholder
            && string.IsNullOrEmpty(node.Name)
        )
        {
            builder
                .Append(" placeholder=\"")
                .Append(TextRules.Collapse(AgentObservation.RedactText(placeholder, redactor)))
                .Append('"');
        }

        // A secure field keeps no value; the line says so, as upstream's does.
        if (node.States?.Secure == true)
        {
            builder.Append(" value=<secure>");
        }
        // A checkbox's or radio's value is an app token its checked state already says more than.
        else if (!string.IsNullOrEmpty(node.Value) && !Roles.IsCheckable(node))
        {
            builder
                .Append(" value=\"")
                .Append(AgentObservation.RedactText(node.Value!, redactor, ObservationLimits.Text))
                .Append('"');
        }

        // What a Shift+Arrow press selected: without it the model extends a selection blind and cannot tell one word
        // from its neighbour. Verbatim (escaped), since a selected space or newline is a selection too.
        if (Selection(node, redactor) is { Length: > 0 } selection)
        {
            builder.Append(" selection=").Append(Quote(selection));
        }

        if (node.InputPurpose is not (null or "" or "none"))
        {
            builder.Append(" purpose=").Append(node.InputPurpose);
        }

        // Without it, the children listed read as the whole list: a reader would rank one screen of rows as all of them.
        if (node.ChildrenOutOfView is > 0)
        {
            builder
                .Append(" (")
                .Append(node.ChildrenOutOfView.Value.ToString(CultureInfo.InvariantCulture))
                .Append(" more out of view)");
        }

        // Every state that holds, in one bracket joined by spaces, in the order of upstream's `states` contract. Focus is left out
        // where the line is compared across screens (`focus: false`), as upstream's `ignoreStates` does.
        if (node.States is { } states)
        {
            var held = new List<string>();
            void State(bool? on, string label)
            {
                if (on is true)
                {
                    held.Add(label);
                }
            }

            State(states.Checked, "checked");
            State(states.Disabled, "disabled");
            State(states.Selected, "selected");
            State(states.Expanded, "expanded");
            State(states.Pressed, "pressed");
            State(focus ? states.Focused : null, "focused");
            State(states.Hidden, "hidden");
            State(states.Secure, "secure");
            State(states.Readonly, "readonly");
            State(states.Empty, "empty");
            if (held.Count > 0)
            {
                builder.Append(" [").Append(string.Join(' ', held)).Append(']');
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// A link target as a line shows it: a path when it is on the app's origin, the one a recorded navigation keeps
    /// (<see cref="CacheRoute.AppNavigation"/>), else the whole URL, since a path on another site would send the model back to the app. Redacted first, then cut at <see cref="MaxHrefLength"/> with a trailing
    /// <c>…</c>, so a cut target never reads as whole and no part of a secret survives the cut.
    /// </summary>
    internal static string Href(string href, Redactor redactor, string? appOrigin)
    {
        var redacted = AgentObservation.RedactText(href, redactor);
        return Bound(CacheRoute.AppNavigation(redacted, appOrigin));
    }

    /// <summary>A link target cut at <see cref="MaxHrefLength"/> with a trailing <c>…</c>, never inside a surrogate pair.</summary>
    internal static string Bound(string shown)
    {
        if (shown.Length <= MaxHrefLength)
        {
            return shown;
        }

        // The cut never splits a surrogate pair.
        var end = char.IsHighSurrogate(shown[MaxHrefLength - 1]) ? MaxHrefLength - 1 : MaxHrefLength;
        return shown[..end] + "…";
    }

    /// <summary>
    /// A string quoted and escaped as upstream's <c>JSON.stringify</c> writes it: lowercase <c>\u</c> escapes, a lone
    /// surrogate escaped rather than rejected, and no escaping of non-ASCII or HTML characters.
    /// </summary>
    internal static string Quote(string text)
    {
        var builder = new StringBuilder(text.Length + 2).Append('"');
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (char.IsHighSurrogate(c) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                builder.Append(c).Append(text[++index]);
                continue;
            }

            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case < ' ' or (>= '\ud800' and <= '\udfff'):
                    builder
                        .Append("\\u")
                        .Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    /// <summary>
    /// The selection a line shows, or null for none. A secure field has none. A selection that may show part of a
    /// secret is dropped, as upstream's <c>selectionMayHoldSecret</c> does, since no whole-value match sees it: the
    /// field's value or text holds a secret, whole or cut short at its end; or one of them was cut at its limit and the
    /// selection lies in neither, so it may come from the cut-off rest, which the runner never sees.
    /// </summary>
    internal static string? Selection(SemanticNode node, Redactor redactor)
    {
        if (string.IsNullOrEmpty(node.Selection) || node.States?.Secure == true)
        {
            return null;
        }

        var fields = new[] { node.Value, node.Text }.OfType<string>().ToList();
        if (
            fields.Any(field =>
                !string.Equals(
                    AgentObservation.RedactText(field, redactor, ObservationLimits.Text),
                    field,
                    StringComparison.Ordinal
                )
            )
        )
        {
            return null;
        }

        if (
            fields.Any(field => field.Length == ObservationLimits.Text)
            && !fields.Any(field => field.Contains(node.Selection!, StringComparison.Ordinal))
        )
        {
            return null;
        }

        return AgentObservation.RedactText(node.Selection!, redactor, ObservationLimits.Text);
    }
}
