// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E;

namespace E2E.XUnit.V3.Tests.LeftRunningBody;

/// <summary>Where the fixture's run puts its report.</summary>
internal static class UnawaitedResults
{
    private const string RootVariable = "E2E_UNAWAITED_ROOT";

    // A nested run can be a process of its own: it finds the directory its parent chose through the environment it inherits.
    private static readonly string Root = ChooseRoot();

    private static string ChooseRoot()
    {
        var inherited = Environment.GetEnvironmentVariable(RootVariable);
        if (!string.IsNullOrEmpty(inherited))
        {
            return inherited;
        }

        var root = Path.Combine(Path.GetTempPath(), "e2e-unawaited-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable(RootVariable, root);
        return root;
    }

    /// <summary>The <c>results</c> directory of the fixture's run; <c>report.json</c> is its sibling.</summary>
    public static string Results => Path.Combine(Root, "results");

    /// <summary>Chooses the directory, which hands it to a nested process started afterwards.</summary>
    public static void Prepare() => _ = Root;

    /// <summary>The first attempt of the test titled <paramref name="test"/> in the run's report.</summary>
    public static JsonNode Attempt(string test) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "report.json")))!["run"]!["results"]!
            .AsArray()
            .Single(result =>
                ((string?)result!["titlePath"]!.AsArray().Last())!.EndsWith("." + test, StringComparison.Ordinal)
            )!["attempts"]![0]!;

    public static void Clear()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
