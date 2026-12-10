// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

internal static partial class CacheKeys
{
    /// <summary>
    /// Upstream's <c>templateTrace</c> (<c>cache/template.ts</c>): the recording as stored, each template's value replaced by its
    /// placeholder wherever the recorded text spelled it, or <see langword="null"/> when the recording cannot be templated safely: the
    /// text already spelled a placeholder, which could not be told from a written one at replay, or two marked params share a spelling,
    /// so the text cannot say which one it came from. The verdict summary is kept as recorded: it is the model's prose about the recording run, not a replay input or an anchor.
    /// </summary>
    public static CacheEntry? TemplateTrace(CacheEntry trace, IReadOnlyList<ParamTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(trace);
        ArgumentNullException.ThrowIfNull(templates);
        if (!SpellingsDistinct(templates))
        {
            return null;
        }

        var literalPlaceholder = false;
        var templated = Trace.MapTraceText(trace, text =>
        {
            literalPlaceholder |= text.Contains(PlaceholderPrefix, StringComparison.Ordinal);
            return TemplateText(text, templates);
        });
        if (literalPlaceholder || templated is null)
        {
            return null;
        }

        templated.Summary = trace.Summary;
        return templated;
    }

    /// <summary>
    /// Upstream's <c>toolOutputDigest</c>: the digest a recorded <c>callTool</c> keeps of what the tool returned: of the output with each
    /// text that is a whole spelling of a template's value replaced by its placeholder, so a tool that echoes this run's <c>unique()</c>
    /// value returns the recorded output again. A value inside a longer text (<c>order-1234</c>) stays literal, so that output differs on
    /// the next run and replay hands over at the call: a value the agent made of part of it, such as the last four digits, has no slot and
    /// would replay stale. Null when the output already spells a placeholder, which could not be told from a templated value, or two
    /// templates share a spelling.
    /// </summary>
    public static string? ToolOutputDigest(JsonNode? output, IReadOnlyList<ParamTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        if (!SpellingsDistinct(templates))
        {
            return null;
        }

        var slots = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (text, slot, _) in Spellings(templates))
        {
            slots.TryAdd(text, slot);
        }

        if (output is null)
        {
            return Ids.CanonicalDigest(null);
        }

        var templated = Trace.MapJsonText(output, text => text.Contains(PlaceholderPrefix, StringComparison.Ordinal)
                ? null
            : slots.TryGetValue(text, out var slot) ? slot
            : text);
        return templated is null ? null : Ids.CanonicalDigest(templated);
    }

    /// <summary>
    /// Upstream's <c>expandTrace</c> (<c>cache/template.ts</c>): the recording as replayed, placeholders filled from this call's
    /// templates, or <see langword="null"/> when the entry names a parameter this call did not mark.
    /// </summary>
    public static CacheEntry? ExpandTrace(CacheEntry trace, IReadOnlyList<ParamTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(trace);
        ArgumentNullException.ThrowIfNull(templates);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var template in templates)
        {
            values[template.Pointer] = template.Value;
        }

        return Trace.MapTraceText(trace, text => ExpandText(text, values));
    }
}
