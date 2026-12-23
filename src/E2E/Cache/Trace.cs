// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace E2E;

/// <summary>
/// Upstream's <c>TraceKeyContext</c> (<c>cache/trace.ts</c>): every part of a cache key outside the step's own identity, as it was
/// when a step was recorded. An entry stores it as <c>keyedBy</c>: provenance, never read by a replay. When a step's key no longer
/// finds the entry, comparing it with the run's says what changed.
/// </summary>
public sealed record TraceKeyContext(
    string CacheSchema,
    string PolicyVersion,
    string Project,
    string Platform,
    string EngineName,
    string AppIdentity,
    string AgentContextDigest
);

/// <summary>Upstream's <c>cache/trace.ts</c> constants and key context fields that the trace cache identity uses.</summary>
internal static class Trace
{
    /// <summary>Upstream's <c>TRACE_SCHEMA_VERSION</c>.</summary>
    public const string TraceSchemaVersion = "trace-1";

    /// <summary>Upstream's <c>MAX_TRACE_ACTIONS</c>: mirrors the default step action budget; overflow marks the trace truncated.</summary>
    public const int MaxTraceActions = 50;

    /// <summary>Upstream's <c>MAX_TRACE_SUMMARY_CHARS</c>: the longest summary a recorded action keeps.</summary>
    public const int MaxTraceSummaryChars = 300;

    /// <summary>Upstream's <c>MAX_TRACE_ANCHORS</c>: the most anchors one side of the recorded delta holds.</summary>
    public const int MaxTraceAnchors = 8;

    /// <summary>Upstream's <c>MAX_BOUND_GONE_ANCHORS</c>: the gone anchors a recording with a fresh input holds, each both literal and bound.</summary>
    public const int MaxBoundGoneAnchors = MaxTraceAnchors * 2;

    /// <summary>Upstream's <c>TRACE_ANCHOR_STATES</c>: the node states an anchor records, the ones a step sets on a control it leaves on screen.</summary>
    public static readonly IReadOnlyList<string> TraceAnchorStates = ["checked", "expanded", "pressed", "selected"];

    /// <summary>Upstream's <c>MAX_TRACE_END_WAIT_MS</c>: the longest end wait a recording may ask a replay for.</summary>
    public const int MaxTraceEndWaitMs = 120_000;

    /// <summary>Upstream's <c>MAX_TRACE_UPLOAD_PATHS</c>: most files one upload carries; more is a script, not a form.</summary>
    public const int MaxTraceUploadPaths = 16;

    /// <summary>Upstream's <c>MAX_TRACE_POSITION_OF</c>: most twins a positional recording distinguishes between; beyond it a list is data, not a control set.</summary>
    public const int MaxTracePositionOf = 1000;

    /// <summary>
    /// Upstream's <c>MAX_TRACE_INPUT_CHARS</c>: the longest replay input (a typed value, an upload path, a location) a recording may hold.
    /// Inputs are never truncated to fit, since a trimmed URL or half a typed value would replay a different action than the one recorded,
    /// so an oversized input poisons the trace (<see cref="CacheEntry.Truncated"/>) instead of bending the value.
    /// </summary>
    public const int MaxTraceInputChars = 4_096;

    /// <summary>
    /// Upstream's <c>MAX_TRACE_DESCRIPTOR_CHARS</c>: the longest text a descriptor field holds, a target's role, name, test id, container key, text,
    /// placeholder, input purpose, and value, and a recording's provenance (test id, target id, agent name).
    /// </summary>
    public const int MaxTraceDescriptorChars = 300;

    /// <summary>
    /// Bounds a descriptor field to <see cref="MaxTraceDescriptorChars"/>, or passes null through. Upstream's <c>bound</c> in <c>describeTarget</c>'s
    /// <c>field</c>. Redaction does not bound a field, so every place that records one calls this after it redacts.
    /// </summary>
    internal static string? BoundDescriptor(string? text) =>
        text is null ? null : E2E.Internal.TextRules.Bound(text, MaxTraceDescriptorChars);

    internal static bool IsSecretMarker(RecordedAction action) =>
        action.Kind == "fill"
        && action.Value is { } value
        && value.StartsWith("<secret:", StringComparison.Ordinal)
        && value.EndsWith('>');

    /// <summary>Upstream's <c>KEY_CONTEXT_FIELDS</c>, in upstream's order, each with the value it holds.</summary>
    public static readonly IReadOnlyList<(string Field, Func<TraceKeyContext, object> Get)> KeyContextFields =
    [
        ("cacheSchema", key => key.CacheSchema),
        ("policyVersion", key => key.PolicyVersion),
        ("project", key => key.Project),
        ("platform", key => key.Platform),
        ("engineName", key => key.EngineName),
        ("appIdentity", key => key.AppIdentity),
        ("agentContextDigest", key => key.AgentContextDigest),
    ];
}

/// <summary>
/// Upstream's <c>readKeyContext</c>: a stored <c>keyedBy</c>, or null for anything else. A malformed one is dropped, never
/// failing the entry.
/// </summary>
internal sealed class KeyContextConverter : JsonConverter<TraceKeyContext>
{
    public override TraceKeyContext? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? Text(string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        if (
            Text("cacheSchema") is not { } schema
            || Text("policyVersion") is not { } policy
            || Text("project") is not { } project
            || Text("platform") is not { } platform
            || Text("engineName") is not { } engine
            || Text("appIdentity") is not { } app
            || Text("agentContextDigest") is not { } agentContext
        )
        {
            return null;
        }

        return new TraceKeyContext(schema, policy, project, platform, engine, app, agentContext);
    }

    public override void Write(Utf8JsonWriter writer, TraceKeyContext value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("cacheSchema", value.CacheSchema);
        writer.WriteString("policyVersion", value.PolicyVersion);
        writer.WriteString("project", value.Project);
        writer.WriteString("platform", value.Platform);
        writer.WriteString("engineName", value.EngineName);
        writer.WriteString("appIdentity", value.AppIdentity);
        writer.WriteString("agentContextDigest", value.AgentContextDigest);
        writer.WriteEndObject();
    }
}

/// <summary>
/// Upstream's <c>DerivedReason</c> (<c>cache/trace.ts</c>): why a typed value was this run's data rather than the flow's, by the rule
/// that flagged it (<c>agent/derived.ts</c>): read off a screenshot, the whole name or text of a node, a token with a digit shown as a
/// word of its own, or a date or time reckoned from today. An entry stores it as <c>pixels</c>,
/// <c>whole-node</c>, <c>minted-token</c>, or <c>date</c> on a <c>tool</c> action.
/// </summary>
[JsonConverter(typeof(DerivedReasonConverter))]
public enum DerivedReason
{
    /// <summary>The model was shown a screenshot this step, so a value that is not literal may have been read off the image.</summary>
    Pixels,

    /// <summary>The value is the whole of what some node said.</summary>
    WholeNode,

    /// <summary>The value is data-shaped and some node showed it as a word of its own.</summary>
    MintedToken,

    /// <summary>A date or a clock time, which the model reckons from today.</summary>
    Date,
}

/// <summary>Writes a <see cref="DerivedReason"/> as upstream spells it (<c>whole-node</c>) and refuses a number or a name it lacks (upstream's <c>isDerivedReason</c>).</summary>
internal sealed class DerivedReasonConverter()
    : JsonStringEnumConverter<DerivedReason>(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false);
