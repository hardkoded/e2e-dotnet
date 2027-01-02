// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Engine;
using E2E.Engine.Cdp;
using E2E.Engine.InPage;
using E2E.Internal;
using CdpSession = E2E.Engine.Cdp.Session;

namespace E2E.Electron;

/// <summary>Where touchscreen emulation failed: the window's own session, or a frame of another site. Upstream's <c>'window' | 'frame'</c>.</summary>
public enum TouchEmulationScope
{
    /// <summary>The window's own session. Upstream's <c>'window'</c>.</summary>
    Window,

    /// <summary>A frame of another site. Upstream's <c>'frame'</c>.</summary>
    Frame,
}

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

    /// <summary>Whether the read answers <see cref="PageRead.Valued"/>, the elements a display-value query can match.</summary>
    public bool Valued { get; init; }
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

    /// <summary>The ids of the listed elements that show a value of their own (an input, text area, or select), when the read asked for them.</summary>
    public List<string>? Valued { get; set; }
}

/// <summary>
/// The DevTools protocol calls on a window's document and its nodes: the read in the page's own world, the <c>in-page/</c> functions that run
/// in the engine's isolated world, and the DOM snapshot. Port of upstream's <c>devtools.ts</c>.
/// </summary>
internal class DevTools
{
    /// <summary>
    /// Makes a page or frame read as one on a touchscreen (<c>navigator.maxTouchPoints</c>, touch event handlers). Mouse input stays mouse
    /// input: no touch is made from a click. Upstream's <c>emulateTouch</c>.
    /// </summary>
    public static async Task EmulateTouchAsync(CdpSession session) =>
        await session
            .SendAsync("Emulation.setTouchEmulationEnabled", new { enabled = true, maxTouchPoints = 1 })
            .ConfigureAwait(false);

    /// <summary>Failure surfaced when a live window or cross-origin frame rejects touchscreen emulation. Upstream's <c>touchEmulationError</c>.</summary>
    public static EngineException TouchEmulationError(TouchEmulationScope scope, Exception cause)
    {
        ArgumentNullException.ThrowIfNull(cause);
        var target = scope == TouchEmulationScope.Window ? "this window" : "a cross-origin frame";
        return new EngineException(
            EngineErrorCodes.EngineFailure,
            $"touchscreen emulation failed on {target}: {cause.Message}",
            retryable: false,
            cause
        );
    }

    /// <summary>
    /// Counts the navigations of the page's frames that run in renderers of their own (a frame of another site), which the page's session
    /// never reports: each such frame is attached on a session of its own as it appears, and so are the frames of other sites inside it. With
    /// <paramref name="touchscreen"/>, each new frame is held before its first document runs a script until it emulates a touchscreen, as its
    /// page does, and let go even when that fails. A failure other than the frame going away, to emulate, to let the frame go, or to follow
    /// the frames inside it, goes to <paramref name="touchFailed"/>. Upstream's <c>followOtherRenderers</c>.
    /// </summary>
    public static void FollowOtherRenderers(
        PageTarget page,
        CdpSession parent,
        Connection browser,
        bool touchscreen,
        Action<Exception, TouchEmulationScope> touchFailed,
        bool isPage = true
    )
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(browser);
        ArgumentNullException.ThrowIfNull(touchFailed);
        _ = parent.On("Target.targetInfoChanged", @event =>
        {
            if (@event.GetProperty("targetInfo").GetProperty("type").GetString() != "iframe")
            {
                return;
            }

            page.NavigatedInChildFrame();
        });
        _ = parent.On("Target.attachedToTarget", @event =>
        {
            if (@event.GetProperty("targetInfo").GetProperty("type").GetString() != "iframe")
            {
                return;
            }

            var frame = browser.Session(@event.GetProperty("sessionId").GetString()!);
            var targetId = @event.GetProperty("targetInfo").GetProperty("targetId").GetString()!;
            _ = frame.On("Page.frameNavigated", @event =>
            {
                if (@event.GetProperty("frame").GetProperty("id").GetString() == targetId)
                {
                    return;
                }

                page.NavigatedInChildFrame();
            });
            _ = frame.On("Page.navigatedWithinDocument", @event =>
            {
                if (@event.GetProperty("frameId").GetString() == targetId)
                {
                    return;
                }

                page.NavigatedInChildFrame();
            });
            FollowOtherRenderers(page, frame, browser, touchscreen, touchFailed, false);
            Ignore(frame.SendAsync("Page.enable"));
            if (touchscreen)
            {
                _ = EmulateFrameAsync(frame, touchFailed);
            }
        });
        Ignore(
            parent
                .SendAsync(
                    "Target.setAutoAttach",
                    new
                    {
                        autoAttach = true,
                        waitForDebuggerOnStart = touchscreen,
                        flatten = true,
                        filter = new[] { new { type = "iframe" } },
                    }
                )
                .ContinueWith(
                    task =>
                    {
                        if (task.IsFaulted && touchscreen)
                        {
                            var cause = task.Exception?.GetBaseException()
                                ?? new InvalidOperationException("setAutoAttach failed");
                            if (!ElectronErrors.ClosedWindow(cause))
                            {
                                touchFailed(cause, isPage ? TouchEmulationScope.Window : TouchEmulationScope.Frame);
                            }
                        }

                        return default(JsonElement);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                )
        );
    }

    [SlopwatchSuppress(
        "SW003",
        "A cross-origin frame that went away has nothing to report, as upstream catches and ignores"
    )]
    private static async Task EmulateFrameAsync(CdpSession frame, Action<Exception, TouchEmulationScope> touchFailed)
    {
        try
        {
            await EmulateTouchAsync(frame).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream reports any failure the frame's closing does not explain.
        catch (Exception cause) when (!ElectronErrors.ClosedWindow(cause))
#pragma warning restore CA1031
        {
            touchFailed(cause, TouchEmulationScope.Frame);
        }
        finally
        {
            try
            {
                await frame.SendAsync("Runtime.runIfWaitingForDebugger").ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream reports any failure the frame's closing does not explain.
            catch (Exception cause) when (!ElectronErrors.ClosedWindow(cause))
#pragma warning restore CA1031
            {
                touchFailed(cause, TouchEmulationScope.Frame);
            }
            catch (Exception)
            {
                // The frame went away: nothing to report.
            }
        }
    }

    private static readonly JsonSerializerOptions s_wire = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // The page's answer may hold a lone surrogate, which only this read takes.
    private static readonly JsonSerializerOptions s_read = new(s_wire)
    {
        Converters = { new LoneSurrogateStringConverter(), new LoneSurrogateDictionaryConverter() },
    };

    /// <summary>
    /// The read, as one function expression of <c>(options, selectors, screen, valued)</c>. Its answer is encoded for transfer
    /// (<see cref="Transfer.EncodeJsonTransfer"/>), one string that crosses the protocol in one piece; Electron is Chromium, which takes
    /// non-ASCII text faster as base64. Upstream's <c>PAGE_READ</c>.
    /// </summary>
    private static readonly string s_pageRead = $$"""
        (options, selectors, screen, valued) => {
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
          if (options.mode.kind === 'all' && keep.size > options.mode.maxNodes) {
            return encodeJsonTransfer({ nodes: [], ids: [], truncated: true, title: document.title, viewport: { width: innerWidth, height: innerHeight }, selected: Object.create(null), invalid }, true);
          }
          const registry = {{JsonSerializer.Serialize(ReadNode.RegistryKey)}};
          const read = readSemantics(document.documentElement, { ...options, registry, keep });
          const listed = new Set(read.ids);
          const selected = Object.create(null);
          for (const selector in matched) selected[selector] = matched[selector].map((element) => element[REF_KEY]).filter((id) => listed.has(id));
          const part = (read) => ({ nodes: read.nodes, ids: read.ids, truncated: read.truncated });
          const data = { ...part(read), title: document.title, viewport: { width: innerWidth, height: innerHeight }, selected, invalid };
          if (screen !== null) data.screen = part(readSemantics(document.documentElement, { ...options, mode: screen, registry }));
          if (valued) {
            const refs = globalThis[Symbol.for(registry)];
            data.valued = read.ids.filter((id) => {
              const element = refs?.get(id)?.deref();
              const control = element?.namespaceURI === 'http://www.w3.org/1999/xhtml' ? element.localName : '';
              return control === 'input' ? element.type !== 'checkbox' && element.type !== 'radio' : control === 'textarea' || control === 'select';
            });
          }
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

    /// <summary>Resolves <paramref name="backendNodeId"/> in the isolated world and calls a cached page script on it, returning its JSON result. Upstream's <c>callScript</c>.</summary>
    protected async Task<T?> CallScriptAsync<T>(
        PageTarget page,
        int backendNodeId,
        string source,
        params object?[] args
    ) =>
        await InWorldAsync(page, async (session, executionContextId, objectGroup) =>
            {
                var objectId = await ResolveAsync(session, backendNodeId, executionContextId, objectGroup)
                    .ConfigureAwait(false);
                var callArguments = new List<object> { new { objectId } };
                callArguments.AddRange(args.Select(arg => (object)new { value = arg }));
                var response = await session
                    .SendAsync(
                        "Runtime.callFunctionOn",
                        new
                        {
                            objectId = await page.ScriptAsync(source, executionContextId).ConfigureAwait(false),
                            functionDeclaration = Call,
                            objectGroup,
                            arguments = callArguments,
                            returnByValue = true,
                            awaitPromise = true,
                        }
                    )
                    .ConfigureAwait(false);
                ThrowIfException(response);
                return
                    response.GetProperty("result").TryGetProperty("value", out var value)
                    && value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
                    ? value.Deserialize<T>()
                    : default;
            })
            .ConfigureAwait(false);

    /// <summary>Measures how much of a node's box is visible inside the window and its clipping ancestors, in the Chromium of <paramref name="chromiumMajor"/>. Upstream's <c>viewportIntersection</c>.</summary>
    public virtual async Task<ViewportIntersection> ViewportIntersectionAsync(
        PageTarget page,
        int backendNodeId,
        int? chromiumMajor = null
    )
    {
        var result = await CallScriptAsync<InViewResult>(page, backendNodeId, InView.Function, chromiumMajor)
            .ConfigureAwait(false);
        if (result?.Shown is not { } shown)
        {
            return new ViewportIntersection(false, 0);
        }

        var area = shown.Width * shown.Height;
        var total = result.Box.Width * result.Box.Height;
        return new ViewportIntersection(true, Math.Min(1, area / total));
    }

    /// <summary>
    /// The part of a node's box, or for one with no box of its own (<c>display: contents</c>) of the box around what it holds, that its clipping
    /// ancestors and the window leave in view; null when none of it is. Upstream's <c>visibleBox</c>.
    /// </summary>
    public virtual async Task<Box?> VisibleBoxAsync(PageTarget page, int backendNodeId)
    {
        var result = await CallScriptAsync<InViewResult>(page, backendNodeId, InView.Function, null, true)
            .ConfigureAwait(false);
        return result?.Shown is { } shown ? new Box(shown.X, shown.Y, shown.Width, shown.Height) : null;
    }

    /// <summary>
    /// Tears down the in-page checked-state watch <paramref name="id"/> keeps in the map at <c>Symbol.for(<paramref name="watches"/>)</c> when
    /// its document is still open, best-effort. Upstream's <c>unwatchChecked</c>.
    /// </summary>
    public virtual void UnwatchChecked(PageTarget page, string watches, string id, int generation)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.IsClosed() || page.Generation != generation)
        {
            return;
        }

        var world = page.CurrentWorld();
        if (world is null)
        {
            return;
        }

        _ = UnwatchAsync(page, world, watches, id, generation);
    }

    [SlopwatchSuppress("SW003", "Best-effort watch teardown: the document may already be gone, as upstream ignores")]
    private static async Task UnwatchAsync(PageTarget page, Task<int> world, string watches, string id, int generation)
    {
        try
        {
            var contextId = await world.ConfigureAwait(false);
            if (page.IsClosed() || page.Generation != generation)
            {
                return;
            }

            await page
                .Session.SendAsync(
                    "Runtime.evaluate",
                    new
                    {
                        expression = $"globalThis[Symbol.for({JsonSerializer.Serialize(watches)})]?.get({JsonSerializer.Serialize(id)})?.()",
                        contextId,
                    }
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the document may be gone.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Best effort: the document is gone or the watch ended on its own.
        }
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

    /// <summary>The elements whose content is a document of its own. Upstream's <c>FRAME_OWNERS</c>.</summary>
    private static readonly HashSet<string> FrameOwners = ["IFRAME", "FRAME", "WEBVIEW"];

    /// <summary>
    /// The backend id of the focused element when it takes typed text, else null. Upstream's <c>focusedTextField</c>.
    /// </summary>
    public virtual Task<int?> FocusedTextFieldAsync(PageTarget page, bool replacing) =>
        OnFocusedAsync<int?>(page, null, async focused =>
            await focused.Op(NodeOps.TakesText, [replacing]).ConfigureAwait(false) ? focused.BackendNodeId : null
        );

    /// <summary>
    /// Selects the whole content of <paramref name="field"/>, which must still hold focus; false when focus moved. A frame's content is its
    /// own: the shortcut already reached it. Upstream's <c>selectFocused</c>.
    /// </summary>
    public virtual Task<bool> SelectFocusedAsync(PageTarget page, int field, Func<Func<Task<bool>>, Task<bool>> send)
    {
        ArgumentNullException.ThrowIfNull(send);
        return OnFocusedAsync(page, false, focused =>
        {
            if (focused.BackendNodeId != field)
            {
                return Task.FromResult(false);
            }

            return FrameOwners.Contains(focused.NodeName)
                ? Task.FromResult(true)
                : send(() => focused.Op(NodeOps.SelectAll, []));
        });
    }

    /// <summary>
    /// Runs <paramref name="run"/> on the element with keyboard focus. Page script stops at the host of a closed shadow root; the DevTools
    /// protocol reaches into one, so the walk goes on inside until it finds the focused element. Upstream's <c>onFocused</c>.
    /// </summary>
    private Task<T> OnFocusedAsync<T>(PageTarget page, T unfocused, Func<FocusedElement, Task<T>> run) =>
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
                return unfocused;
            }

            var active = first;
            JsonElement node;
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
                node = described.GetProperty("node");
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

            var target = active;
            return await run(
                    new FocusedElement(
                        node.GetProperty("nodeName").GetString() ?? "",
                        node.GetProperty("backendNodeId").GetInt32(),
                        async (name, args) =>
                        {
                            var response = await session
                                .SendAsync(
                                    "Runtime.callFunctionOn",
                                    new
                                    {
                                        objectId = await page.ScriptAsync(NodeOps.NodeOp, executionContextId)
                                            .ConfigureAwait(false),
                                        functionDeclaration = Call,
                                        objectGroup,
                                        arguments = new object[]
                                        {
                                            new { objectId = target },
                                            new { value = name },
                                            new { value = args },
                                        },
                                        returnByValue = true,
                                    }
                                )
                                .ConfigureAwait(false);
                            ThrowIfException(response);
                            var result = response.GetProperty("result");
                            return result.TryGetProperty("value", out var value)
                                && value.ValueKind == JsonValueKind.True;
                        }
                    )
                )
                .ConfigureAwait(false);
        });

    /// <summary>The focused element: its node name, its backend id, and an operation on it. Upstream's <c>FocusedElement</c>.</summary>
    private sealed record FocusedElement(string NodeName, int BackendNodeId, Func<string, object?[], Task<bool>> Op);

    /// <summary>What holds an app's first windows: the switches that load the hold into its main process, and the file that lets it go. Upstream's <c>FirstWindowsHold</c>.</summary>
    /// <param name="Args">The switches that load the hold, before the app's path.</param>
    /// <param name="Release">The file the engine writes to let a held app become ready.</param>
    internal sealed record FirstWindowsHold(IReadOnlyList<string> Args, string Release);

    /// <summary>
    /// Electron's default app loads a <c>--require</c> module before the app's entry point: the file written here keeps the app's ready listeners
    /// and <c>whenReady()</c> callers behind a barrier until the engine writes the release file, once the browser acknowledged auto-attach
    /// (<see cref="HoldNewWindowsAsync"/>). Without it a window created in the ready handler runs its first script before the engine attached,
    /// so an inline alert opens with no page handler to answer it and a closed shadow root it builds is missing from a locator's read. A file,
    /// unlike the main process's inspector, reaches an app whose inspector address the engine never sees, and an app launched without a path (a
    /// packaged binary) is not held: its first window may run before the engine holds it. Upstream's <c>holdFirstWindows</c>.
    /// </summary>
    public static FirstWindowsHold HoldFirstWindows(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var file = Path.Combine(directory, $"e2e-start-{Guid.NewGuid()}.cjs");
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(file, options))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(HoldPreload);
        }

        return new FirstWindowsHold(["--require", file], $"{file}.released");
    }

    /// <summary>
    /// The JavaScript the hold file carries. It splices its own <c>--require</c> switch out of the app's arguments, keeps <c>app.whenReady()</c>
    /// and <c>app.isReady()</c> answering behind a poll of the release file, and holds a <c>ready</c> event until then; a ready listener that
    /// throws is re-raised as uncaught while <c>whenReady()</c> still resolves, as Electron's own ready event does. Upstream's template string in
    /// <c>holdFirstWindows</c>.
    /// </summary>
    private const string HoldPreload = """
        process.argv.splice(process.argv.indexOf('--require'), 2);
        const fs = require('node:fs');
        const release = __filename + '.released';
        try { fs.unlinkSync(__filename); } catch {}
        const { app } = require('electron');
        const original = { emit: app.emit, whenReady: app.whenReady, isReady: app.isReady };
        const attached = new Promise(resolve => {
          const poll = setInterval(() => {
            if (!fs.existsSync(release)) return;
            clearInterval(poll);
            try { fs.unlinkSync(release); } catch {}
            resolve();
          }, 5);
        });
        let notify;
        let released = false;
        const opened = Promise.all([original.whenReady.call(app), attached]).then(([event]) => {
          released = true;
          // As with Electron's own ready event, a listener that throws is uncaught and whenReady() still resolves.
          try { notify?.(); } catch (error) { process.nextTick(() => { throw error; }); }
          for (const name of Object.keys(held)) {
            if (app[name] === held[name]) app[name] = original[name];
          }
          return event;
        });
        const held = {
          whenReady: () => opened,
          isReady: () => released,
          emit(event, ...args) {
            if (released || event !== 'ready') return original.emit.call(this, event, ...args);
            notify = () => original.emit.call(this, event, ...args);
            return this.listenerCount(event) > 0;
          }
        };
        Object.assign(app, held);
        """;

    /// <summary>
    /// Attaches to every window the app opens from here on, each held before its first document runs a script until
    /// <see cref="StartWindow"/> lets it go, and then lets an app that <see cref="HoldFirstWindows"/> held become ready. A window
    /// already running when this is sent is attached and not held. Upstream's <c>holdNewWindows</c>.
    /// </summary>
    /// <param name="root">The browser's root session.</param>
    /// <param name="release">The file to write so a held app lets go, or null for an app that was not held.</param>
    public static async Task HoldNewWindowsAsync(CdpSession root, string? release)
    {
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
        if (release is not null)
        {
            WriteEmptyFile(release);
        }
    }

    /// <summary>.NET-only: creates <paramref name="path"/> empty, with upstream's write mode for it (0600).</summary>
    private static void WriteEmptyFile(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var stream = new FileStream(path, options);
    }

    /// <summary>
    /// Enables the window's page, runtime, and log domains and registers the scripts the reader depends on, before the app's own scripts in
    /// every document the window loads from here on and at once in the one it already shows, then lets a held window run. A held window
    /// answers nothing until it runs, so the release goes out behind the other commands without waiting for their answers: the session takes
    /// its commands in order. The log domain is on first, so Chromium's messages about the first document are kept. A window that was not held
    /// is not waiting, and the release does nothing. The task is <c>Page.enable</c>'s answer. Upstream's <c>startWindow</c>.
    /// </summary>
    public static Task StartWindow(CdpSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var enabled = session.SendAsync("Page.enable");
        Ignore(session.SendAsync("Runtime.enable"));
        Ignore(session.SendAsync("Log.enable"));
        foreach (var source in DocumentScripts.ReaderInitScripts)
        {
            Ignore(session.SendAsync("Page.addScriptToEvaluateOnNewDocument", new { source, runImmediately = true }));
        }

        Ignore(session.SendAsync("Runtime.runIfWaitingForDebugger"));
        return enabled;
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

        var wire = options with { Screen = null, Valued = false };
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
                        new { value = options.Valued },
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

        var answer = Transfer.DecodeJsonTransfer<PageRead>(value, s_read);
        return answer ?? throw ElectronErrors.Stale("the window answered no read");
    }

    /// <summary>
    /// The backend id of the element a read listed under <paramref name="id"/>, which every node call addresses it by. A node the document
    /// dropped, or one of a document the window no longer shows, fails as stale. Upstream's <c>backendNodeOf</c>.
    /// </summary>
    public virtual async Task<int> BackendNodeOfAsync(PageTarget page, string id)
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
