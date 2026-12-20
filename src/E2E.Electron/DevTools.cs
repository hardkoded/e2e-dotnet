// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Electron.Cdp;
using E2E.Electron.InPage;
using E2E.Engine;
using CdpSession = E2E.Electron.Cdp.Session;

namespace E2E.Electron;

/// <summary>The projection one read asks of the reader: its mode and limits. The <c>mode</c> of upstream's <c>PageReadOptions</c>.</summary>
/// <param name="Kind"><c>tree</c> is the observation for a model; <c>all</c> is every element as a locator reads it.</param>
/// <param name="MaxNodes">The most nodes the read lists.</param>
/// <param name="IdSeed">The number the first id the read stamps is made from, reserved with <see cref="PageTarget.ReserveIds"/>.</param>
/// <param name="NameLimit">The most a name is cut to; a <c>tree</c> read only.</param>
/// <param name="TextLimit">The most a text is cut to; a <c>tree</c> read only.</param>
/// <param name="Filter">Restricts the nodes an <c>all</c> read lists to candidates for one locator query when set.</param>
/// <param name="CountSkipped">Counts eligible elements skipped by the filter toward <paramref name="MaxNodes"/> as well as emitted nodes.</param>
internal sealed record ReadModeOptions(
    string Kind,
    int MaxNodes,
    long IdSeed,
    int? NameLimit = null,
    int? TextLimit = null,
    AllCandidateFilter? Filter = null,
    bool? CountSkipped = null
);

/// <summary>What one read of a document asks of the reader. Upstream's <c>PageReadOptions</c>.</summary>
internal sealed record PageReadOptions
{
    /// <summary>The attribute a test id is read from.</summary>
    public required string TestIdAttribute { get; init; }

    /// <summary>The selector of a secure field.</summary>
    public required string SecureFieldSelector { get; init; }

    /// <summary>The projection the read answers: <c>tree</c> or <c>all</c>.</summary>
    public required ReadModeOptions Mode { get; init; }

    /// <summary>A second projection of the same document, for a read whose own is not the one a trace shows (<c>tree</c>).</summary>
    public ReadModeOptions? Screen { get; init; }
}

/// <summary>The nodes one projection of a document listed. Upstream's <c>PageNodes</c>.</summary>
internal class PageNodes
{
    /// <summary>The nodes, depth first, each after its parent.</summary>
    public List<RawObservedNode> Nodes { get; set; } = [];

    /// <summary>The id the reader stamped on each node's element, aligned with <see cref="Nodes"/>.</summary>
    public List<string> Ids { get; set; } = [];

    /// <summary>Whether the read stopped at its node cap.</summary>
    public bool Truncated { get; set; }
}

/// <summary>The window's inner size, in CSS pixels.</summary>
internal sealed class PageViewport
{
    public double Width { get; set; }

    public double Height { get; set; }
}

/// <summary>One document's read, as the page answers it. Upstream's <c>PageRead</c>.</summary>
internal sealed class PageRead : PageNodes
{
    /// <summary>The observation projection of the same document, read in the same call, when the read asked for one.</summary>
    public PageNodes? Screen { get; set; }

    /// <summary>The document's title.</summary>
    public string Title { get; set; } = "";

    /// <summary>The window's inner size, in CSS pixels.</summary>
    public PageViewport Viewport { get; set; } = new();

    /// <summary>The ids of the elements each selector matched, by selector, in no order across shadow roots.</summary>
    public Dictionary<string, List<string>> Selected { get; set; } = [];

    /// <summary>Selectors the page could not parse, with why.</summary>
    public Dictionary<string, string> Invalid { get; set; } = [];
}

/// <summary>
/// The DevTools protocol calls on a window's document and its nodes: the read in the page's own world, the <c>in-page/</c> functions that run
/// in the engine's isolated world, and the DOM snapshot. Port of upstream's <c>devtools.ts</c>.
/// </summary>
internal class DevTools
{
    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// The read, as one function expression of <c>(options, selectors, screen)</c>. Its answer is encoded for transfer
    /// (<see cref="Transfer.EncodeJsonTransfer"/>), one string that crosses the protocol in one piece; Electron is Chromium, which takes
    /// non-ASCII text faster as base64. Upstream's <c>PAGE_READ</c>.
    /// </summary>
    private static readonly string s_pageRead = $$"""
        (options, selectors, screen) => {
          const readSemantics = {{ReadSemantics.Function}};
          const encodeJsonTransfer = {{Transfer.EncodeJsonTransfer}};
          const queryAll = {{NodeOps.QueryAll}};
          const REF_KEY = Symbol.for('e2e.observation.ref');
          // No prototype: __proto__ is a selector too, and an entry like any other.
          const matched = Object.create(null);
          const invalid = Object.create(null);
          const keep = new Set();
          for (const selector of selectors) {
            try {
              matched[selector] = queryAll(selector);
              for (const element of matched[selector]) keep.add(element);
            } catch (error) {
              invalid[selector] = error instanceof Error ? error.message : String(error);
            }
          }
          const registry = {{JsonSerializer.Serialize(ReadNode.RegistryKey)}};
          const read = readSemantics(document.documentElement, { ...options, registry, keep });
          const listed = new Set(read.ids);
          const selected = Object.create(null);
          for (const selector in matched) selected[selector] = matched[selector].map((element) => element[REF_KEY]).filter((id) => listed.has(id));
          const part = (read) => ({ nodes: read.nodes, ids: read.ids, truncated: read.truncated });
          const data = { ...part(read), title: document.title, viewport: { width: innerWidth, height: innerHeight }, selected, invalid };
          if (screen !== null) data.screen = part(readSemantics(document.documentElement, { ...options, mode: screen, registry }));
          return encodeJsonTransfer(data, true);
        }
        """;

    /// <summary>The function itself is the receiver. Its arguments cross the protocol as data. Upstream's <c>CALL</c>.</summary>
    private const string Call = "function (...args) { return this(...args); }";

    private static int s_objectGroups;

    /// <summary>.NET-only: what a test runs as a window's document is read. Upstream's tests replace <c>devtools.read</c> on an instance.</summary>
    internal Func<PageTarget, Task>? BeforeReadForTest { get; set; }

    /// <summary>
    /// Runs one of the <see cref="NodeOps"/> (<paramref name="name"/>, one of its constants) on a node in the isolated world and returns its
    /// JSON result: <c>default</c> (kind <see cref="JsonValueKind.Undefined"/>) when it answers nothing. The node is resolved fresh from its
    /// backend id, so a node the document dropped fails as stale. Upstream's <c>callOn</c>.
    /// </summary>
    public virtual Task<JsonElement> CallOnAsync(
        PageTarget page,
        int backendNodeId,
        string name,
        params object?[] args
    ) => InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            var objectId = await ResolveAsync(session, backendNodeId, executionContextId, objectGroup)
                .ConfigureAwait(false);
            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId = await page.ScriptAsync(NodeOps.NodeOp, executionContextId).ConfigureAwait(false),
                        functionDeclaration = Call,
                        objectGroup,
                        arguments = new object[] { new { objectId }, new { value = name }, new { value = args } },
                        returnByValue = true,
                        awaitPromise = true,
                    }
                )
                .ConfigureAwait(false);
            ThrowIfException(response);
            return response.GetProperty("result").TryGetProperty("value", out var value) ? value.Clone() : default;
        });

    /// <inheritdoc cref="CallOnAsync(PageTarget, int, string, object?[])"/>
    public async Task<T?> CallOnAsync<T>(PageTarget page, int backendNodeId, string name, params object?[] args)
    {
        var value = await CallOnAsync(page, backendNodeId, name, args).ConfigureAwait(false);
        return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? default : value.Deserialize<T>();
    }

    /// <summary>
    /// The backend id of the element a field action on the node works on: the node's own, or, for the text of a label, the control the
    /// label names (<see cref="NodeOps.FollowLabel"/>). Upstream's <c>followLabel</c>.
    /// </summary>
    public virtual Task<int> FollowLabelAsync(PageTarget page, int backendNodeId) =>
        InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            var objectId = await ResolveAsync(session, backendNodeId, executionContextId, objectGroup)
                .ConfigureAwait(false);
            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId = await page.ScriptAsync(NodeOps.NodeOp, executionContextId).ConfigureAwait(false),
                        functionDeclaration = Call,
                        objectGroup,
                        arguments = new object[]
                        {
                            new { objectId },
                            new { value = NodeOps.FollowLabel },
                            new { value = Array.Empty<object>() },
                        },
                    }
                )
                .ConfigureAwait(false);
            ThrowIfException(response);
            if (
                !response.GetProperty("result").TryGetProperty("objectId", out var resultId)
                || resultId.GetString() is not { } followed
            )
            {
                return backendNodeId;
            }

            var described = await session
                .SendAsync("DOM.describeNode", new { objectId = followed })
                .ConfigureAwait(false);
            return described.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        });

    /// <summary>
    /// Whether the element with keyboard focus takes typed text. Page script stops at the host of a closed shadow root; the DevTools
    /// protocol reaches into one, so the walk goes on inside until it finds the focused element. Upstream's <c>focusedTakesText</c>.
    /// </summary>
    public Task<bool> FocusedTakesTextAsync(PageTarget page) =>
        InWorldAsync(page, async (session, executionContextId, objectGroup) =>
        {
            async Task<string?> FocusedUnder(string objectId)
            {
                var response = await session
                    .SendAsync(
                        "Runtime.callFunctionOn",
                        new
                        {
                            objectId,
                            functionDeclaration = NodeOps.ActiveUnder,
                            arguments = new object[] { new { objectId } },
                            objectGroup,
                        }
                    )
                    .ConfigureAwait(false);
                return response.GetProperty("result").TryGetProperty("objectId", out var id) ? id.GetString() : null;
            }

            var evaluated = await session
                .SendAsync(
                    "Runtime.evaluate",
                    new
                    {
                        expression = "document",
                        contextId = executionContextId,
                        objectGroup,
                    }
                )
                .ConfigureAwait(false);
            var first =
                evaluated.GetProperty("result").TryGetProperty("objectId", out var documentId)
                && documentId.GetString() is { } document
                    ? await FocusedUnder(document).ConfigureAwait(false)
                    : null;
            if (first is null)
            {
                return false;
            }

            var active = first;
            while (true)
            {
                var described = await session
                    .SendAsync(
                        "DOM.describeNode",
                        new
                        {
                            objectId = active,
                            depth = 1,
                            pierce = true,
                        }
                    )
                    .ConfigureAwait(false);
                var node = described.GetProperty("node");
                int? closed = null;
                if (node.TryGetProperty("shadowRoots", out var roots))
                {
                    foreach (var root in roots.EnumerateArray())
                    {
                        if (root.TryGetProperty("shadowRootType", out var type) && type.GetString() == "closed")
                        {
                            closed = root.GetProperty("backendNodeId").GetInt32();
                            break;
                        }
                    }
                }

                if (closed is null)
                {
                    break;
                }

                var rootId = await ResolveOrNullAsync(session, closed.Value, executionContextId, objectGroup)
                    .ConfigureAwait(false);
                // Nothing focused inside: the host itself has focus.
                var inner = rootId is null ? null : await FocusedUnder(rootId).ConfigureAwait(false);
                if (inner is null)
                {
                    break;
                }

                active = inner;
            }

            var response = await session
                .SendAsync(
                    "Runtime.callFunctionOn",
                    new
                    {
                        objectId = await page.ScriptAsync(NodeOps.NodeOp, executionContextId).ConfigureAwait(false),
                        functionDeclaration = Call,
                        objectGroup,
                        arguments = new object[]
                        {
                            new { objectId = active },
                            new { value = NodeOps.TakesText },
                            new { value = Array.Empty<object>() },
                        },
                        returnByValue = true,
                    }
                )
                .ConfigureAwait(false);
            var result = response.GetProperty("result");
            return result.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.True;
        });

    /// <summary>
    /// Attaches to every window the app opens from here on, each held before its first document runs a script until
    /// <see cref="StartWithReaderScripts"/> lets it go. A window already running when this is sent is attached and not held. Upstream's
    /// <c>holdNewWindows</c>.
    /// </summary>
    public static async Task HoldNewWindowsAsync(CdpSession root) =>
        await root.SendAsync(
                "Target.setAutoAttach",
                new
                {
                    autoAttach = true,
                    waitForDebuggerOnStart = true,
                    flatten = true,
                    filter = new[] { new { type = "page" } },
                }
            )
            .ConfigureAwait(false);

    /// <summary>
    /// Registers the scripts the reader depends on, before the app's own scripts in every document the window loads from here on and at once
    /// in the one it already shows, then lets a held window run. A held window answers nothing until it runs, so the release goes out behind
    /// the scripts without waiting for their answers: the session takes its commands in order. A window that was not held is not waiting, and
    /// the release does nothing. Upstream's <c>startWithReaderScripts</c>.
    /// </summary>
    public static void StartWithReaderScripts(CdpSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var source in DocumentScripts.ReaderInitScripts)
        {
            Ignore(session.SendAsync("Page.addScriptToEvaluateOnNewDocument", new { source, runImmediately = true }));
        }

        Ignore(session.SendAsync("Runtime.runIfWaitingForDebugger"));
    }

    /// <summary>
    /// Reads the window's document in the page's own world, where the reader's scripts keep closed shadow roots and the order of modal
    /// dialogs, and queries <paramref name="selectors"/> in the same call. Upstream's <c>read</c>.
    /// </summary>
    public virtual async Task<PageRead> ReadAsync(
        PageTarget page,
        PageReadOptions options,
        IReadOnlyList<string> selectors
    )
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(selectors);
        if (BeforeReadForTest is { } before)
        {
            await before(page).ConfigureAwait(false);
        }

        var wire = options with { Screen = null };
        var evaluated = await page
            .Session.SendAsync(
                "Runtime.callFunctionOn",
                new
                {
                    objectId = await page.ScriptAsync(s_pageRead).ConfigureAwait(false),
                    functionDeclaration = Call,
                    arguments = new object[]
                    {
                        new { value = JsonSerializer.SerializeToElement(wire, s_wire) },
                        new { value = selectors },
                        new
                        {
                            value = options.Screen is { } screen
                                ? JsonSerializer.SerializeToElement(screen, s_wire)
                                : (JsonElement?)null,
                        },
                    },
                    returnByValue = true,
                }
            )
            .ConfigureAwait(false);
        ThrowIfException(evaluated);
        if (!evaluated.GetProperty("result").TryGetProperty("value", out var value))
        {
            throw ElectronErrors.Stale("the window answered no read");
        }

        var answer = Transfer.DecodeJsonTransfer<PageRead>(value, s_wire);
        return answer ?? throw ElectronErrors.Stale("the window answered no read");
    }

    /// <summary>
    /// The backend id of the element a read listed under <paramref name="id"/>, which every node call addresses it by. A node the document
    /// dropped, or one of a document the window no longer shows, fails as stale. Upstream's <c>backendNodeOf</c>.
    /// </summary>
    public async Task<int> BackendNodeOfAsync(PageTarget page, string id)
    {
        ArgumentNullException.ThrowIfNull(page);
        var session = page.Session;
        var objectGroup = NewObjectGroup();
        try
        {
            var evaluated = await session
                .SendAsync(
                    "Runtime.evaluate",
                    new
                    {
                        expression = $"globalThis[Symbol.for({JsonSerializer.Serialize(ReadNode.RegistryKey)})]?.get({JsonSerializer.Serialize(id)})?.deref()",
                        objectGroup,
                    }
                )
                .ConfigureAwait(false);
            ThrowIfException(evaluated);
            if (
                !evaluated.GetProperty("result").TryGetProperty("objectId", out var objectId)
                || objectId.GetString() is not { } found
            )
            {
                throw ElectronErrors.Stale($"node {id} is no longer in the window");
            }

            var described = await session.SendAsync("DOM.describeNode", new { objectId = found }).ConfigureAwait(false);
            return described.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        }
        finally
        {
            Ignore(session.SendAsync("Runtime.releaseObjectGroup", new { objectGroup }));
        }
    }

    /// <summary>One DOM snapshot of the window's main document, the only place one is captured; null while it has none. Upstream's <c>snapshot</c>.</summary>
    public async Task<DomSnapshot?> SnapshotAsync(PageTarget page)
    {
        var captured = await page
            .Session.SendAsync("DOMSnapshot.captureSnapshot", new { computedStyles = Array.Empty<string>() })
            .ConfigureAwait(false);
        var documents = captured.GetProperty("documents");
        if (documents.GetArrayLength() == 0)
        {
            return null;
        }

        var strings = captured.GetProperty("strings").Deserialize<List<string>>() ?? [];
        return new DomSnapshot(documents[0].Deserialize<SnapshotDocument>()!, strings);
    }

    /// <summary>Upstream's <c>.catch(() =&gt; undefined)</c>: a command whose answer nothing waits for, and whose failure changes nothing.</summary>
    private static void Ignore(Task<JsonElement> command) =>
        _ = command.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );

    private static void ThrowIfException(JsonElement response)
    {
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(PageTarget.Thrown(details));
        }
    }

    /// <summary>A DevTools object group of one call's own: releasing it frees that call's handles and never another's still in use.</summary>
    private static string NewObjectGroup() => $"{PageTarget.WorldName}{Interlocked.Increment(ref s_objectGroups)}";

    private static async Task<string> ResolveAsync(
        CdpSession session,
        int backendNodeId,
        int executionContextId,
        string objectGroup
    ) =>
        await ResolveOrNullAsync(session, backendNodeId, executionContextId, objectGroup).ConfigureAwait(false)
        ?? throw ElectronErrors.Stale($"node {backendNodeId} is no longer in the window");

    private static async Task<string?> ResolveOrNullAsync(
        CdpSession session,
        int backendNodeId,
        int executionContextId,
        string objectGroup
    )
    {
        var resolved = await session
            .SendAsync(
                "DOM.resolveNode",
                new
                {
                    backendNodeId,
                    executionContextId,
                    objectGroup,
                }
            )
            .ConfigureAwait(false);
        return resolved.GetProperty("object").TryGetProperty("objectId", out var id) ? id.GetString() : null;
    }

    /// <summary>Runs <paramref name="work"/> in the window's isolated world with an object group of its own, released when the call ends.</summary>
    private static async Task<T> InWorldAsync<T>(PageTarget page, Func<CdpSession, int, string, Task<T>> work)
    {
        var session = page.Session;
        var contextId = await page.WorldAsync().ConfigureAwait(false);
        var group = NewObjectGroup();
        try
        {
            return await work(session, contextId, group).ConfigureAwait(false);
        }
        finally
        {
            Ignore(session.SendAsync("Runtime.releaseObjectGroup", new { objectGroup = group }));
        }
    }
}
