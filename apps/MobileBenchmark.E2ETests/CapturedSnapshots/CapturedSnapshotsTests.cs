// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Mobile;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.CapturedSnapshots;

/// <summary>
/// Captures the raw agent-device snapshot of the home list and of every scenario's first screen, per platform, into the mobile
/// engine's golden fixtures (<c>tests/E2E.Mobile.Tests/Fixtures/snapshots/</c>). The engine's unit tests
/// (<c>CapturedDeviceSnapshotsTests</c>) project them offline, so a change to how the tree reads a real iOS or Android hierarchy shows
/// up in <c>dotnet test</c> without a device. Hand-run only, so every test is <c>[Explicit]</c>:
/// <code>dotnet test apps/MobileBenchmark.E2ETests --filter "FullyQualifiedName~CapturedSnapshots"</code>
/// then <c>E2E_GOLDEN_UPDATE=1 dotnet test tests/E2E.Mobile.Tests --filter "FullyQualifiedName~CapturedDeviceSnapshotsTests"</c> and
/// review both diffs. Ported from upstream's <c>apps/mobile-benchmark/tests-capture/snapshots.e2e.ts</c>. Upstream's two
/// <c>describe</c> blocks, one per platform, are <see cref="IosTests"/> and <see cref="AndroidTests"/>; each test is limited to its
/// platform (upstream's <c>platforms: [platform]</c>) and is inconclusive on the other.
/// </summary>
public abstract partial class CapturedSnapshotsTests(MobilePlatform platform) : BenchmarkTest
{
    private static readonly string Out = Path.Combine(
        SourceDirectory(),
        "..",
        "..",
        "..",
        "tests",
        "E2E.Mobile.Tests",
        "Fixtures",
        "snapshots"
    );

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The scenario names, read off the app's home list (upstream reads its <c>src/examples.ts</c> registry).</summary>
    public static IEnumerable<string> Scenarios()
    {
        var source = File.ReadAllText(
            Path.Combine(SourceDirectory(), "..", "..", "MobileBenchmark", "ExampleList.xaml")
        );
        return [.. ScenarioIds().Matches(source).Select(match => match.Groups[1].Value)];
    }

    [Test]
    [Explicit("Hand-run: captures the device's snapshots into the engine's golden fixtures.")]
    public async Task Home_list()
    {
        RequirePlatform();
        Write("home", await SettledSnapshotAsync());
    }

    [Test]
    [Explicit("Hand-run: captures the device's snapshots into the engine's golden fixtures.")]
    [TestCaseSource(nameof(Scenarios))]
    public async Task Scenario(string name)
    {
        RequirePlatform();
        await OpenScenarioAsync(name);
        Write(Slug(name), await SettledSnapshotAsync());
    }

    private static string SourceDirectory([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private static string Slug(string name) => NonSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("AutomationId=\"([^\"]+)\"\\s+Text=", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ScenarioIds();

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NonSlug();

    /// <summary>Keeps what the engine reads and drops the capture's timings and diagnostics.</summary>
    private void Write(string name, JsonObject snap)
    {
        var directory = Path.Combine(Out, platform == MobilePlatform.Ios ? "ios" : "android");
        Directory.CreateDirectory(directory);
        var kept = new JsonObject();
        foreach (var key in new[] { "nodes", "viewport", "truncated", "appName", "appBundleId" })
        {
            if (snap[key] is { } value)
            {
                kept[key] = value.DeepClone();
            }
        }

        File.WriteAllText(Path.Combine(directory, $"{name}.json"), kept.ToJsonString(Indented) + "\n");
    }

    private void RequirePlatform() => Assume.That(Platform, Is.EqualTo(platform), $"limited to {platform}");

    private async Task<JsonObject> SnapshotAsync() =>
        (JsonObject)
            (
                await MobileContext.UnstableRaw.Client.CallAsync(
                    DeviceMethods.CaptureSnapshot,
                    new JsonObject { ["interactiveOnly"] = false, ["forceFull"] = true },
                    NUnit.Framework.TestContext.CurrentContext.CancellationToken
                )
            )!;

    /// <summary>
    /// A snapshot of a screen that has come to rest: two in a row with the same types, labels, and values. A screen still pushing in
    /// reads half of each.
    /// </summary>
    private async Task<JsonObject> SettledSnapshotAsync()
    {
        static string Shape(JsonObject snap) =>
            string.Join(
                "\n",
                ((snap["nodes"] as JsonArray) ?? []).Select(node =>
                    $"{(string?)node?["type"]}\u0001{(string?)node?["label"]}\u0001{(string?)node?["value"]}"
                )
            );

        var last = await SnapshotAsync().ConfigureAwait(false);
        for (var attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(500).ConfigureAwait(false);
            var next = await SnapshotAsync().ConfigureAwait(false);
            if (Shape(next) == Shape(last))
            {
                return next;
            }

            last = next;
        }

        return last;
    }
}

/// <summary>Upstream's <c>describe('ios')</c>.</summary>
public sealed class IosTests() : CapturedSnapshotsTests(MobilePlatform.Ios);

/// <summary>Upstream's <c>describe('android')</c>.</summary>
public sealed class AndroidTests() : CapturedSnapshotsTests(MobilePlatform.Android);
