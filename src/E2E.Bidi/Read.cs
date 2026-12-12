// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;

namespace E2E.Bidi;

/// <summary>What a read needs beside the tab. Upstream's <c>ReadContext</c>.</summary>
/// <param name="TestIdAttribute">The attribute a test id is read from.</param>
/// <param name="Site">The app's site; a frame off it stays a boundary node in an observation. Null admits no child frame but blank ones.</param>
/// <param name="Base64Transfer">Whether a read with non-ASCII text crosses the protocol as base64 (<see cref="E2E.Engine.JsonTransfer.PrefersBase64Transfer"/>).</param>
/// <param name="ReserveIds">Reserves <c>count</c> ids for a read and returns the first.</param>
internal sealed record ReadContext(
    string TestIdAttribute,
    string? Site,
    bool Base64Transfer,
    Func<int, long> ReserveIds
);

/// <summary>What one locate answered: the nodes, and the observation it resolved on. Upstream's anonymous <c>{ nodes, screen }</c>.</summary>
/// <param name="Nodes">The nodes the expression matched.</param>
/// <param name="Screen">The observation the locate resolved on, for the trace.</param>
internal sealed record TabLocated(IReadOnlyList<SemanticNode> Nodes, EngineSnapshot Screen);

/// <summary>
/// Reading a tab: one in-page read per document, the tab's and each frame's it enters, stitched into one tree whose boxes are all in the tab's
/// viewport, by the projection the web engine uses. <see cref="ObserveTabAsync"/> reads the observation projection and enters frames on the
/// app's site; <see cref="LocateInTabAsync"/> reads every element with the single-node projection and resolves the expression over that tree
/// with core's resolver, entering a frame only for a <c>frame</c> expression. The engine's two kinds of <c>custom</c> locator node are
/// <c>selector</c> (a CSS or XPath selector, <c>value</c> its text) and <c>frame</c> (the query <c>source</c> inside the iframe <c>value</c>
/// selects). Port of upstream's <c>packages/bidi/src/read.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Read
{
    /// <summary>The most nodes one observation lists, across its documents, as the web engine caps it. Upstream's <c>MAX_OBSERVED_NODES</c>.</summary>
    private const int MaxObservedNodes = ObservationLimits.Nodes;

    /// <summary>The most elements one locate reads, across its documents. Upstream's <c>MAX_LOCATE_NODES</c>.</summary>
    private const int MaxLocateNodes = 50_000;

    /// <summary>A selector name no page selector can be: it stands for one <c>frame</c> part's matches. Upstream's <c>FRAME_MARK</c>.</summary>
    private const string FrameMark = "\u0000frame:";

    /// <summary>Reads the tab for an observation. Upstream's <c>observeTab</c>.</summary>
    public static async Task<EngineSnapshot> ObserveTabAsync(
        Tab tab,
        ReadContext context,
        DateTimeOffset deadline,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(context);
        var read = await CaptureAsync(
                new Walk(tab, context, "tree", true, [], deadline),
                tab.Context,
                [],
                MaxObservedNodes,
                cancellationToken
            )
            .ConfigureAwait(false);
        return SnapshotOf(read);
    }

    /// <summary>
    /// Resolves an expression in the tab. Every element is read once, every selector queried in the same pass, and core's resolver answers
    /// over that tree. A <c>frame</c> part is resolved first, by finding its iframes and resolving its source among their documents' nodes,
    /// and stands in the expression as a selector whose matches are those nodes. Upstream's <c>locateInTab</c>.
    /// </summary>
    public static async Task<TabLocated> LocateInTabAsync(
        Tab tab,
        ReadContext context,
        LocatorExpression expression,
        DateTimeOffset deadline,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(expression);
        var framed = HasFrame(expression);
        if (framed)
        {
            FramesAlong(expression);
        }

        var selectors = SelectorsOf(expression, []).ToList();
        var read = await CaptureAsync(
                new Walk(tab, context, "all", framed, selectors, deadline),
                tab.Context,
                [],
                MaxLocateNodes,
                cancellationToken
            )
            .ConfigureAwait(false);
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        var byId = new Dictionary<string, SemanticNode>(StringComparer.Ordinal);

        void Index(SemanticNode node)
        {
            order[node.Ref.Id] = order.Count;
            byId[node.Ref.Id] = node;
            foreach (var child in node.Children ?? [])
            {
                Index(child);
            }
        }

        Index(read.Tree);
        bool OffTree(SemanticNode node) => read.AriaHidden.Contains(node.Ref.Id);
        IReadOnlyList<string>? Labels(SemanticNode node) => read.Labels.GetValueOrDefault(node.Ref.Id);
        var answers = new Dictionary<string, HashSet<string>>(read.Selected, StringComparer.Ordinal);
        int Position(SemanticNode node) => order.GetValueOrDefault(node.Ref.Id, int.MaxValue);

        // A selector's matches among candidates, in document order. A selector the test wrote answers within one document, scope, as a page
        // query does: never in a frame's document inside it. A frame mark carries the matches already resolved in its frame.
        CustomResolver AnswerIn(string scope) =>
            (part, candidates, _) =>
            {
                var node = BidiNodeOf(part);

                // Every frame part was rewritten into a mark before the resolver runs.
                if (node.Kind == "frame")
                {
                    throw BidiErrors.Unsupported("a frame locator resolves only through the frames it names");
                }

                if (!answers.TryGetValue(node.Selector, out var ids))
                {
                    return [];
                }

                var marked = node.Selector.StartsWith(FrameMark, StringComparison.Ordinal);
                return candidates
                    .Where(each =>
                        ids.Contains(each.Ref.Id) && (marked || read.DocumentOf.GetValueOrDefault(each.Ref.Id) == scope)
                    )
                    .OrderBy(Position)
                    .ToList();
            };

        var frames = 0;
        var pruned = new Dictionary<string, IReadOnlyList<SemanticNode>>(StringComparer.Ordinal);

        // The nodes of one document only: its tree with every frame's document inside it cut away, as a query of that document sees it.
        IReadOnlyList<SemanticNode> DocumentRoots(string scope, IReadOnlyList<SemanticNode> roots)
        {
            if (pruned.TryGetValue(scope, out var known))
            {
                return known;
            }

            SemanticNode Prune(SemanticNode node) =>
                node.Children is null
                    ? node
                    : node with
                    {
                        Children = node
                            .Children.Where(child => read.DocumentOf.GetValueOrDefault(child.Ref.Id) == scope)
                            .Select(Prune)
                            .ToList(),
                    };

            var made = roots.Select(Prune).ToList();
            pruned[scope] = made;
            return made;
        }

        // The document each mark's matches are in.
        var markDocuments = new Dictionary<string, string>(StringComparer.Ordinal);

        // Replaces a part by a mark carrying its matches, which are in document.
        LocatorExpression MarkOf(IReadOnlyList<SemanticNode> matched, string document)
        {
            frames += 1;
            var mark = $"{FrameMark}{frames}";
            answers[mark] = matched.Select(node => node.Ref.Id).ToHashSet(StringComparer.Ordinal);
            markDocuments[mark] = document;
            return SelectorNode(mark);
        }

        // The document a rewritten part's matches are in, when a mark at its base says: a locator built on a frame's matches (getByRole on it,
        // a filter of it) reads that frame's document. Null for a part of the document it sits in, and for a union whose sides are in two documents.
        string? DocumentIn(LocatorExpression part)
        {
            switch (part.Kind)
            {
                case "custom":
                    return part.CustomValue?.AsString() is { } value && markDocuments.TryGetValue(value, out var marked)
                        ? marked
                        : null;
                case "filter" or "index":
                    return DocumentIn(part.Source!);
                case "union":
                    var left = DocumentIn(part.Left!);
                    return left == DocumentIn(part.Right!) ? left : null;
                default:
                    return null;
            }
        }

        // Whether a rewritten part joins matches of two documents: no one document can answer a query or filter built on it.
        bool SpansDocuments(LocatorExpression part, string scope) =>
            part.Kind switch
            {
                "union" => (DocumentIn(part.Left!) ?? scope) != (DocumentIn(part.Right!) ?? scope)
                    || SpansDocuments(part.Left!, scope)
                    || SpansDocuments(part.Right!, scope),
                "filter" or "index" => SpansDocuments(part.Source!, scope),
                _ => false,
            };

        // Refuses a query or filter on a union of locators in different frames, which Playwright refuses too.
        void OneDocument(LocatorExpression part, string scope)
        {
            if (SpansDocuments(part, scope))
            {
                throw BidiErrors.Unsupported(
                    "a locator chained from or() of locators in different frames cannot be resolved: build it in each frame"
                );
            }
        }

        var scopeRoots = new Dictionary<string, IReadOnlyList<SemanticNode>>(StringComparer.Ordinal)
        {
            [tab.Context] = [read.Tree],
        };

        IReadOnlyList<SemanticNode> Resolve(
            LocatorExpression part,
            IReadOnlyList<SemanticNode> roots,
            string document
        ) =>
            ExpressionResolution.ResolveExpression(
                part,
                roots,
                new ResolveExpressionOptions
                {
                    TextQuery = TextQuery.Text,
                    OffTree = OffTree,
                    Labels = Labels,
                    Custom = AnswerIn(document),
                }
            );

        // Rewrites each frame part into a marked selector whose matches are its source's, resolved in the iframe's document.
        LocatorExpression Rewrite(LocatorExpression part, string scope)
        {
            switch (part.Kind)
            {
                case "custom":
                {
                    var node = BidiNodeOf(part);
                    if (node.Kind == "selector")
                    {
                        if (node.Scope is null)
                        {
                            return part;
                        }

                        // Scoped, a selector answers as a query does: in the document its scope's matches are in.
                        var within = Rewrite(node.Scope, scope);
                        OneDocument(within, scope);
                        var document = DocumentIn(within) ?? scope;
                        return MarkOf(
                            Resolve(
                                part with
                                {
                                    Parent = within,
                                },
                                DocumentRoots(document, scopeRoots.GetValueOrDefault(document) ?? []),
                                document
                            ),
                            document
                        );
                    }

                    var iframes = answers
                        .GetValueOrDefault(node.Selector)
                        ?.Where(id =>
                            read.DocumentOf.GetValueOrDefault(id) == scope
                            && byId.GetValueOrDefault(id)?.Role != "document"
                        )
                        .ToList()
                        ?? [];
                    if (iframes.Count == 0)
                    {
                        throw new EngineException(
                            EngineErrorCodes.FrameNotFound,
                            $"no frame matches {System.Text.Json.JsonSerializer.Serialize(node.Selector)}",
                            retryable: true
                        );
                    }

                    if (iframes.Count > 1)
                    {
                        throw new EngineException(
                            EngineErrorCodes.FrameAmbiguous,
                            $"{iframes.Count} frames match {System.Text.Json.JsonSerializer.Serialize(node.Selector)}",
                            retryable: false
                        );
                    }

                    var iframe = byId.GetValueOrDefault(iframes[0]);
                    var inner = read.FrameContexts.GetValueOrDefault(iframes[0]);
                    var documents = (iframe?.Children ?? [])
                        .Where(child => inner is not null && read.DocumentOf.GetValueOrDefault(child.Ref.Id) == inner)
                        .ToList();
                    if (inner is null || documents.Count == 0)
                    {
                        throw new EngineException(
                            EngineErrorCodes.FrameNotFound,
                            $"the frame {System.Text.Json.JsonSerializer.Serialize(node.Selector)} has no document to read yet",
                            retryable: true
                        );
                    }

                    scopeRoots[inner] = documents;
                    var source = Rewrite(node.Source!, inner);
                    var sourceDocument = DocumentIn(source) ?? inner;

                    // Its selectors and queries already answer within this document; a mark of a frame inside it points into that frame's nodes.
                    return MarkOf(Resolve(source, documents, sourceDocument), sourceDocument);
                }

                case "filter":
                {
                    var source = Rewrite(part.Source!, scope);
                    if (part.Has is not null || part.HasNot is not null)
                    {
                        OneDocument(source, scope);
                    }

                    // has and hasNot look inside each match, so in the document the matches are in.
                    var inside = DocumentIn(source) ?? scope;
                    return part with
                    {
                        Source = source,
                        Has = part.Has is null ? null : Rewrite(part.Has, inside),
                        HasNot = part.HasNot is null ? null : Rewrite(part.HasNot, inside),
                    };
                }

                case "index":
                    return part with { Source = Rewrite(part.Source!, scope) };
                case "union":
                    return part with { Left = Rewrite(part.Left!, scope), Right = Rewrite(part.Right!, scope) };
                default:
                {
                    // A role, text, or label query reads one document, as a selector does: never into a frame inside it. Scoped to a
                    // frame's matches, it reads that frame's.
                    var within = part.Parent is null ? null : Rewrite(part.Parent, scope);
                    if (within is not null)
                    {
                        OneDocument(within, scope);
                    }

                    var document = (within is null ? null : DocumentIn(within)) ?? scope;
                    var query = within is null ? part : part with { Parent = within };
                    return MarkOf(
                        Resolve(query, DocumentRoots(document, scopeRoots.GetValueOrDefault(document) ?? []), document),
                        document
                    );
                }
            }
        }

        var resolved = framed ? Rewrite(expression, tab.Context) : expression;
        var nodes = Resolve(resolved, [read.Tree], DocumentIn(resolved) ?? tab.Context);

        // A read cut at its node cap (or a frame that closed under it) can leave the one match out: no match is not proof of absence, so the
        // locator reads again until its deadline.
        if (read.Truncated && nodes.Count == 0)
        {
            throw BidiErrors.Stale(
                $"the page was read only in part (more than {MaxLocateNodes} elements, or a frame that changed under the read), so no match does not show the element is absent"
            );
        }

        return new TabLocated(nodes, SnapshotOf(read));
    }

    private static EngineSnapshot SnapshotOf(Captured read) =>
        new(
            read.Tree,
            new ViewportSize { Width = (int)read.Answer.Viewport.Width, Height = (int)read.Answer.Viewport.Height }
        )
        {
            Location = read.Answer.Href,
            Truncated = read.Truncated,
        };

    /// <summary>Reads the tab's document and the frames the walk enters. Upstream's <c>capture</c>.</summary>
    private static async Task<Captured> CaptureAsync(
        Walk walk,
        string browsingContext,
        IReadOnlyList<string> framePath,
        int budget,
        CancellationToken cancellationToken
    )
    {
        var options = new ReadOptions
        {
            TestIdAttribute = walk.Context.TestIdAttribute,
            SecureFieldSelector = ReadNode.SecureFieldSelector,
            Mode =
                walk.Mode == "tree"
                    ? new ReadModeOptions(
                        "tree",
                        budget,
                        walk.Context.ReserveIds(budget),
                        ObservationLimits.Name,
                        ObservationLimits.Text
                    )
                    : new ReadModeOptions("all", budget, walk.Context.ReserveIds(budget)),
        };
        var answer = await PageLib
            .PageReadAsync(
                walk.Tab.Driver,
                browsingContext,
                options,
                walk.Selectors,
                walk.Context.Base64Transfer,
                cancellationToken
            )
            .ConfigureAwait(false);
        if (answer.Invalid.FirstOrDefault() is { Key: { } invalidSelector } invalid)
        {
            throw new EngineException(
                EngineErrorCodes.InvalidState,
                $"the selector {System.Text.Json.JsonSerializer.Serialize(invalidSelector)} is not one the page can read: {invalid.Value}",
                retryable: false
            );
        }

        var nodes = answer.Nodes;
        var ids = answer.Ids.ToList();
        if (ids.Count != nodes.Count || nodes.Count == 0)
        {
            throw BidiErrors.Stale("the page had no document to read");
        }

        walk.Tab.Remember(browsingContext, ids);
        var top = framePath.Count == 0;
        if (top)
        {
            walk.Tab.RootPageId = ids[0];
            ids[0] = Tab.RootId;
        }

        var selected = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (selector, matched) in answer.Selected)
        {
            selected[selector] = matched
                .Select(id => top && id == walk.Tab.RootPageId ? Tab.RootId : id)
                .ToHashSet(StringComparer.Ordinal);
        }

        var ariaHidden = ids.Where((_, index) => nodes[index].AriaHidden).ToHashSet(StringComparer.Ordinal);
        var labels = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        for (var index = 0; index < ids.Count && index < nodes.Count; index += 1)
        {
            if (nodes[index].Labels is { } found)
            {
                labels[ids[index]] = found;
            }
        }

        var documentOf = ids.ToDictionary(id => id, _ => browsingContext, StringComparer.Ordinal);
        var frameContexts = new Dictionary<string, string>(StringComparer.Ordinal);
        var nodeCount = nodes.Count;
        var truncated = answer.Truncated;
        var children = new Dictionary<int, FrameChild>();
        for (var index = 0; index < nodes.Count; index += 1)
        {
            var raw = nodes[index];
            if (raw.FrameSelector is null || raw.FrameIndex is not { } frameIndex || raw.FrameInset is null)
            {
                continue;
            }

            var child = frameIndex >= 0 && frameIndex < answer.Frames.Count ? answer.Frames[frameIndex] : null;
            if (child is null)
            {
                continue;
            }

            walk.Tab.LinkFrame(child, browsingContext, raw.FrameSelector);
            if (!walk.EnterFrames)
            {
                continue;
            }

            if (walk.Mode == "tree")
            {
                // Only a frame that is gone leaves the tree incomplete; a dead connection or another protocol failure fails the read.
                string? url;
                try
                {
                    url = await FrameUrlAsync(walk.Tab, child, cancellationToken).ConfigureAwait(false);
                }
                catch (WebDriverBiDiErrorResponseException cause) when (cause.ErrorCode == ErrorCode.NoSuchFrame)
                {
                    url = null;
                }

                if (url is null)
                {
                    // As below: a frame that closed under the read leaves the tree incomplete.
                    truncated = true;
                    continue;
                }

                if (!IsOnSiteFrame(url, walk.Context.Site))
                {
                    continue;
                }
            }

            if (
                framePath.Count >= Tab.MaxFrameDepth
                || budget - nodeCount <= 0
                || DateTimeOffset.UtcNow >= walk.Deadline
            )
            {
                truncated = true;
                continue;
            }

            Captured read;
            try
            {
                read = await CaptureAsync(
                        walk,
                        child,
                        [.. framePath, raw.FrameSelector],
                        budget - nodeCount,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Only a frame that navigated or closed under the read leaves the tree incomplete; the rest fails the read at any depth.
            catch (Exception cause)
                when (cause is not OperationCanceledException
                    && cause is not WebDriverBiDiConnectionException
                    && BidiErrors.FrameGone(cause)
                )
#pragma warning restore CA1031
            {
                truncated = true;
                continue;
            }

            // The frame can navigate between the URL check and the read, and a read answers for the document it found: an off-site one stays a boundary.
            if (walk.Mode == "tree" && !IsOnSiteFrame(read.Answer.Href, walk.Context.Site))
            {
                continue;
            }

            children[index] = new FrameChild(read.Tree, raw.FrameInset.Box);
            frameContexts[ids[index]] = child;
            foreach (var (id, document) in read.DocumentOf)
            {
                documentOf[id] = document;
            }

            foreach (var (id, document) in read.FrameContexts)
            {
                frameContexts[id] = document;
            }

            nodeCount += read.NodeCount;
            truncated |= read.Truncated;

            // A frame under aria-hidden is out of the accessibility tree with everything in it.
            foreach (var id in raw.AriaHidden ? read.DocumentOf.Keys.ToList() : read.AriaHidden.ToList())
            {
                ariaHidden.Add(id);
            }

            foreach (var (id, found) in read.Labels)
            {
                labels[id] = found;
            }

            foreach (var (selector, matched) in read.Selected)
            {
                if (!selected.TryGetValue(selector, out var into))
                {
                    into = new HashSet<string>(StringComparer.Ordinal);
                    selected[selector] = into;
                }

                into.UnionWith(matched);
            }
        }

        return new Captured(
            ProjectTree.AssembleTree(nodes, ids, framePath, children),
            nodeCount,
            truncated,
            answer,
            selected,
            ariaHidden,
            labels,
            documentOf,
            frameContexts
        );
    }

    /// <summary>The URL a frame's browsing context shows, as the browser reports it. Upstream's <c>frameUrl</c>.</summary>
    private static async Task<string> FrameUrlAsync(Tab tab, string context, CancellationToken cancellationToken)
    {
        var tree = await tab
            .Driver.BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters { RootBrowsingContextId = context, MaxDepth = 0 },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return tree.ContextTree.FirstOrDefault()?.Url ?? "";
    }

    /// <summary>
    /// Whether a frame's document is on the app's site. <c>about:blank</c> and <c>srcdoc</c> documents inherit their parent's origin; a
    /// <c>data:</c> document has an opaque one and is not admitted. Upstream's <c>isOnSiteFrame</c>.
    /// </summary>
    private static bool IsOnSiteFrame(string url, string? site)
    {
        if (url is "" or "about:blank" or "about:srcdoc")
        {
            return true;
        }

        if (site is null)
        {
            return false;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            && parsed.Scheme != "data"
            && Urls.SameSite(url, site);
    }

    /// <summary>
    /// What a <c>custom</c> node says, or <c>UNSUPPORTED_CAPABILITY</c> for one this engine did not make: another type, a selector that is no
    /// string, a frame with no query inside it, or a frame scoped to a match of the page around it. Upstream's <c>bidiNode</c>.
    /// </summary>
    private static BidiNode BidiNodeOf(LocatorExpression expression)
    {
        var type = expression.Type;
        if (expression.CustomValue?.AsString() is not { Length: > 0 } value)
        {
            throw BidiErrors.Unsupported(
                $"a bidi() {System.Text.Json.JsonSerializer.Serialize(type)} locator takes a selector string"
            );
        }

        if (type == "selector" && expression.Source is null)
        {
            return new BidiNode("selector", value, expression.Parent, null);
        }

        if (type == "frame" && expression.Source is not null && expression.Parent is null)
        {
            return new BidiNode("frame", value, null, expression.Source);
        }

        throw BidiErrors.Unsupported(
            $"bidi() resolves no custom locator of type {System.Text.Json.JsonSerializer.Serialize(type)}{(type is "selector" or "frame" ? " in that shape" : "")}"
        );
    }

    /// <summary>A <c>selector</c> node for <paramref name="selector"/>. Upstream's <c>selectorNode</c>.</summary>
    private static LocatorExpression SelectorNode(string selector) =>
        new()
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = selector,
        };

    /// <summary>Whether an expression has a <c>frame</c> part anywhere. Checks every <c>custom</c> node it passes. Upstream's <c>hasFrame</c>.</summary>
    private static bool HasFrame(LocatorExpression expression)
    {
        switch (expression.Kind)
        {
            case "custom":
                var node = BidiNodeOf(expression);
                return node.Kind == "frame" || (node.Scope is not null && HasFrame(node.Scope));
            case "filter":
                return HasFrame(expression.Source!)
                    || (expression.Has is not null && HasFrame(expression.Has))
                    || (expression.HasNot is not null && HasFrame(expression.HasNot));
            case "index":
                return HasFrame(expression.Source!);
            case "union":
                return HasFrame(expression.Left!) || HasFrame(expression.Right!);
            default:
                return expression.Parent is not null && HasFrame(expression.Parent);
        }
    }

    /// <summary>
    /// Every selector the expression names, a <c>frame</c> part's own and those of the parts inside it: a locate queries them all in one read
    /// of each document. Upstream's <c>selectorsOf</c>.
    /// </summary>
    private static HashSet<string> SelectorsOf(LocatorExpression expression, HashSet<string> into)
    {
        switch (expression.Kind)
        {
            case "custom":
                var node = BidiNodeOf(expression);
                if (node.Kind == "frame")
                {
                    into.Add(node.Selector);
                    SelectorsOf(node.Source!, into);
                    break;
                }

                // The scope resolves before the selector is asked for.
                if (node.Scope is not null)
                {
                    SelectorsOf(node.Scope, into);
                }

                into.Add(node.Selector);
                break;
            case "filter":
                SelectorsOf(expression.Source!, into);
                if (expression.Has is not null)
                {
                    SelectorsOf(expression.Has, into);
                }

                if (expression.HasNot is not null)
                {
                    SelectorsOf(expression.HasNot, into);
                }

                break;
            case "index":
                SelectorsOf(expression.Source!, into);
                break;
            case "union":
                SelectorsOf(expression.Left!, into);
                SelectorsOf(expression.Right!, into);
                break;
            default:
                if (expression.Parent is not null)
                {
                    SelectorsOf(expression.Parent, into);
                }

                break;
        }

        return into;
    }

    /// <summary>
    /// The frame selectors along an expression, outermost first, as the web engine reads them: an <c>or()</c> whose sides go through different
    /// frames is refused before anything is read, since no document holds both. Upstream's <c>framesAlong</c>.
    /// </summary>
    private static IReadOnlyList<string> FramesAlong(LocatorExpression expression)
    {
        switch (expression.Kind)
        {
            case "union":
                var left = FramesAlong(expression.Left!);
                var right = FramesAlong(expression.Right!);
                if (!left.SequenceEqual(right, StringComparer.Ordinal))
                {
                    throw BidiErrors.Unsupported("locator.or requires both branches in the same document");
                }

                return left;
            case "filter" or "index":
                return FramesAlong(expression.Source!);
            case "custom":
                var node = BidiNodeOf(expression);
                return node.Kind == "selector"
                    ? node.Scope is null
                        ? []
                        : FramesAlong(node.Scope)
                    : [node.Selector, .. FramesAlong(node.Source!)];
            default:
                return expression.Parent is null ? [] : FramesAlong(expression.Parent);
        }
    }

    /// <summary>One document read and stitched. Upstream's <c>Captured</c>.</summary>
    private sealed record Captured(
        SemanticNode Tree,
        int NodeCount,
        bool Truncated,
        ReadAnswer Answer,
        Dictionary<string, HashSet<string>> Selected,
        HashSet<string> AriaHidden,
        Dictionary<string, IReadOnlyList<string>> Labels,
        Dictionary<string, string> DocumentOf,
        Dictionary<string, string> FrameContexts
    );

    /// <summary>What a read walks. Upstream's <c>Walk</c>.</summary>
    /// <param name="Tab">The tab read.</param>
    /// <param name="Context">What the read needs beside the tab.</param>
    /// <param name="Mode"><c>tree</c> or <c>all</c>.</param>
    /// <param name="EnterFrames">Whether a frame is entered: in an observation, frames on the site; in a locate, only when the expression has a frame.</param>
    /// <param name="Selectors">The selectors queried in the same pass.</param>
    /// <param name="Deadline">When the walk stops entering frames.</param>
    private sealed record Walk(
        Tab Tab,
        ReadContext Context,
        string Mode,
        bool EnterFrames,
        IReadOnlyList<string> Selectors,
        DateTimeOffset Deadline
    );

    /// <summary>A <c>custom</c> node as this engine reads it: a page selector, or a frame and the query inside it. Upstream's <c>BidiNode</c>.</summary>
    private sealed record BidiNode(string Kind, string Selector, LocatorExpression? Scope, LocatorExpression? Source);
}
