// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Electron;

/// <summary>One window's raw read: the accessibility tree, the DOM snapshot of the same document, and its geometry. Upstream's <c>RawRead</c>.</summary>
/// <param name="Window">The window read.</param>
/// <param name="Ax">The accessibility tree.</param>
/// <param name="Dom">The DOM snapshot of the same document.</param>
/// <param name="Geometry">The window's geometry.</param>
/// <param name="Generation">Which of the page's documents was read.</param>
/// <param name="Title">The document's title.</param>
/// <param name="Url">The window's address.</param>
/// <param name="BaseUrl">What the document resolves its relative links against: its &lt;base href&gt;, else its URL.</param>
internal sealed record RawRead(
    AppWindow Window,
    IReadOnlyList<AXNode> Ax,
    DomSnapshot Dom,
    WindowGeometry Geometry,
    int Generation,
    string Title,
    string Url,
    string? BaseUrl
);

/// <summary>What a projection reads beside the window itself. Upstream's <c>ProjectionContext</c>.</summary>
/// <param name="TestIdAttribute">The attribute a test id is read from.</param>
/// <param name="Open">The app's open windows, for the snapshot's tabs.</param>
internal sealed record ProjectionContext(string TestIdAttribute, IReadOnlyList<AppWindow> Open);

/// <summary>
/// Reading a window and finding nodes in it: one accessibility tree and one DOM snapshot of the same document, projected by <see cref="Tree"/>.
/// Port of upstream's <c>locate.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Locate
{
    /// <summary>Reads the window: its accessibility tree and a DOM snapshot of the same document, with the geometry joining them. Upstream's <c>readWindow</c>.</summary>
    public static async Task<RawRead> ReadWindowAsync(DevTools devtools, AppWindow window)
    {
        var session = window.Page.Session;
        var generation = window.Page.Generation;
        // Read with the generation, so the URL is the one of the document the read describes: a navigation after the read cannot
        // give a tree the address of another document, which the publication check of a local file reads.
        var url = window.Page.Url();
        // Its three parts may come from either side of a navigation: only a read of one document is a read.
        var (tree, snapshot, metrics) = await InDocumentAsync(window, generation, async () =>
            {
                var ax = session.SendAsync("Accessibility.getFullAXTree");
                var dom = devtools.SnapshotAsync(window.Page);
                var layout = session.SendAsync("Page.getLayoutMetrics");
                await Task.WhenAll(ax, dom, layout).ConfigureAwait(false);
                return (
                    await ax.ConfigureAwait(false),
                    await dom.ConfigureAwait(false),
                    await layout.ConfigureAwait(false)
                );
            })
            .ConfigureAwait(false);
        // The address and the generation are two writes: a read that began between them has the address of another document.
        if (WithoutFragment(window.Page.Url()) != WithoutFragment(url))
        {
            throw ElectronErrors.Stale("the window navigated while it was read");
        }

        // The visual viewport's sizes are exact; the layout viewport's are whole pixels, which under a page zoom such as 1.5
        // give a scale a little off, and an error that grows down the document.
        var css = metrics.GetProperty("cssVisualViewport");
        var device = metrics.GetProperty("visualViewport");
        if (snapshot is null)
        {
            throw ElectronErrors.Stale("the window has no document yet");
        }

        var cssWidth = css.GetProperty("clientWidth").GetDouble();
        return new RawRead(
            window,
            tree.GetProperty("nodes").Deserialize<List<AXNode>>() ?? [],
            snapshot.Dom,
            new WindowGeometry(
                cssWidth > 0 ? device.GetProperty("clientWidth").GetDouble() / cssWidth : 1,
                css.GetProperty("pageX").GetDouble(),
                css.GetProperty("pageY").GetDouble(),
                cssWidth,
                css.GetProperty("clientHeight").GetDouble()
            ),
            generation,
            snapshot.Title,
            url,
            snapshot.BaseUrl
        );
    }

    private static string WithoutFragment(string url)
    {
        var hash = url.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? url : url[..hash];
    }

    /// <summary>
    /// Runs a read that belongs to one document of the window, the one of <paramref name="generation"/>. A navigation under it makes the
    /// read stale whether it then answers, with parts of two documents, or fails, in whatever way the document going away made it fail: the
    /// caller reads again. Upstream's <c>inDocument</c>.
    /// </summary>
    public static async Task<T> InDocumentAsync<T>(AppWindow window, int generation, Func<Task<T>> read)
    {
        bool Moved() => window.Page.Generation != generation;
        T result;
        try
        {
            result = await read().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A read that failed as its document went away is stale, whatever the failure.
        catch (Exception cause) when (Moved() && cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            throw ElectronErrors.Stale("the window loaded another document while it was read", cause);
        }

        if (Moved())
        {
            throw ElectronErrors.Stale("the window loaded another document while it was read");
        }

        return result;
    }

    /// <inheritdoc cref="InDocumentAsync{T}(AppWindow, int, Func{Task{T}})"/>
    public static Task InDocumentAsync(AppWindow window, int generation, Func<Task> read) =>
        InDocumentAsync(window, generation, async () =>
        {
            await read().ConfigureAwait(false);
            return true;
        });

    /// <summary>
    /// Projects a read into the snapshot the harness receives; <paramref name="keep"/> holds elements a selector matched, kept where the tree
    /// leaves them out. Upstream's <c>projectRead</c>.
    /// </summary>
    public static EngineSnapshot ProjectRead(
        RawRead raw,
        ProjectionMode mode,
        ProjectionContext context,
        IReadOnlySet<int>? keep = null
    )
    {
        var projection = Tree.ProjectTree(
            raw.Ax,
            raw.Dom,
            raw.Geometry,
            new ProjectionOptions
            {
                Mode = mode,
                Keep = keep,
                TestIdAttribute = context.TestIdAttribute,
                IdOf = backendNodeId => Windows.NodeId(raw.Window, raw.Generation, backendNodeId),
                RootId = Windows.RootId,
                // A link reads as the page resolves it: against its <base href> when it has one.
                BaseUrl = raw.BaseUrl ?? raw.Url,
                Title = raw.Title == "" ? null : raw.Title,
            }
        );
        var active = context.Open.ToList().IndexOf(raw.Window);
        return new EngineSnapshot(
            projection.Root,
            new ViewportSize { Width = (int)raw.Geometry.Width, Height = (int)raw.Geometry.Height }
        )
        {
            Location = raw.Url,
            Truncated = projection.Truncated,
            Tabs = context.Open.Count > 1 && active >= 0 ? new EngineTabs(context.Open.Count, active) : null,
        };
    }

    /// <summary>
    /// Finds the nodes a locator expression matches in one read. The selectors the expression holds are queried first, over the page's own
    /// DOM; the elements they match stay in the tree even where Chromium's tree leaves them out. Upstream's <c>locateIn</c>.
    /// </summary>
    public static async Task<IReadOnlyList<SemanticNode>> LocateInAsync(
        DevTools devtools,
        RawRead raw,
        LocatorExpression expression,
        ProjectionContext context
    )
    {
        ArgumentNullException.ThrowIfNull(devtools);
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(expression);
        var window = raw.Window;
        var selected = new Dictionary<string, IReadOnlySet<int>>(StringComparer.Ordinal);
        await InDocumentAsync(window, raw.Generation, async () =>
            {
                foreach (var selector in ExpressionResolution.ExpressionSelectors(expression))
                {
                    selected[selector] = await devtools
                        .QuerySelectorAllAsync(window.Page, selector)
                        .ConfigureAwait(false);
                }
            })
            .ConfigureAwait(false);
        var keep = selected.Values.SelectMany(static ids => ids).ToHashSet();
        var root = ProjectRead(raw, ProjectionMode.Node, context, keep).Root;
        // The hook answers in document order, as `querySelectorAll` does; `aria-owns` can put the tree in another one.
        var domOrder = keep.ToDictionary(
            backendNodeId => Windows.NodeId(window, raw.Generation, backendNodeId),
            backendNodeId => raw.Dom.Element(backendNodeId)?.Index ?? int.MaxValue,
            StringComparer.Ordinal
        );
        int Position(SemanticNode node) => domOrder.GetValueOrDefault(node.Ref.Id, int.MaxValue);
        return ExpressionResolution.ResolveExpression(
            expression,
            [root],
            new ResolveExpressionOptions
            {
                // The tree carries every element's text, so a text query reads it alone, as web() does.
                TextQuery = TextQuery.Text,
                Selector = (selector, candidates) =>
                {
                    var ids = selected.TryGetValue(selector, out var found)
                        ? found
                            .Select(backendNodeId => Windows.NodeId(window, raw.Generation, backendNodeId))
                            .ToHashSet(StringComparer.Ordinal)
                        : [];
                    return candidates.Where(node => ids.Contains(node.Ref.Id)).OrderBy(Position).ToList();
                },
            }
        );
    }
}
