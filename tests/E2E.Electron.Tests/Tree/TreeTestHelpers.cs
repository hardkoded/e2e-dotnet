// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Engine;

namespace E2E.Electron.Tests.Tree;

/// <summary>
/// The helpers at the top of upstream's <c>tests/unit/tree.test.ts</c> (<c>captured</c>, <c>project</c>, <c>all</c>, <c>find</c>) and the
/// options its tests repeat. .NET-only holder: C# has no file-level functions.
/// </summary>
internal static class TreeTestHelpers
{
    /// <summary>
    /// One read of the testbed's sign-in window, captured from Electron 45 with the username and password filled and the page scrolled by 59.5
    /// CSS pixels on a 2x display: the accessibility tree, the DOM snapshot, and the layout metrics, as the surface reads them.
    /// </summary>
    public static readonly Capture Captured = JsonSerializer.Deserialize<Capture>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sign-in.json"))
    )!;

    /// <summary>The geometry most tests read at: a 640 by 480 viewport at scale 1 with no scroll.</summary>
    public static readonly WindowGeometry PlainGeometry = new(1, 0, 0, 640, 480);

    /// <summary>The <c>{ mode, testIdAttribute: 'data-testid', idOf, rootId: 'window' }</c> options most tests repeat.</summary>
    public static ProjectionOptions Options(ProjectionMode mode) =>
        new()
        {
            Mode = mode,
            TestIdAttribute = "data-testid",
            IdOf = id => $"1.{id}",
            RootId = "window",
        };

    public static Projection Project(
        ProjectionMode mode,
        int? maxNodes = null,
        IReadOnlySet<int>? keep = null,
        IReadOnlyList<AXNode>? ax = null
    )
    {
        var metrics = Captured.Metrics;
        return E2E.Electron.Tree.ProjectTree(
            ax ?? Captured.Ax,
            new DomSnapshot(Captured.Snapshot.Documents[0], Captured.Snapshot.Strings),
            new WindowGeometry(
                metrics.LayoutViewport.ClientWidth / metrics.CssLayoutViewport.ClientWidth,
                metrics.CssVisualViewport.PageX,
                metrics.CssVisualViewport.PageY,
                metrics.CssVisualViewport.ClientWidth,
                metrics.CssVisualViewport.ClientHeight
            ),
            Options(mode) with
            {
                Title = "Sign In",
                MaxNodes = maxNodes,
                Keep = keep,
            }
        );
    }

    public static List<SemanticNode> All(SemanticNode root) => [root, .. (root.Children ?? []).SelectMany(All)];

    public static SemanticNode Find(SemanticNode root, Func<SemanticNode, bool> predicate) =>
        All(root).FirstOrDefault(predicate) ?? throw new InvalidOperationException("no such node");

    /// <summary>A projection of a hand-written document, with <c>[root]</c> as the accessibility tree unless given one.</summary>
    public static SemanticNode ProjectRoot(
        SnapshotDocument document,
        IReadOnlyList<string> strings,
        ProjectionMode mode,
        IReadOnlyList<AXNode>? ax = null,
        string? baseUrl = null
    ) =>
        E2E
            .Electron.Tree.ProjectTree(
                ax ?? [RootAx()],
                new DomSnapshot(document, strings),
                PlainGeometry,
                Options(mode) with
                {
                    BaseUrl = baseUrl,
                }
            )
            .Root;

    /// <summary><c>{ nodeId: '1', ignored: false, role: { value: 'RootWebArea' }, backendDOMNodeId: 1 }</c>.</summary>
    public static AXNode RootAx(IReadOnlyList<string>? childIds = null) =>
        new()
        {
            NodeId = "1",
            Ignored = false,
            Role = new AXValue("RootWebArea"),
            BackendDOMNodeId = 1,
            ChildIds = childIds,
        };

    /// <summary>An accessibility node under the root: <c>{ nodeId, ignored: false, role, name, parentId: '1', backendDOMNodeId }</c>.</summary>
    public static AXNode Ax(int id, string role, string? name = null) =>
        new()
        {
            NodeId = id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Ignored = false,
            Role = new AXValue(role),
            Name = name is null ? null : new AXValue(name),
            ParentId = "1",
            BackendDOMNodeId = id,
        };

    /// <summary>The captured read, as <c>JSON.parse</c> gives it upstream.</summary>
    internal sealed record Capture(
        [property: JsonPropertyName("ax")] List<AXNode> Ax,
        [property: JsonPropertyName("snapshot")] CapturedSnapshot Snapshot,
        [property: JsonPropertyName("metrics")] Metrics Metrics
    );

    internal sealed record CapturedSnapshot(
        [property: JsonPropertyName("documents")] List<SnapshotDocument> Documents,
        [property: JsonPropertyName("strings")] List<string> Strings
    );

    internal sealed record Metrics(
        [property: JsonPropertyName("layoutViewport")] ViewportWidth LayoutViewport,
        [property: JsonPropertyName("cssLayoutViewport")] ViewportWidth CssLayoutViewport,
        [property: JsonPropertyName("cssVisualViewport")] VisualViewport CssVisualViewport
    );

    internal sealed record ViewportWidth([property: JsonPropertyName("clientWidth")] double ClientWidth);

    internal sealed record VisualViewport(
        [property: JsonPropertyName("pageX")] double PageX,
        [property: JsonPropertyName("pageY")] double PageY,
        [property: JsonPropertyName("clientWidth")] double ClientWidth,
        [property: JsonPropertyName("clientHeight")] double ClientHeight
    );
}
