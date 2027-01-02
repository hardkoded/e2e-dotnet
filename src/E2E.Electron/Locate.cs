// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Electron;

/// <summary>One window's read: its document as the reader answered it, built into the tree. Upstream's <c>WindowRead</c>.</summary>
/// <param name="Window">The window read.</param>
/// <param name="Generation">Which of the page's documents was read.</param>
/// <param name="Root">The tree the reader's nodes were built into.</param>
/// <param name="Truncated">Whether the read stopped at its node cap.</param>
/// <param name="Url">The window's address.</param>
/// <param name="Viewport">The window's inner size, in CSS pixels.</param>
internal record WindowRead(
    AppWindow Window,
    int Generation,
    SemanticNode Root,
    bool Truncated,
    string Url,
    ViewportSize Viewport
);

/// <summary>A locator's read of a window: every element, and what the expression's selectors matched among them.</summary>
/// <param name="Read">The read of every element.</param>
/// <param name="Selected">The node ids each selector matched, by selector; the tree gives their order.</param>
/// <param name="Labels">The labels the reader found for each labelled node, by node id, for label queries to match.</param>
/// <param name="AriaReads">The strict ARIA role, name, level, and own states a role query reads a node by when they differ from the observation's, by node id.</param>
/// <param name="Valued">The elements that show a value of their own, which alone a display-value query matches; empty unless the read asked.</param>
/// <param name="AriaHidden">The ids of the nodes under <c>aria-hidden</c>.</param>
/// <param name="RoleHidden">The ids of the nodes a role query leaves out as hidden.</param>
/// <param name="Mixed">The ids of the nodes whose <c>checked</c> or <c>pressed</c> state is mixed.</param>
/// <param name="Screen">The observation of the same document, read in the same call, when the read asked for one.</param>
internal sealed record LocateRead(
    WindowRead Read,
    IReadOnlyDictionary<string, IReadOnlySet<string>> Selected,
    IReadOnlySet<string> AriaHidden,
    IReadOnlySet<string> RoleHidden,
    IReadOnlySet<string> Mixed,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Labels,
    IReadOnlyDictionary<string, RawAriaRead> AriaReads,
    IReadOnlySet<string> Valued,
    WindowRead? Screen
);

/// <summary>What one locate answered: the nodes, and the observation it resolved on when the call asked for one. Upstream's anonymous <c>{ nodes, screen }</c>.</summary>
/// <param name="Nodes">The nodes the expression matched.</param>
/// <param name="Screen">The observation the locate resolved on, for the trace.</param>
internal sealed record Located(IReadOnlyList<SemanticNode> Nodes, WindowRead? Screen);

/// <summary>What a read needs beside the window itself. Upstream's <c>ReadContext</c>.</summary>
/// <param name="TestIdAttribute">The attribute a test id is read from.</param>
/// <param name="Open">The app's open windows, for the snapshot's tabs.</param>
internal sealed record ReadContext(string TestIdAttribute, IReadOnlyList<AppWindow> Open);

/// <summary><c>tree</c> is the observation for a model; <c>all</c> is every element as a locator reads it. Upstream's <c>ReadMode</c>.</summary>
internal enum ReadMode
{
    Tree,
    All,
}

/// <summary>
/// Reading a window and finding nodes in it: one in-page read of the window's document by the reader the web engines use, built into the
/// contract's tree by the same projection. <see cref="ReadWindowAsync"/> reads the observation projection; <see cref="LocateInAsync"/>
/// reads candidates with the single-node projection, queries the expression's selectors in the same pass, and resolves the expression
/// over that tree with the resolver. Port of upstream's <c>locate.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Locate
{
    /// <summary>The most nodes one observation lists, as the web engines cap it. Upstream's <c>MAX_OBSERVED_NODES</c>.</summary>
    private const int MaxObservedNodes = ObservationLimits.Nodes;

    /// <summary>The most elements one locate reads. Upstream's <c>MAX_LOCATE_NODES</c>.</summary>
    private const int MaxLocateNodes = 50_000;

    /// <summary>Reads the window's document once. Upstream's <c>readWindow</c>.</summary>
    public static async Task<WindowRead> ReadWindowAsync(
        DevTools devtools,
        AppWindow window,
        ReadMode mode,
        ReadContext context
    )
    {
        ArgumentNullException.ThrowIfNull(devtools);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(context);
        if (mode == ReadMode.All)
        {
            return (await ReadAllAsync(devtools, window, context, null, false, false).ConfigureAwait(false)).Read;
        }

        var page = window.Page;
        var generation = page.Generation;
        var answer = await InDocumentAsync(window, generation, () =>
                devtools.ReadAsync(page, ReadOptions(context, TreeMode(page)), [])
            )
            .ConfigureAwait(false);
        return Built(window, generation, answer, answer, true);
    }

    /// <summary>Only simple queries and their indices can discard unrelated elements before resolution. Upstream's <c>filterFor</c>.</summary>
    private static AllCandidateFilter? FilterFor(LocatorExpression? expression)
    {
        if (expression is null)
        {
            return null;
        }

        var core = expression;
        while (core.Kind == "index")
        {
            core = core.Source!;
        }

        if (core.Kind == "custom" && core.Type == SelectorType && core.Source is null && core.Parent is null)
        {
            return new AllCandidateFilter("keep");
        }

        // .NET-only: a role query that asks for hidden nodes needs the full tree too.
        if (core.Parent is not null || expression.IncludeHidden || core.IncludeHidden)
        {
            return null;
        }

        return core.Kind switch
        {
            "testid" => new AllCandidateFilter("testId"),
            "label" => new AllCandidateFilter("label"),
            "placeholder" => new AllCandidateFilter("placeholder"),
            "displayValue" => new AllCandidateFilter("displayValue"),
            "role" when core.Role is { Length: > 0 } role => new AllCandidateFilter("role", role),
            _ => null,
        };
    }

    /// <summary>
    /// Reads the window's document, and queries the expression's selectors in the same pass. <paramref name="withScreen"/>
    /// reads the observation too, in the same call: a trace shows the screen a locator resolved on as a model would be shown it, not every
    /// element with the attributes an observation leaves out. Upstream's <c>readAll</c>.
    /// </summary>
    private static async Task<LocateRead> ReadAllAsync(
        DevTools devtools,
        AppWindow window,
        ReadContext context,
        LocatorExpression? expression,
        bool withScreen,
        bool valued
    )
    {
        var filter = FilterFor(expression);
        var page = window.Page;
        var generation = page.Generation;
        var answer = await InDocumentAsync(window, generation, () =>
                devtools.ReadAsync(
                    page,
                    ReadOptions(
                        context,
                        new ReadModeOptions(
                            "all",
                            MaxLocateNodes,
                            page.ReserveIds(MaxLocateNodes),
                            Filter: filter,
                            CountSkipped: filter is null ? null : true
                        ),
                        withScreen ? TreeMode(page) : null
                    ) with
                    {
                        Valued = valued,
                    },
                    expression is null ? [] : ExpressionSelectors(expression)
                )
            )
            .ConfigureAwait(false);
        if (answer.Invalid.FirstOrDefault() is { Key: not null } invalid)
        {
            throw new TestException(
                "INVALID_LOCATOR",
                $"{JsonSerializer.Serialize(invalid.Key)} is not a CSS selector: {invalid.Value}"
            );
        }

        if (expression is not null && answer.Truncated)
        {
            // A read cut at its node cap can leave a match out, so neither no match nor the last of several is what the window holds: the
            // locator reads again until its deadline.
            throw ElectronErrors.Stale(
                $"the window was read only in part (more than {MaxLocateNodes} elements), so its matches may not be all of them"
            );
        }

        var read = Built(window, generation, answer, answer, false);
        string IdOf(string id) => Windows.NodeId(window, generation, id);
        return new LocateRead(
            read,
            answer.Selected.ToDictionary(
                entry => entry.Key,
                entry => (IReadOnlySet<string>)entry.Value.Select(IdOf).ToHashSet(StringComparer.Ordinal),
                StringComparer.Ordinal
            ),
            answer
                .Ids.Where((_, index) => index < answer.Nodes.Count && answer.Nodes[index].AriaHidden)
                .Select(IdOf)
                .ToHashSet(StringComparer.Ordinal),
            answer
                .Ids.Where((_, index) => index < answer.Nodes.Count && answer.Nodes[index].RoleHidden)
                .Select(IdOf)
                .ToHashSet(StringComparer.Ordinal),
            answer
                .Ids.Where((_, index) => index < answer.Nodes.Count && answer.Nodes[index].Mixed)
                .Select(IdOf)
                .ToHashSet(StringComparer.Ordinal),
            // The labels the reader found for each labelled node, for label queries to match.
            LabelsOf(answer, IdOf),
            AriaReadsOf(answer, IdOf),
            (answer.Valued ?? []).Select(IdOf).ToHashSet(StringComparer.Ordinal),
            answer.Screen is null ? null : Built(window, generation, answer, answer.Screen, true)
        );
    }

    private static PageReadOptions ReadOptions(
        ReadContext context,
        ReadModeOptions mode,
        ReadModeOptions? screen = null
    ) =>
        new()
        {
            TestIdAttribute = context.TestIdAttribute,
            SecureFieldSelector = ReadNode.SecureFieldSelector,
            Mode = mode,
            Screen = screen,
        };

    private static ReadModeOptions TreeMode(PageTarget page) =>
        new(
            "tree",
            MaxObservedNodes,
            page.ReserveIds(MaxObservedNodes),
            ObservationLimits.Name,
            ObservationLimits.Text
        );

    /// <summary>
    /// One projection of a read, built into the tree. An observation's root is the window, under the id every window's root has and by the
    /// window's title; a locator's is the document's element, a node like any other. Upstream's <c>built</c>.
    /// </summary>
    private static Dictionary<string, IReadOnlyList<string>> LabelsOf(PageRead answer, Func<string, string> idOf)
    {
        var labels = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        for (var index = 0; index < answer.Ids.Count && index < answer.Nodes.Count; index++)
        {
            if (answer.Nodes[index].Labels is { } found)
            {
                labels[idOf(answer.Ids[index])] = found;
            }
        }

        return labels;
    }

    private static Dictionary<string, RawAriaRead> AriaReadsOf(PageRead answer, Func<string, string> idOf)
    {
        var reads = new Dictionary<string, RawAriaRead>(StringComparer.Ordinal);
        for (var index = 0; index < answer.Ids.Count && index < answer.Nodes.Count; index++)
        {
            if (answer.Nodes[index].AriaRead is { } read)
            {
                reads[idOf(answer.Ids[index])] = read;
            }
        }

        return reads;
    }

    private static WindowRead Built(AppWindow window, int generation, PageRead answer, PageNodes part, bool observation)
    {
        if (part.Ids.Count != part.Nodes.Count || part.Nodes.Count == 0)
        {
            throw ElectronErrors.Stale("the window has no document yet");
        }

        var tree = ProjectTree.AssembleTree(
            part.Nodes,
            part.Ids.Select(
                    (id, index) => observation && index == 0 ? Windows.RootId : Windows.NodeId(window, generation, id)
                )
                .ToList(),
            []
        );
        return new WindowRead(
            window,
            generation,
            observation && answer.Title != "" ? tree with { Name = Cut(answer.Title, ObservationLimits.Name) } : tree,
            part.Truncated,
            window.Page.Url(),
            new ViewportSize { Width = (int)answer.Viewport.Width, Height = (int)answer.Viewport.Height }
        );
    }

    private static string Cut(string text, int limit) => text.Length <= limit ? text : text[..limit];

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

    /// <summary>A read as the snapshot the harness receives. Upstream's <c>snapshotOf</c>.</summary>
    public static EngineSnapshot SnapshotOf(WindowRead read, ReadContext context)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(context);
        var active = context.Open.ToList().IndexOf(read.Window);
        return new EngineSnapshot(read.Root, read.Viewport)
        {
            Location = read.Url,
            Truncated = read.Truncated,
            Tabs = context.Open.Count > 1 && active >= 0 ? new EngineTabs(context.Open.Count, active) : null,
        };
    }

    /// <summary>The <c>custom</c> locator node of a CSS selector, what <c>screen.locator()</c> makes. Upstream's <c>SELECTOR_TYPE</c>.</summary>
    internal const string SelectorType = "selector";

    /// <summary>The <c>custom</c> node type of a role query answered in advance by the strict role read. Upstream's <c>ROLE_MARK</c>.</summary>
    private const string RoleMark = "\0role";

    /// <summary>The <c>custom</c> node type that keeps a display-value query to the elements that show a value. Upstream's <c>VALUED_TYPE</c>.</summary>
    private const string ValuedType = "\0valued";

    /// <summary>
    /// Wraps each display-value query so it matches only an element that shows a value of its own, not a label read as its control. Upstream's
    /// <c>markDisplayValues</c>.
    /// </summary>
    private static LocatorExpression MarkDisplayValues(LocatorExpression expression)
    {
        LocatorExpression? Mark(LocatorExpression? part) => part is null ? null : MarkDisplayValues(part);

        if (expression.Kind == "displayValue")
        {
            return new LocatorExpression
            {
                Kind = "custom",
                Type = ValuedType,
                Source = expression with { Parent = null },
                Parent = Mark(expression.Parent),
            };
        }

        return expression with
        {
            Parent = Mark(expression.Parent),
            Source = Mark(expression.Source),
            Has = Mark(expression.Has),
            HasNot = Mark(expression.HasNot),
            Left = Mark(expression.Left),
            Right = Mark(expression.Right),
        };
    }

    /// <summary>Whether an expression holds a display-value query at any depth. .NET-only: upstream compares the marked expression with its source.</summary>
    private static bool HasDisplayValueQuery(LocatorExpression part) =>
        part.Kind == "displayValue"
        || new[] { part.Parent, part.Source, part.Has, part.HasNot, part.Left, part.Right }.Any(inner =>
            inner is not null && HasDisplayValueQuery(inner)
        );

    /// <summary>A CSS selector as a locator expression node. Upstream's <c>selectorExpression</c>.</summary>
    public static LocatorExpression SelectorExpression(string selector) =>
        new()
        {
            Kind = "custom",
            Type = SelectorType,
            CustomValue = selector,
        };

    /// <summary>Every CSS selector an expression holds, at any depth, once each: what one read queries in the page. Upstream's <c>expressionSelectors</c>.</summary>
    private static List<string> ExpressionSelectors(LocatorExpression expression)
    {
        var found = new List<string>();

        void Walk(LocatorExpression node)
        {
            if (
                node.Kind == "custom"
                && node.Type == SelectorType
                && node.CustomValue?.AsString() is { } selector
                && !found.Contains(selector)
            )
            {
                found.Add(selector);
            }

            foreach (var inner in new[] { node.Parent, node.Source, node.Has, node.HasNot, node.Left, node.Right })
            {
                if (inner is not null)
                {
                    Walk(inner);
                }
            }
        }

        Walk(expression);
        return found;
    }

    /// <summary>Whether an expression holds a role query at any depth. Upstream's <c>hasRoleQuery</c>.</summary>
    private static bool HasRoleQuery(LocatorExpression part) =>
        part.Kind switch
        {
            "filter" => HasRoleQuery(part.Source!)
                || (part.Has is not null && HasRoleQuery(part.Has))
                || (part.HasNot is not null && HasRoleQuery(part.HasNot)),
            "index" => HasRoleQuery(part.Source!),
            "union" => HasRoleQuery(part.Left!) || HasRoleQuery(part.Right!),
            "custom" => (part.Source is not null && HasRoleQuery(part.Source))
                || (part.Parent is not null && HasRoleQuery(part.Parent)),
            _ => part.Kind == "role" || (part.Parent is not null && HasRoleQuery(part.Parent)),
        };

    /// <summary>
    /// Resolves a locator expression in a window: candidates read once, every selector of the expression queried in the same pass, and
    /// the resolver answering over that tree. <c>Screen</c> is the observation it resolved on, for the trace, when
    /// <paramref name="withScreen"/> asked for it. Upstream's <c>locateIn</c>.
    /// </summary>
    public static async Task<Located> LocateInAsync(
        DevTools devtools,
        AppWindow window,
        LocatorExpression expression,
        ReadContext context,
        bool withScreen = false
    )
    {
        ArgumentNullException.ThrowIfNull(devtools);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(context);
        var valued = HasDisplayValueQuery(expression);
        var located = await ReadAllAsync(devtools, window, context, expression, withScreen, valued)
            .ConfigureAwait(false);
        var roleMarks = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var options = new ResolveExpressionOptions
        {
            // The tree carries every element's text, so a text query reads it alone, as web() does.
            TextQuery = TextQuery.Text,
            OffTree = node => located.AriaHidden.Contains(node.Ref.Id),
            Mixed = node => located.Mixed.Contains(node.Ref.Id),
            RoleHidden = node => located.RoleHidden.Contains(node.Ref.Id),
            Labels = node => located.Labels.GetValueOrDefault(node.Ref.Id),
            // In the tree's order, which a role query answers in too, so `nth()` picks the same element in both.
            Custom = (node, candidates, resolve) =>
            {
                if (node.Type == ValuedType && node.Source is not null)
                {
                    return resolve(node.Source).Where(candidate => located.Valued.Contains(candidate.Ref.Id)).ToList();
                }

                if (node.Type == RoleMark && node.CustomValue?.AsString() is { } mark)
                {
                    return roleMarks.TryGetValue(mark, out var marked)
                        ? candidates.Where(candidate => marked.Contains(candidate.Ref.Id)).ToList()
                        : [];
                }

                if (node.Type != SelectorType || node.CustomValue?.AsString() is not { } selector)
                {
                    throw new EngineException(
                        "UNSUPPORTED_CAPABILITY",
                        $"an electron() target resolves no custom locator of type {System.Text.Json.JsonSerializer.Serialize(node.Type)}",
                        retryable: false
                    );
                }

                return located.Selected.TryGetValue(selector, out var matched)
                    ? candidates.Where(candidate => matched.Contains(candidate.Ref.Id)).ToList()
                    : [];
            },
        };
        var resolved = valued ? MarkDisplayValues(expression) : expression;
        if (located.AriaReads.Count > 0 && HasRoleQuery(expression))
        {
            // A role query reads the strict ARIA role, name, and level the reader marked, as the web's role selector does.
            var roleById = new Dictionary<string, SemanticNode>(StringComparer.Ordinal);
            SemanticNode Adjust(SemanticNode node)
            {
                var children = node.Children?.Select(Adjust).ToList();
                var adjusted = node;
                if (located.AriaReads.TryGetValue(node.Ref.Id, out var aria))
                {
                    adjusted = node with { Role = aria.Role, Name = aria.Name, Level = aria.Level };
                    if (aria.States is { } own)
                    {
                        adjusted = adjusted with
                        {
                            States = (node.States ?? new SemanticNodeStates()) with
                            {
                                Disabled = own.Disabled,
                                Checked = own.Checked,
                            },
                        };
                    }
                }

                if (children is not null)
                {
                    adjusted = adjusted with { Children = children };
                }

                roleById[adjusted.Ref.Id] = adjusted;
                return adjusted;
            }

            Adjust(located.Read.Root);
            LocatorExpression Mark(HashSet<string> ids)
            {
                var key = roleMarks.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                roleMarks[key] = ids;
                return new LocatorExpression
                {
                    Kind = "custom",
                    Type = RoleMark,
                    CustomValue = key,
                };
            }

            LocatorExpression RewriteRoles(LocatorExpression part, IReadOnlyList<SemanticNode> roots)
            {
                switch (part.Kind)
                {
                    case "union":
                        return part with
                        {
                            Left = RewriteRoles(part.Left!, roots),
                            Right = RewriteRoles(part.Right!, roots),
                        };
                    case "index":
                        return part with { Source = RewriteRoles(part.Source!, roots) };
                    case "custom":
                        return part with
                        {
                            Source = part.Source is null ? null : RewriteRoles(part.Source, roots),
                            Parent = part.Parent is null ? null : RewriteRoles(part.Parent, roots),
                        };
                    case "filter":
                    {
                        var source = RewriteRoles(part.Source!, roots);
                        var hasRole = part.Has is not null && HasRoleQuery(part.Has);
                        var hasNotRole = part.HasNot is not null && HasRoleQuery(part.HasNot);
                        if (!hasRole && !hasNotRole)
                        {
                            return part with { Source = source };
                        }

                        var textFiltered =
                            part.HasText is null && part.HasNotText is null
                                ? source
                                : part with
                                {
                                    Source = source,
                                    Has = null,
                                    HasNot = null,
                                };
                        var ids = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var candidate in ExpressionResolution.ResolveExpression(textFiltered, roots, options))
                        {
                            var children = candidate.Children ?? [];
                            if (
                                part.Has is not null
                                && ExpressionResolution
                                    .ResolveExpression(RewriteRoles(part.Has, children), children, options)
                                    .Count == 0
                            )
                            {
                                continue;
                            }

                            if (
                                part.HasNot is not null
                                && ExpressionResolution
                                    .ResolveExpression(RewriteRoles(part.HasNot, children), children, options)
                                    .Count > 0
                            )
                            {
                                continue;
                            }

                            ids.Add(candidate.Ref.Id);
                        }

                        return Mark(ids);
                    }

                    default:
                    {
                        if (part.Kind != "role")
                        {
                            return part.Parent is null ? part : part with { Parent = RewriteRoles(part.Parent, roots) };
                        }

                        if (part.Parent is null)
                        {
                            var roleRoots = roots
                                .Select(root => roleById.GetValueOrDefault(root.Ref.Id, root))
                                .ToList();
                            return Mark(
                                ExpressionResolution
                                    .ResolveExpression(part, roleRoots, options)
                                    .Select(node => node.Ref.Id)
                                    .ToHashSet(StringComparer.Ordinal)
                            );
                        }

                        var scopes = ExpressionResolution.ResolveExpression(
                            RewriteRoles(part.Parent, roots),
                            roots,
                            options
                        );
                        var matched = new HashSet<string>(StringComparer.Ordinal);
                        var bare = part with { Parent = null };
                        foreach (var scope in scopes)
                        {
                            var roleScope = roleById.GetValueOrDefault(scope.Ref.Id, scope);
                            foreach (
                                var match in ExpressionResolution.ResolveExpression(
                                    bare,
                                    roleScope.Children ?? [],
                                    options
                                )
                            )
                            {
                                matched.Add(match.Ref.Id);
                            }
                        }

                        return Mark(matched);
                    }
                }
            }

            resolved = RewriteRoles(resolved, [located.Read.Root]);
        }

        var nodes = ExpressionResolution.ResolveExpression(resolved, [located.Read.Root], options);
        return new Located(nodes, located.Screen);
    }
}
