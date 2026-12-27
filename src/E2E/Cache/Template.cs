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

    /// <summary>
    /// Upstream's <c>mapResult</c>: the recording with its paths, action locations and checks mapped. Actions' other fields and the
    /// verdict summary stay literal. <paramref name="checkCredentials"/> re-validates the checks the way the recording was read.
    /// </summary>
    private static CacheEntry? MapResult(CacheEntry trace, Func<string, string?> map, bool checkCredentials)
    {
        string? MapPath(string path)
        {
            var mapped = path == trace.Route ? path : map(path);
            return mapped is null || mapped.Length > Trace.MaxTraceInputChars ? null : mapped;
        }

        var endRoute = trace.EndRoute is null ? null : MapPath(trace.EndRoute);
        if (trace.EndRoute is not null && endRoute is null)
        {
            return null;
        }

        var actions = new List<RecordedAction>(trace.Actions.Count);
        foreach (var action in trace.Actions)
        {
            if (action.OnPath is null)
            {
                actions.Add(action);
                continue;
            }

            if (MapPath(action.OnPath) is not { } onPath)
            {
                return null;
            }

            var mapped = action.Copy();
            mapped.OnPath = onPath;
            actions.Add(mapped);
        }

        var verify = new List<ReplayCheck>();
        foreach (var check in trace.Verify ?? [])
        {
            var mapped = check;
            foreach (
                var (field, value) in new[]
                {
                    ("testId", check.TestId),
                    ("name", check.Name),
                    ("text", check.Text),
                    ("withinTestId", check.WithinTestId),
                    ("withinLabel", check.WithinLabel),
                    ("beforeLabel", check.BeforeLabel),
                    ("expected", check.Expected),
                }
            )
            {
                if (value is null)
                {
                    continue;
                }

                var next = map(value);
                if (next is null)
                {
                    return null;
                }

                mapped = field switch
                {
                    "testId" => mapped with { TestId = next },
                    "name" => mapped with { Name = next },
                    "text" => mapped with { Text = next },
                    "withinTestId" => mapped with { WithinTestId = next },
                    "withinLabel" => mapped with { WithinLabel = next },
                    "beforeLabel" => mapped with { BeforeLabel = next },
                    _ => mapped with { Expected = next },
                };
            }

            verify.Add(mapped);
        }

        if (Checks.ReadChecks(verify, new ReadChecksOptions(CheckCredentials: checkCredentials)) is null)
        {
            return null;
        }

        var result = trace.Copy();
        result.Actions = actions;
        result.Verify = verify;
        result.EndRoute = endRoute;
        return result;
    }

    /// <summary>
    /// Upstream's <c>templateTrace</c> (<c>cache/template.ts</c>): the recording as stored, each fresh value bound to the field fills by
    /// reference and to the checks the step produced, or why it cannot be. <paramref name="start"/> holds the start screen's nodes: a value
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
        string? Evidence(string text)
        {
            var segments = TemplateSegments(text, echoes);
            return segments.Any(segment => segment.Literal && mentionsInput(segment.Text))
                ? null
                : string.Concat(segments.Select(segment => segment.Text));
        }

        var result = MapResult(trace, Evidence, checkCredentials: true);
        return result is null
            ? new BindingResult(null, "The confirmation is ambiguous or exceeds the recording limits.")
            : new BindingResult(result, null);
    }

    /// <summary>
    /// Upstream's <c>expandTrace</c> (<c>cache/template.ts</c>): the recording as replayed, the checks filled from this call's values, or why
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

        var result = MapResult(trace, text => ExpandText(text, values), checkCredentials: false);
        return result is null || SpellsPlaceholder(result) ? invalid : new BindingResult(result, null);
    }

    private static bool SpellsPlaceholder(CacheEntry trace) =>
        JsonSerializer.Serialize(trace, JsonDefaults.Options).Contains(PlaceholderPrefix, StringComparison.Ordinal);

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex BracedName();
}
