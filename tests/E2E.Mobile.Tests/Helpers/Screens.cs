// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile.Tests;

/// <summary>The steps most surface tests share: open an attempt, look at the screen, find a node by its name.</summary>
internal static partial class Screens
{
    [GeneratedRegex(@"~s\d+\z")]
    private static partial Regex PinnedSuffix();

    /// <summary>Boots a worker and launches the pinned app the way a test's <c>app.open()</c> does.</summary>
    public static async Task<MobileSurface> OpenAttempt(
        Harness h,
        string? artifactsDir = null,
        TimeSpan? actionTimeout = null,
        Action<string, double>? onTiming = null
    )
    {
        var session = await h.Boot(artifactsDir: artifactsDir, actionTimeout: actionTimeout, onTiming: onTiming);
        if (h.App.BundleId is not null || h.App.AppPath is not null)
        {
            await session.RestartAsync(CancellationToken.None);
        }

        return session;
    }

    /// <summary>A fresh observation of the screen, as the screen root.</summary>
    public static async Task<SemanticNode> RootOf(MobileSurface session) =>
        (await session.ObserveAsync(CancellationToken.None)).Roots[0];

    /// <summary>The observed node with this name, from a fresh observation.</summary>
    public static async Task<SemanticNode> Observed(MobileSurface session, string name) =>
        Named(await RootOf(session), name);

    public static SemanticNode Named(SemanticNode root, string name) =>
        Walk(root).FirstOrDefault(node => node.Name == name)
        ?? throw new InvalidOperationException($"no node named {name}");

    /// <summary>Every node under the root, the root excluded: the device's own tree.</summary>
    public static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        foreach (var node in root.Children!)
        {
            yield return node;
            foreach (var inner in Walk(node))
            {
                yield return inner;
            }
        }
    }

    /// <summary>The button the tests add to the Settings screen to stand for a control that arrives with an action.</summary>
    public static RawNode Submit(
        string @ref = "@e11",
        double y = 600,
        string label = "Submit",
        string type = "button",
        string? identifier = null,
        int index = 10
    ) =>
        RawNodes.N(
            @ref,
            index: index,
            parentIndex: 0,
            depth: 1,
            type: type,
            label: label,
            identifier: identifier,
            rect: new Rect(0, y, 390, 44)
        );

    /// <summary>
    /// A screen whose toggles flip when pressed, as a device's do, so a check or uncheck reads its new state back. <paramref name="flips"/>
    /// maps a pressed ref to the indexes of the nodes whose <c>0</c>/<c>1</c> value it flips. Upstream's <c>toggling</c>.
    /// </summary>
    public static ToggledScreen Toggling(IReadOnlyList<RawNode> baseNodes, IReadOnlyDictionary<string, int[]> flips) =>
        new(baseNodes, flips);

    /// <summary>
    /// .NET-only: makes every wait the engine asks for take its time off the clock an input budget counts on. Upstream's tests wait in real
    /// time (or under fake timers) so a budget runs out by itself; the port's budget moves only when a test spends time on it.
    /// </summary>
    public static void SpendOnWaits(this Harness h) =>
        h.Waits.Wait = (span, token) =>
        {
            h.Clock.Spend(span);
            return token.IsCancellationRequested ? Task.FromCanceled(token) : Task.CompletedTask;
        };

    internal sealed class ToggledScreen(IReadOnlyList<RawNode> baseNodes, IReadOnlyDictionary<string, int[]> flips)
    {
        private readonly HashSet<int> _flipped = [];

        public RawNode[] Nodes() =>
            [
                .. baseNodes.Select(node =>
                    node.Index is { } index && _flipped.Contains(index)
                        ? node with
                        {
                            Value = node.Value == "1" ? "0" : "1",
                        }
                        : node
                ),
            ];

        public JsonObject Snapshot() => FakeDeviceClient.SnapshotOf(Nodes());

        public JsonNode? Press(JsonObject? options)
        {
            var reference = PinnedSuffix().Replace((string)options!["ref"]!, "");
            foreach (var index in flips.GetValueOrDefault(reference) ?? [])
            {
                if (!_flipped.Remove(index))
                {
                    _flipped.Add(index);
                }
            }

            return new JsonObject();
        }
    }
}
