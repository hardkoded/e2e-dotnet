// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Cli;

/// <summary>One observability reporter <c>e2e init</c> offers (upstream's <c>ObservabilityPreset</c>), written into the config's <c>reporters</c>.</summary>
/// <param name="Id">The value the choice is known by.</param>
/// <param name="Label">The reporter's name.</param>
/// <param name="Hint">What it is, beside the label.</param>
/// <param name="Comment">Who keeps the results and which variable it reads.</param>
/// <param name="Reporter">The <c>Namespace.Type, Assembly</c> name of the reporter (upstream's <c>import</c> and <c>expression</c>).</param>
/// <param name="Dependencies">The packages it needs, each with its NuGet version range.</param>
/// <param name="Keys">The environment variables it authenticates with; the first is the one to set.</param>
/// <param name="Priority">Puts an entry above those with a lower one; one without counts as 0.</param>
internal sealed record ObservabilityPreset(
    string Id,
    string Label,
    string Hint,
    string Comment,
    string Reporter,
    IReadOnlyList<KeyValuePair<string, string>> Dependencies,
    IReadOnlyList<string>? Keys = null,
    double? Priority = null
) : CatalogEntry(Id, Label, Hint, Comment, Keys, Priority);

/// <summary>
/// Upstream's <c>cli/init/observability.ts</c>: the reporters <c>e2e init</c> offers, from the <c>observability</c> array of
/// <c>providers.json</c>. A JSON config names a reporter type, so an entry holds that name and its NuGet packages where
/// upstream's holds an import line, a call, and npm packages.
/// </summary>
internal static partial class Observability
{
    /// <summary>The value of a dependency released with this tool, at this tool's version.</summary>
    private const string SiblingRange = "sibling";

    /// <summary>The reporters this release ships (upstream's <c>OBSERVABILITY</c>).</summary>
    public static readonly IReadOnlyList<ObservabilityPreset> All = ShippedReporters();

    /// <summary>The entries of a <c>providers.json</c> document this CLI can write (upstream's <c>parseObservability</c>).</summary>
    public static IReadOnlyList<ObservabilityPreset> ParseObservability(JsonElement document, bool fetched) =>
        Gateways.ParseEntries(document, "observability", entry => ParsePreset(entry, fetched));

    private static IReadOnlyList<ObservabilityPreset> ShippedReporters()
    {
        using var stream = typeof(Observability).Assembly.GetManifestResourceStream("providers.json")
            ?? throw new InvalidOperationException("providers.json is missing from the E2E.Cli assembly");
        using var document = JsonDocument.Parse(stream);
        return ParseObservability(document.RootElement, fetched: false);
    }

    private static ObservabilityPreset? ParsePreset(JsonElement entry, bool fetched)
    {
        if (
            Gateways.ParseEntry(entry) is not var (id, label, hint, comment, keys, priority)
            || Gateways.Text(entry, "reporter") is not { } reporter
            || ReporterName().Match(reporter) is not { Success: true } name
            || !entry.TryGetProperty("dependencies", out var packages)
            || packages.ValueKind != JsonValueKind.Object
        )
        {
            return null;
        }

        var declared = new List<(string Name, string? Range)>();
        foreach (var package in packages.EnumerateObject())
        {
            declared.Add(
                (package.Name, package.Value.ValueKind == JsonValueKind.String ? package.Value.GetString() : null)
            );
        }

        if (
            fetched
            && !IsPlainEntry(
                name.Groups["assembly"].Value,
                declared,
                keys ?? [],
                Gateways.Text(entry, "since") is not null
            )
        )
        {
            return null;
        }

        var dependencies = new List<KeyValuePair<string, string>>();
        foreach (var (package, range) in declared)
        {
            if (range is null || (range == SiblingRange && !Gateways.IsSibling(package)))
            {
                return null;
            }

            var written =
                range == SiblingRange ? Versions.DependencyRange(Versions.RunnerVersion)
                : range.StartsWith('^') ? Versions.DependencyRange(range[1..])
                : "[" + range + "]";
            dependencies.Add(new(package, written));
        }

        return new ObservabilityPreset(id, label, hint, comment, reporter, dependencies, keys, priority);
    }

    /// <summary>
    /// Upstream's <c>isPlainEntry</c> for a reporter: its assembly is the one package the entry adds (or one released with
    /// this tool, which then says so in <c>since</c>), no package released with this tool is pinned, and its keys are ones
    /// this runner redacts.
    /// </summary>
    private static bool IsPlainEntry(
        string assembly,
        List<(string Name, string? Range)> dependencies,
        List<string> keys,
        bool since
    )
    {
        var siblings = dependencies.Where(package => Gateways.IsSibling(package.Name)).ToList();
        var others = dependencies.Where(package => !Gateways.IsSibling(package.Name)).ToList();
        var ours = Gateways.IsSibling(assembly);
        var named = dependencies.Any(package => package.Name.Equals(assembly, StringComparison.OrdinalIgnoreCase));
        if (ours ? !since : siblings.Count > 0 || others.Count != 1)
        {
            return false;
        }

        // The runner itself is in every project; any other reporter assembly comes from a package the entry adds.
        if (!named && !assembly.Equals("E2E", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (others.Count > 1 || siblings.Any(package => package.Range != SiblingRange))
        {
            return false;
        }

        return others.All(package =>
                (
                    package.Name.Equals(assembly, StringComparison.OrdinalIgnoreCase)
                    || (ours && !package.Name.StartsWith("E2E.", StringComparison.OrdinalIgnoreCase))
                )
                && PackageId().IsMatch(package.Name)
                && package.Range is { } range
                && FetchedRange().IsMatch(range)
            ) && keys.All(key => Secrecy.ProviderKeyVariables.Contains(key, StringComparer.Ordinal));
    }

    [GeneratedRegex(
        @"\A[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*, (?<assembly>[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*)\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ReporterName();

    [GeneratedRegex(@"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PackageId();

    [GeneratedRegex(@"\A\^?[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FetchedRange();
}
