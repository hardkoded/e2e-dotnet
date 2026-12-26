// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>Upstream's <c>StepInputs</c> (<c>cache/template.ts</c>): the step's fresh inputs, its instruction, and its projected params.</summary>
internal sealed record StepInputs(IReadOnlyList<ParamTemplate> Templates, string Instruction, JsonObject? Params);

/// <summary>Upstream's <c>BindingResult</c>: the bound recording, or why it cannot be bound.</summary>
internal readonly record struct BindingResult(CacheEntry? Trace, string? Detail);

internal static partial class CacheKeys
{
    private const string MissingFill = "Fill each unique() input by reference with type_param.";

    /// <summary>
    /// Upstream's <c>bindingFailure</c>: why a recording cannot replay with the step's <c>unique()</c> values bound to field fills alone, or
    /// null. Only fills, fixed selections, and one final button tap replay with fresh inputs, and every target stays literal.
    /// </summary>
    private static string? BindingFailure(CacheEntry trace, StepInputs inputs)
    {
        var (templates, instruction, parameters) = inputs;
        if (templates.Count == 0)
        {
            return trace.Actions.Any(action => action.Kind == "fill" && action.Param is not null) ? MissingFill : null;
        }

        if (TemplatesCollide(parameters, templates))
        {
            return "A unique() input overlaps another parameter. Use distinct values.";
        }

        var fresh = templates.Select(template => template.Pointer).ToHashSet(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var literals = LiteralLeaves(parameters, templates)
            .Select(leaf => leaf.Value)
            .ToHashSet(StringComparer.Ordinal);
        var prose = BracedName().Replace(instruction, " ").ToLowerInvariant();
        bool NamedInStep(string text) =>
            text.Length > 0 && (literals.Contains(text) || Derived.HasWord(prose, text.ToLowerInvariant()));
        var marked = Spellings(templates).Select(spelling => spelling.Text.ToLowerInvariant()).ToList();
        for (var index = 0; index < trace.Actions.Count; index++)
        {
            var action = trace.Actions[index];
            if (action.Kind is not ("fill" or "select" or "tap"))
            {
                return "Split this step into simple forms. Only fills, fixed selections and a final button tap can replay with unique().";
            }

            var target = TraceRecorder.TargetOf(action);
            if (target.Position is not null || target.TwinsWithoutTestId == true)
            {
                return "The field needs a distinct label or test ID.";
            }

            if (target.Within is { } within && !ContainerLabel.WithinParts(within).Any(NamedInStep))
            {
                return "Name the form or group in the instruction or a plain parameter.";
            }

            string?[] identity =
            [
                target.Name,
                target.Text,
                target.TestId,
                target.Placeholder,
                target.Selector,
                target.InputPurpose,
                target.Within,
                target.WithinTestId,
                target.ActionLabel,
                target.ActionLabelPattern,
                target.AlertText,
                target.Value,
            ];
            if (
                identity
                    .OfType<string>()
                    .SelectMany(ContainerLabel.WithinParts)
                    .Any(field => marked.Any(text => field.ToLowerInvariant().Contains(text, StringComparison.Ordinal)))
            )
            {
                return "A unique() input appears in a target. Use a plain parameter for targets.";
            }

            // A secret fill holds its marker, upstream's typeSecret, which carries no input of the step.
            if (action.Kind == "fill" && !Trace.IsSecretMarker(action))
            {
                if (action.Param is not { } param)
                {
                    if (!literals.Contains(action.Value ?? ""))
                    {
                        return "A literal fill needs a plain parameter. Use type_param for unique() inputs.";
                    }
                }
                else if (!fresh.Contains(param))
                {
                    return MissingFill;
                }
                else
                {
                    used.Add(param);
                }
            }

            if (action.Kind == "select" && !NamedInStep(action.Value ?? ""))
            {
                return "Name the fixed option in the instruction or a plain parameter.";
            }

            if (
                action.Kind == "tap"
                && (
                    index != trace.Actions.Count - 1
                    || target.Role != "button"
                    || !NamedInStep(target.ActionLabel ?? target.Name ?? "")
                )
            )
            {
                return "Use one final submit button and name it in the instruction or a plain parameter.";
            }
        }

        return fresh.Count == used.Count ? null : MissingFill;
    }

    /// <summary>Upstream's <c>inputMatcher</c>: whether a text spells one of the step's fresh values, ignoring case and Unicode composition.</summary>
    public static Func<string?, bool> InputMatcher(IReadOnlyList<ParamTemplate> templates)
    {
        static string Fold(string text) => FormC(text).ToLowerInvariant();
        var variants = Spellings(templates).Select(spelling => Fold(spelling.Text)).ToList();
        return text =>
        {
            if (text is null)
            {
                return false;
            }

            var literal = Fold(text);
            return variants.Any(form => literal.Contains(form, StringComparison.Ordinal));
        };
    }

    // .NET's Normalize throws on an unpaired surrogate, which JavaScript's leaves as it is.
    private static string FormC(string text)
    {
        try
        {
            return text.Normalize(System.Text.NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    /// <summary>Upstream's <c>maskOutsideInputs</c>: a text with <paramref name="mask"/> applied only outside the fresh values it spells.</summary>
    public static Func<string, string> MaskOutsideInputs(
        IReadOnlyList<ParamTemplate> templates,
        Func<string, string> mask
    )
    {
        return text =>
            JsonSerializer.Serialize(
                TemplateSegments(text, templates)
                    .Select(part => part.Literal ? (object)mask(part.Text) : new[] { part.Text })
            );
    }

    /// <summary>
    /// Upstream's <c>sameField</c>: whether a recorded target and an anchor name one field. A target found by its test id keeps its label as
    /// <see cref="RecordedTarget.ActionLabel"/> in place of its name, and its container only when the recording needed it.
    /// </summary>
    private static bool SameField(RecordedTarget target, RecordedTarget anchor) =>
        target.Role == anchor.Role
        && target.TestId == anchor.TestId
        && target.Placeholder == anchor.Placeholder
        && (target.ActionLabel is { } label ? label == (anchor.Name ?? anchor.Text) : target.Name == anchor.Name)
        && (target.Within == anchor.Within || (target.Within is null && target.TestId is not null));

    /// <summary>Upstream's <c>fieldAction</c>: the recorded action that set the field <paramref name="anchor"/> reads.</summary>
    private static RecordedAction? FieldAction(
        CacheEntry trace,
        RecordedTarget anchor,
        IReadOnlyList<RecordedTarget> opposite
    )
    {
        if (anchor.Role == "option")
        {
            static bool Selected(RecordedTarget option) => option.States?.Contains("selected") == true;
            var changed = opposite.Any(other => SameField(other, anchor) && Selected(other) != Selected(anchor));
            return trace.Actions.LastOrDefault(action =>
                action.Kind == "select" && (changed || action.Value == (anchor.Name ?? anchor.Text))
            );
        }

        return trace.Actions.LastOrDefault(action =>
            action.Kind is "fill" or "select"
            && !Trace.IsSecretMarker(action)
            && SameField(TraceRecorder.TargetOf(action), anchor)
        );
    }

    /// <summary>Upstream's <c>MapEvidence</c> kinds.</summary>
    private enum EvidenceKind
    {
        Path,
        Anchor,
        Within,
    }

    /// <summary>
    /// Upstream's <c>mapDescriptor</c>: an anchor with its texts mapped, its value by <paramref name="fill"/> when given; null when a text maps
    /// to nothing or past the descriptor budget. The same instance when nothing changed.
    /// </summary>
    private static RecordedTarget? MapDescriptor(
        RecordedTarget anchor,
        Func<string, EvidenceKind, string?> map,
        Func<string, string?>? fill = null
    )
    {
        var changed = false;
        var failed = false;
        string? Field(string? text, EvidenceKind kind, bool isValue = false)
        {
            if (text is null || failed)
            {
                return text;
            }

            var mapped = isValue && fill is not null ? fill(text) : map(text, kind);
            if (mapped is null || mapped.Length > Trace.MaxTraceDescriptorChars)
            {
                failed = true;
                return text;
            }

            changed |= mapped != text;
            return mapped;
        }

        var result = anchor.Copy();
        result.Name = Field(anchor.Name, EvidenceKind.Anchor);
        result.Text = Field(anchor.Text, EvidenceKind.Anchor);
        result.Value = Field(anchor.Value, EvidenceKind.Anchor, isValue: true);
        // A row's key can hold several labels as JSON text, so each label is mapped on its own and the list is encoded again.
        if (anchor.Within is { } within && ContainerLabel.WithinParts(within) is { Count: > 1 } parts)
        {
            var mappedParts = parts.Select(part => Field(part, EvidenceKind.Within)!).ToList();
            result.Within = "[" + string.Join(",", mappedParts.Select(UploadPaths.Quote)) + "]";
        }
        else
        {
            result.Within = Field(anchor.Within, EvidenceKind.Within);
        }
        result.TestId = Field(anchor.TestId, EvidenceKind.Anchor);
        result.Placeholder = Field(anchor.Placeholder, EvidenceKind.Anchor);
        return failed ? null
            : changed ? result
            : anchor;
    }

    /// <summary>
    /// Upstream's <c>mapResult</c>: the recording with its evidence mapped, the end route and both sides of the delta. Actions and the verdict
    /// summary stay literal. <paramref name="recordingInputs"/> is given when recording, so a vanished anchor is kept both literal and bound.
    /// </summary>
    private static CacheEntry? MapResult(
        CacheEntry trace,
        Func<string, EvidenceKind, string?> map,
        Func<string, string, string?> mapFill,
        IReadOnlyList<ParamTemplate>? recordingInputs = null
    )
    {
        string? endRoute = null;
        if (trace.EndRoute is { } route)
        {
            endRoute = map(route, EvidenceKind.Path);
            if (endRoute is null || endRoute.Length > Trace.MaxTraceInputChars)
            {
                return null;
            }
        }

        var appeared = new List<RecordedTarget>();
        foreach (var anchor in trace.Appeared)
        {
            var action = FieldAction(trace, anchor, trace.Gone);
            RecordedTarget? mapped;
            if (action?.Kind == "select")
            {
                mapped = MapDescriptor(anchor, (text, kind) => kind == EvidenceKind.Within ? map(text, kind) : text);
            }
            else
            {
                var pointer = action?.Kind == "fill" ? action.Param : null;
                mapped = MapDescriptor(anchor, map, pointer is null ? null : value => mapFill(value, pointer));
            }

            if (mapped is null)
            {
                return null;
            }

            appeared.Add(mapped);
        }

        var gone = new List<RecordedTarget>();
        var mapPrior = recordingInputs is null ? map : (text, _) => TemplateText(text, recordingInputs);
        foreach (var anchor in trace.Gone)
        {
            var prior =
                FieldAction(trace, anchor, trace.Appeared)?.Kind == "select" ? anchor : MapDescriptor(anchor, mapPrior);
            if (prior is null)
            {
                return null;
            }

            if (recordingInputs is not null && !ReferenceEquals(prior, anchor))
            {
                gone.Add(
                    anchor.TestId is not null && prior.TestId != anchor.TestId
                        ? new RecordedTarget { TestId = anchor.TestId }
                        : anchor
                );
            }

            gone.Add(prior);
        }

        if (gone.Count > Trace.MaxBoundGoneAnchors)
        {
            return null;
        }

        var result = trace.Copy();
        result.Appeared = appeared;
        result.Gone = gone;
        result.EndRoute = endRoute;
        return result;
    }

    /// <summary>
    /// Upstream's <c>templateTrace</c> (<c>cache/template.ts</c>): the recording as stored, each fresh value bound to the field fills by
    /// reference and to the evidence the step produced, or why it cannot be. <paramref name="start"/> holds the start screen's nodes: a value
    /// that was on screen or in the instruction before the step is no echo of the fill, so evidence spelling it is not bound.
    /// </summary>
    public static BindingResult TemplateTrace(
        CacheEntry trace,
        StepInputs inputs,
        IReadOnlyDictionary<string, SemanticNode> start
    )
    {
        ArgumentNullException.ThrowIfNull(trace);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(start);
        if (BindingFailure(trace, inputs) is { } detail)
        {
            return new BindingResult(null, detail);
        }

        if (SpellsPlaceholder(trace))
        {
            return new BindingResult(null, "The recording contains a reserved placeholder.");
        }

        var templates = inputs.Templates;
        if (templates.Count == 0)
        {
            return new BindingResult(trace, null);
        }

        var echoes = templates
            .Where(template =>
            {
                var matches = InputMatcher([template]);
                return !matches(inputs.Instruction)
                    && !matches(trace.Route)
                    && !start.Values.Any(node =>
                        new[]
                        {
                            node.Name,
                            node.Text,
                            node.Value,
                            node.TestId,
                            node.Attributes?.GetValueOrDefault("placeholder"),
                        }.Any(matches)
                    );
            })
            .ToList();
        var mentionsInput = InputMatcher(templates);
        string? Evidence(string text, EvidenceKind kind)
        {
            if (kind == EvidenceKind.Path && text == trace.Route)
            {
                return text;
            }

            var segments = TemplateSegments(text, echoes);
            return segments.Any(segment => segment.Literal && mentionsInput(segment.Text))
                ? null
                : string.Concat(segments.Select(segment => segment.Text));
        }

        var result = MapResult(
            trace,
            Evidence,
            (text, pointer) =>
                templates.Any(input => input.Pointer == pointer && TextRules.Collapse(input.Value) == text)
                    ? Placeholder(pointer, null)
                    : null,
            templates
        );
        return result is null
            ? new BindingResult(null, "The confirmation is ambiguous or exceeds the recording limits.")
            : new BindingResult(result, null);
    }

    /// <summary>
    /// Upstream's <c>expandTrace</c> (<c>cache/template.ts</c>): the recording as replayed, the evidence filled from this call's values, or why
    /// this call cannot bind it.
    /// </summary>
    public static BindingResult ExpandTrace(CacheEntry trace, StepInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(trace);
        ArgumentNullException.ThrowIfNull(inputs);
        if (BindingFailure(trace, inputs) is { } detail)
        {
            return new BindingResult(null, detail);
        }

        var invalid = new BindingResult(null, "The recorded confirmation cannot be bound to the current inputs.");
        if (inputs.Templates.Count == 0)
        {
            return SpellsPlaceholder(trace) ? invalid : new BindingResult(trace, null);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var template in inputs.Templates)
        {
            values[template.Pointer] = template.Value;
        }

        var result = MapResult(
            trace,
            (text, kind) =>
            {
                var expanded = ExpandText(text, values);
                if (expanded is null || kind == EvidenceKind.Path)
                {
                    return expanded;
                }

                return TextRules.Collapse(expanded);
            },
            (text, pointer) =>
                text == Placeholder(pointer, null) && values.TryGetValue(pointer, out var value)
                    ? TextRules.Collapse(value)
                    : null
        );
        return result is null || SpellsPlaceholder(result) ? invalid : new BindingResult(result, null);
    }

    private static bool SpellsPlaceholder(CacheEntry trace) =>
        JsonSerializer.Serialize(trace, JsonDefaults.Options).Contains(PlaceholderPrefix, StringComparison.Ordinal);

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex BracedName();
}
