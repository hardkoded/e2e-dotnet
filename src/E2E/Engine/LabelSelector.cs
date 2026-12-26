// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.Engine;

/// <summary>
/// The selector engine a label query resolves through, standing alone and inside Playwright's own chain (a scope for child queries, a
/// <c>has</c> filter) alike (upstream's <c>web/src/label-selector.ts</c>): it runs the reader on the controls under the query root and
/// keeps the ones labelled with the pattern, in the one task that finds them. An exact label query keeps its own label predicate, an
/// aria-hidden marker included, and a substring or regular-expression query reads each control's primary label source, as upstream's
/// Chromium engine does (<c>chromium/read.ts</c> <c>primaryLabelsOf</c>). Playwright's <c>getByLabel</c> could not stand in for either:
/// its exact form reads a label's aria-hidden text and misses <c>Display name*</c>, and its label engine reads a form's
/// <c>ariaLabelledByElements</c> property, which a control of that name shadows (e2e-inc/e2e#3933).
/// </summary>
internal static class LabelSelector
{
    /// <summary>Playwright selector engine name; <c>e2e-label=&lt;json&gt;</c> matches the controls a label query names (upstream's <c>EXACT_LABEL_SELECTOR_ENGINE</c>).</summary>
    public const string ExactLabelSelectorEngine = "e2e-label";

    // Every control getByLabel can name: labelable form controls plus anything carrying its own label attributes. The candidates of an
    // exact label query; the engine below keeps those whose labels match (upstream's LABELABLE_SELECTOR).
    private const string LabelableSelector =
        "button, input:not([type=\"hidden\"]), textarea, select, meter, output, progress, [aria-label], [aria-labelledby]";

    // As JSON.stringify writes it: a quote or a backslash escaped, no other character (the default encoder also escapes < > & ' +).
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// The engine behind <c>e2e-label=&lt;json&gt;</c>. An exact string query keeps the controls whose labels as the reader names them
    /// (<c>labelsOf</c>) equal the body's value once both are whitespace-normalized, the comparison the locator resolver makes with
    /// <c>TextMatch.Matches</c> on an exact string pattern; it searches the labelable controls under the query root, across the closed
    /// shadow roots recorded under it (<c>LabelableSelector</c>). A substring or regular-expression query keeps the controls whose
    /// primary label source — the native <c>ariaLabelledByElements</c> the element reflects, else its <c>aria-labelledby</c> targets,
    /// else its <c>aria-label</c>, else its associated <c>&lt;label&gt;</c> elements — contains the pattern, as upstream's
    /// <c>primaryLabelsOf</c> reads it, over every element under the root. The reader is embedded as source
    /// (<see cref="ReadSemantics.Prelude"/>) because a selector engine, like the reader, is one self-contained page function. Upstream's
    /// <c>EXACT_LABEL_SELECTOR_ENGINE_SOURCE</c>.
    /// </summary>
    public static readonly string ExactLabelSelectorEngineSource = $$"""
        () => {
        {{PageScript.IsolatedClosedShadowHelpersSource}}
          // A reader of its own for each query, as upstream calls the reader once per read: its memo caches hold computed styles, which
          // would go stale between two queries of an engine that lives as long as the document.
          const readerOf = () => {
        {{ReadSemantics.PlainAttributeKey}}
        {{ReadSemantics.Prelude}}
            return {
              labelsOf,
              primaryLabelsOf: (el) => {
                const targets = labelledByTargetsOf(el);
                if (targets !== null) return targets.map(flatTextOf);
                const ariaLabel = getAttr(el, "aria-label");
                if (ariaLabel !== null && ariaLabel.trim() !== "") return [ariaLabel];
                return associatedLabels(el).map(flatTextOf);
              },
            };
          };
          const normalize = (text) => text.replace(/[\u200b\u00ad]/gu, "").trim().replace(/\s+/gu, " ");
          const queryAll = (root, selector) => {
            const reader = readerOf();
            const body = JSON.parse(selector);
            const pattern = body.patternSource !== undefined ? new RegExp(body.patternSource, body.patternFlags ?? "") : null;
            const needle = body.value !== undefined ? normalize(body.value).toLowerCase() : "";
            const exact = body.exact !== false;
            const candidates = [];
            const candidatesOf = pattern !== null || !exact ? "*" : {{JsonSerializer.Serialize(
            LabelableSelector,
            Json
        )}};
            matchesIn(root, candidatesOf, candidates);
            for (const closed of closedRootsUnder(root, [])) matchesIn(closed, candidatesOf, candidates);
            return candidates.filter((el) => {
              if (pattern !== null) {
                return reader.primaryLabelsOf(el).some((label) => {
                  pattern.lastIndex = 0;
                  return pattern.test(label);
                });
              }
              if (!exact) return reader.primaryLabelsOf(el).some((label) => normalize(label).toLowerCase().includes(needle));
              const expected = normalize(body.value);
              return reader.labelsOf(el).some((label) => normalize(label) === expected);
            });
          };
          return { queryAll, query: (root, selector) => queryAll(root, selector)[0] ?? null };
        }
        """;

    /// <summary>
    /// The selector for the controls a label query names (upstream's <c>exactLabelSelector</c>, extended with the substring and
    /// regular-expression patterns: an exact string query carries only the value, so its selector keeps the exact form upstream's
    /// exact label selector engine takes). The body is JSON: Playwright's selector parser keeps a quoted region whole, so the quotes and
    /// <c>&gt;&gt;</c> a label may contain travel inside the JSON strings.
    /// </summary>
    public static string ExactLabelSelector(ExactLabelSelectorBody body) =>
        ExactLabelSelectorEngine + "=" + JsonSerializer.Serialize(body, Json);
}

/// <summary>
/// What the <c>e2e-label</c> selector body carries into the page: an exact label value, or a substring/regular-expression pattern, and
/// the reader's options (upstream's <c>ExactLabelSelectorBody</c>, extended with the pattern fields). An exact string query leaves
/// <see cref="PatternSource"/> and <see cref="Exact"/> null so its selector body is the one upstream's exact label engine takes.
/// </summary>
internal sealed record ExactLabelSelectorBody(
    string? Value,
    string TestIdAttribute,
    string SecureFieldSelector,
    string? PatternSource = null,
    string? PatternFlags = null,
    bool? Exact = null
);
