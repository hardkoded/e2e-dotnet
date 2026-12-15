// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using E2E.Bidi.InPage;
using E2E.Engine;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;

namespace E2E.Bidi;

/// <summary>The projection one read asks of the reader: its mode and limits. The <c>mode</c> of upstream's <c>ReadOptions</c>.</summary>
/// <param name="Kind"><c>tree</c> is the observation for a model; <c>all</c> is every element as a locator reads it.</param>
/// <param name="MaxNodes">The most nodes the read lists.</param>
/// <param name="IdSeed">The number the first id the read stamps is made from, reserved with <see cref="ReadContext.ReserveIds"/>.</param>
/// <param name="NameLimit">The most a name is cut to; a <c>tree</c> read only.</param>
/// <param name="TextLimit">The most a text is cut to; a <c>tree</c> read only.</param>
/// <param name="Filter">Restricts the nodes an <c>all</c> read lists to candidates for one locator query when set.</param>
internal sealed record ReadModeOptions(
    string Kind,
    int MaxNodes,
    long IdSeed,
    int? NameLimit = null,
    int? TextLimit = null,
    AllCandidateFilter? Filter = null
);

/// <summary>What one read of a document asks of the reader. Upstream's <c>ReadOptions</c>.</summary>
internal sealed record ReadOptions
{
    /// <summary>The attribute a test id is read from.</summary>
    public required string TestIdAttribute { get; init; }

    /// <summary>The selector of a secure field.</summary>
    public required string SecureFieldSelector { get; init; }

    /// <summary>The projection the read answers: <c>tree</c> or <c>all</c>.</summary>
    public required ReadModeOptions Mode { get; init; }
}

/// <summary>One document's read, as the page answers it. Upstream's <c>ReadAnswer</c>.</summary>
internal sealed class ReadAnswer
{
    /// <summary>The nodes, depth first, each after its parent.</summary>
    public List<RawObservedNode> Nodes { get; set; } = [];

    /// <summary>The id the reader stamped on each node's element, aligned with <see cref="Nodes"/>.</summary>
    public List<string> Ids { get; set; } = [];

    /// <summary>Whether the read stopped at its node cap.</summary>
    public bool Truncated { get; set; }

    /// <summary>The document's address.</summary>
    public string Href { get; set; } = "";

    /// <summary>The document's title.</summary>
    public string Title { get; set; } = "";

    /// <summary>The document's base address.</summary>
    public string BaseUri { get; set; } = "";

    /// <summary>The window's inner size, in CSS pixels.</summary>
    public PageViewport Viewport { get; set; } = new();

    /// <summary>The ids of the elements each selector matched, by selector, in document order.</summary>
    public Dictionary<string, List<string>> Selected { get; set; } = [];

    /// <summary>Selectors the page could not parse, with why.</summary>
    public Dictionary<string, string> Invalid { get; set; } = [];

    /// <summary>Each listed iframe's browsing context, by <see cref="RawObservedNode.FrameIndex"/>; null for a frame with no window.</summary>
    public List<string?> Frames { get; set; } = [];
}

/// <summary>The window's inner size, in CSS pixels.</summary>
internal sealed class PageViewport
{
    /// <summary>The width.</summary>
    public double Width { get; set; }

    /// <summary>The height.</summary>
    public double Height { get; set; }
}

/// <summary>What <c>metrics</c> answers: the viewport's size and scroll, the document's size, and the device pixel ratio. Upstream's <c>PageMetrics</c>.</summary>
internal sealed record PageMetrics
{
    /// <summary>The viewport's width in CSS pixels.</summary>
    [JsonPropertyName("width")]
    public double Width { get; init; }

    /// <summary>The viewport's height in CSS pixels.</summary>
    [JsonPropertyName("height")]
    public double Height { get; init; }

    /// <summary>How far the document is scrolled to the right.</summary>
    [JsonPropertyName("scrollX")]
    public double ScrollX { get; init; }

    /// <summary>How far the document is scrolled down.</summary>
    [JsonPropertyName("scrollY")]
    public double ScrollY { get; init; }

    /// <summary>The document's width, at least the viewport's.</summary>
    [JsonPropertyName("pageWidth")]
    public double PageWidth { get; init; }

    /// <summary>The document's height, at least the viewport's.</summary>
    [JsonPropertyName("pageHeight")]
    public double PageHeight { get; init; }

    /// <summary>Device pixels per CSS pixel.</summary>
    [JsonPropertyName("devicePixelRatio")]
    public double DevicePixelRatio { get; init; }
}

/// <summary>A page call that threw: its message is the page's exception text. Upstream's <c>PageCallError</c>.</summary>
internal sealed class PageCallException(string message) : Exception(message);

/// <summary>
/// The engine's page-side library: the semantic reader, the node operations, the screenshot masks, and the selector queries, each a
/// self-contained function in <c>in-page/</c>, sent as source text. A call names one entry and passes its arguments as one JSON string; the
/// entry answers JSON, except <c>read</c>, whose answer also carries each iframe's window, which the protocol answers as that frame's
/// browsing context. Port of upstream's <c>packages/bidi/src/page-lib.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
/// <remarks>
/// It runs in the page's own realm, as the web engine's reader does: the closed shadow roots the preload script records are only reachable
/// there. The source goes to each document once: the library is built there, and the protocol hands the engine a handle to it that no page
/// script can reach (<c>callFunction</c>).
/// </remarks>
internal static class PageLib
{
    /// <summary>The JSON a call's arguments and answers cross the protocol as.</summary>
    internal static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Builds the library in the realm it is called in and answers its dispatcher, a function that runs one entry by name. Building it hands
    /// neither the dispatcher nor the library to any method a page can replace, and the engine reaches the dispatcher only through the
    /// protocol's handle. A function's behavior cannot be changed from outside it, so even a page that gets hold of the dispatcher holds
    /// only what it could build itself. Upstream's <c>LIBRARY_INSTALL</c>.
    /// </summary>
    private static readonly string s_libraryInstall = $$"""
        function () {
          const lib = {{Library}};
          return async (name, json) => {
            const value = await lib[name](...JSON.parse(json));
            return name === 'read' || name === 'focusedFrame' ? value : JSON.stringify(value === undefined ? null : value);
          };
        }
        """;

    /// <summary>
    /// The function a call sends to a document whose library the engine holds a handle to: the handle is the call's <c>this</c>, so the call
    /// runs only in the realm that built it, and answers <c>no such handle</c> in any other. It calls the dispatcher directly, through no
    /// method a page can replace. Upstream's <c>LIBRARY_BY_HANDLE</c>.
    /// </summary>
    private const string LibraryByHandle = "function (name, json) { return this(name, json); }";

    /// <summary>
    /// The library's handle in each browsing context's current document, by context, per driver, or the install still on its way. A
    /// navigation replaces the document and its realm, and the old handle answers <c>no such handle</c> there, never another document's
    /// answer: the call installs again. Upstream's <c>libraries</c>.
    /// </summary>
    private static readonly ConditionalWeakTable<BiDiDriver, Dictionary<string, Task<string?>>> s_libraries = new();

    /// <summary>
    /// The function a call sends when it has no handle to send: it builds the library and runs one entry, as every call did before the
    /// library was kept. A call falls back to it when the protocol answered an install with no handle, or when the document a handle was made
    /// for changed twice in a row under the call. Upstream's <c>LIBRARY_CALL</c>.
    /// </summary>
    internal static readonly string LibraryCall = $$"""
        async function (name, json) {
          return ({{s_libraryInstall}})()(name, json);
        }
        """;

    /// <summary>The library as one expression. Upstream's <c>LIBRARY</c>.</summary>
    private static string Library =>
        $$"""
            (() => {
              const readSemantics = {{ReadSemantics.Function}};
              const encodeJsonTransfer = {{Transfer.EncodeJsonTransfer}};
              const nodeOp = {{NodeOps.NodeOp}};
              const activeUnder = {{NodeOps.ActiveUnder}};
              const placeMasks = {{Masks.PlaceMasks}};
              const removeMasks = {{Masks.RemoveMasks}};
              const nextFrame = {{NodeOps.NextFrame}};
              const closedRoots = globalThis[Symbol.for({{JsonSerializer.Serialize(
                DocumentScripts.ClosedShadowRootsKey
            )}})];
              const element = (id) => {
                const registry = globalThis[Symbol.for({{JsonSerializer.Serialize(ReadNode.RegistryKey)}})];
                const found = registry === undefined ? undefined : registry.get(id)?.deref();
                if (found === undefined || !found.isConnected) throw new Error('Node is detached: it is no longer in the document');
                return found;
              };
              const shadowOf = (el) => el.shadowRoot ?? closedRoots?.get(el) ?? null;
              const queryAll = (selector) => {
                const xpath = selector.startsWith('xpath=') ? selector.slice(6) : selector.startsWith('/') || selector.startsWith('(') ? selector : undefined;
                if (xpath !== undefined) {
                  const result = document.evaluate(xpath, document, null, XPathResult.ORDERED_NODE_SNAPSHOT_TYPE, null);
                  const found = [];
                  for (let index = 0; index < result.snapshotLength; index += 1) {
                    const node = result.snapshotItem(index);
                    if (node instanceof Element) found.push(node);
                  }
                  return found;
                }
                const css = selector.startsWith('css=') ? selector.slice(4) : selector;
                const found = [];
                const visit = (root) => {
                  found.push(...root.querySelectorAll(css));
                  for (const el of root.querySelectorAll('*')) {
                    const shadow = shadowOf(el);
                    if (shadow !== null) visit(shadow);
                  }
                };
                visit(document);
                if (found.length < 2) return found;
                const ordered = new Set(found);
                return [...ordered].sort((a, b) => (a === b ? 0 : a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1));
              };
              // An iframe the reader listed, by its selector: the path in the document, then the positions inside each shadow root
              // on the way, joined by ' >>> '. A separator inside an attribute value has a quote after it; the positions have none.
              const frameAt = (selector) => {
                const [outer, ...inner] = selector.split(/ >>> (?=[^"]*$)/);
                let found = document.querySelector(outer);
                for (const segment of inner) {
                  let at = found === null ? null : shadowOf(found);
                  for (const step of segment.split(' > ')) {
                    const match = /^(.+):nth-child\((\d+)\)$/.exec(step);
                    const child = at === null || match === null ? undefined : at.children[Number(match[2]) - 1];
                    at = child !== undefined && child.tagName.toLowerCase() === match[1] ? child : null;
                  }
                  found = at;
                }
                return found;
              };
              const REF_KEY = Symbol.for('e2e.observation.ref');
              return {
                read(options, selectors, base64) {
                  // No prototype: __proto__ is a selector too, and an entry like any other.
                  const matched = Object.create(null);
                  const invalid = Object.create(null);
                  const keep = new Set();
                  for (const selector of selectors) {
                    try {
                      matched[selector] = queryAll(selector);
                      for (const el of matched[selector]) keep.add(el);
                    } catch (error) {
                      invalid[selector] = error instanceof Error ? error.message : String(error);
                    }
                  }
                  const read = readSemantics(document.documentElement, { ...options, registry: {{JsonSerializer.Serialize(
                ReadNode.RegistryKey
            )}}, keep });
                  const listed = new Set(read.ids);
                  const selected = Object.create(null);
                  for (const selector in matched) selected[selector] = matched[selector].map((el) => el[REF_KEY]).filter((id) => listed.has(id));
                  const meta = {
                    nodes: read.nodes,
                    ids: read.ids,
                    truncated: read.truncated,
                    href: location.href,
                    title: document.title,
                    baseURI: document.baseURI,
                    viewport: { width: innerWidth, height: innerHeight },
                    selected,
                    invalid,
                  };
                  const sent = encodeJsonTransfer(meta, base64);
                  // The engine takes no structured read here: a page that replaced the serializer answers through its own.
                  return [typeof sent === 'string' ? sent : JSON.stringify(meta), ...read.frames];
                },
                op(id, name, args) {
                  return nodeOp(element(id), name, args);
                },
                focused(name, args) {
                  const active = activeUnder(document, closedRoots);
                  return active === null ? null : nodeOp(active, name, args);
                },
                focusedFrame() {
                  const active = activeUnder(document, closedRoots);
                  return active !== null && (active.localName === 'iframe' || active.localName === 'frame') ? active.contentWindow : null;
                },
                frameBox(selector, x, y) {
                  const frame = frameAt(selector);
                  if (frame === null) return null;
                  const box = frame.getBoundingClientRect();
                  const style = getComputedStyle(frame);
                  const left = box.left + frame.clientLeft + (parseFloat(style.paddingLeft) || 0);
                  const top = box.top + frame.clientTop + (parseFloat(style.paddingTop) || 0);
                  if (typeof x !== 'number' || typeof y !== 'number') return { x: left, y: top, hit: true };
                  if (!frame.checkVisibility({ visibilityProperty: true })) return { x: left, y: top, hit: false };
                  let at = document.elementFromPoint(left + x, top + y);
                  // Into open and closed shadow roots, where an iframe can sit inside a component.
                  const closed = globalThis[Symbol.for({{JsonSerializer.Serialize(
                DocumentScripts.ClosedShadowRootsKey
            )}})];
                  for (let depth = 0; at !== null && depth < 32; depth += 1) {
                    const shadow = at.shadowRoot ?? closed?.get(at);
                    const inner = shadow?.elementFromPoint(left + x, top + y) ?? null;
                    if (inner === null || inner === at) break;
                    at = inner;
                  }
                  return { x: left, y: top, hit: at === frame };
                },
                placeMasks,
                removeMasks,
                metrics() {
                  const root = document.scrollingElement ?? document.documentElement;
                  return { width: innerWidth, height: innerHeight, scrollX, scrollY, pageWidth: Math.max(root.scrollWidth, innerWidth), pageHeight: Math.max(root.scrollHeight, innerHeight), devicePixelRatio };
                },
                nextFrame,
                readyState() {
                  return document.readyState;
                },
                htmlDrag(fromX, fromY, toX, toY) {
                  const closed = globalThis[Symbol.for({{JsonSerializer.Serialize(
                DocumentScripts.ClosedShadowRootsKey
            )}})];
                  const deepAt = (x, y) => {
                    let at = document.elementFromPoint(x, y);
                    for (let depth = 0; at !== null && depth < 32; depth += 1) {
                      const shadow = at.shadowRoot ?? closed?.get(at);
                      const inner = shadow?.elementFromPoint(x, y) ?? null;
                      if (inner === null || inner === at) break;
                      at = inner;
                    }
                    return at;
                  };
                  let source = deepAt(fromX, fromY);
                  // An iframe's document gets its own drag; the pointer drags into it.
                  if (source?.localName === 'iframe') return 'none';
                  while (source !== null && source.draggable !== true) {
                    const root = source.getRootNode();
                    source = source.parentElement ?? (root instanceof ShadowRoot ? root.host : null);
                  }
                  if (source === null) return 'none';
                  const data = new DataTransfer();
                  const fire = (target, type, x, y) =>
                    target.dispatchEvent(new DragEvent(type, { bubbles: true, composed: true, cancelable: type !== 'dragleave' && type !== 'dragend', clientX: x, clientY: y, screenX: x, screenY: y, dataTransfer: data }));
                  if (!fire(source, 'dragstart', fromX, fromY)) return 'cancelled';
                  fire(source, 'drag', toX, toY);
                  const target = deepAt(toX, toY);
                  let result = 'refused';
                  if (target !== null) {
                    fire(target, 'dragenter', toX, toY);
                    // A drop target accepts by cancelling dragover.
                    if (!fire(target, 'dragover', toX, toY)) {
                      fire(target, 'drop', toX, toY);
                      result = 'dropped';
                    } else fire(target, 'dragleave', toX, toY);
                  }
                  fire(source, 'dragend', toX, toY);
                  return result;
                },
              };
            })()
            """;

    /// <summary>
    /// Registers the scripts every page runs before its own, for one <paramref name="userContext"/> or for every user context of the browser
    /// session when it is null. The worker opens each browser session through this, and standalone readers can still scope it to one user
    /// context. Upstream's <c>installPreloadScripts</c>.
    /// </summary>
    public static async Task InstallPreloadScriptsAsync(
        BiDiDriver driver,
        string? userContext = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        await Task.WhenAll(
                DocumentScripts.ReaderInitScripts.Select(script =>
                {
                    var parameters = new AddPreloadScriptCommandParameters($"() => {{ {script} }}");
                    if (userContext is not null)
                    {
                        parameters.UserContexts.Add(userContext);
                    }

                    return driver.Script.AddPreloadScriptAsync(parameters, null, cancellationToken);
                })
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one entry of the library in a browsing context, the top-level document of a tab or a frame's, and answers its JSON as a
    /// <typeparamref name="T"/>; <c>default</c> when the page answered no text. Upstream's <c>pageCall</c>.
    /// </summary>
    public static async Task<T?> PageCallAsync<T>(
        BiDiDriver driver,
        string context,
        string name,
        object?[] args,
        CancellationToken cancellationToken = default
    )
    {
        var result = await CallFunctionAsync(driver, context, name, args, cancellationToken).ConfigureAwait(false);
        return result is StringRemoteValue { Value: { } text }
            ? JsonSerializer.Deserialize<T>(text, WireOptions)
            : default;
    }

    /// <inheritdoc cref="PageCallAsync{T}(BiDiDriver, string, string, object?[], CancellationToken)"/>
    public static Task PageCallAsync(
        BiDiDriver driver,
        string context,
        string name,
        object?[] args,
        CancellationToken cancellationToken = default
    ) => PageCallAsync<JsonElement?>(driver, context, name, args, cancellationToken);

    /// <summary>The browsing context of the iframe that holds a document's focus; null when focus is in the document itself. Upstream's <c>focusedFrame</c>.</summary>
    public static async Task<string?> FocusedFrameAsync(
        BiDiDriver driver,
        string context,
        CancellationToken cancellationToken = default
    )
    {
        var result = await CallFunctionAsync(driver, context, "focusedFrame", [], cancellationToken)
            .ConfigureAwait(false);
        return result is WindowProxyRemoteValue window ? window.Value.BrowsingContextId : null;
    }

    /// <summary>Reads one document of a browsing context. Upstream's <c>pageRead</c>.</summary>
    public static async Task<ReadAnswer> PageReadAsync(
        BiDiDriver driver,
        string context,
        ReadOptions options,
        IReadOnlyList<string> selectors,
        bool base64,
        CancellationToken cancellationToken = default
    )
    {
        var result = await CallFunctionAsync(driver, context, "read", [options, selectors, base64], cancellationToken)
            .ConfigureAwait(false);
        var items = result is CollectionRemoteValue { Value: { } list } ? list.Select(item => item).ToList() : [];
        if (items.FirstOrDefault() is not StringRemoteValue { Value: { } text })
        {
            throw new PageCallException("the page answered the read with no data");
        }

        // The reader's own answer; the ids and nodes alignment is checked by the caller.
        var answer = Transfer.DecodeJsonTransfer<ReadAnswer>(text, WireOptions) ?? new ReadAnswer();
        answer.Frames = items
            .Skip(1)
            .Select(item => item is WindowProxyRemoteValue window ? window.Value.BrowsingContextId : null)
            .ToList();
        return answer;
    }

    /// <summary>
    /// Runs one entry in the context's current document through the library's handle there, installing the library first when the engine
    /// holds none for the context or the one it holds was made for a document that is gone. Every path runs the entry in the document the
    /// context shows when the call arrives, as a call that sends the whole library does. Upstream's <c>callFunction</c>.
    /// </summary>
    private static async Task<RemoteValue?> CallFunctionAsync(
        BiDiDriver driver,
        string context,
        string name,
        object?[] args,
        CancellationToken cancellationToken
    )
    {
        var kept = LibrariesOf(driver);
        var json = JsonSerializer.Serialize(args, WireOptions);

        // Taken before the first await: an input whose operation ends during the install reached nothing in the page.
        var sending = InputWindows.HoldInput();

        // Two tries: a navigation can replace the document between the install and the call once; a second time, the call sends the whole library.
        for (var tries = 0; tries < 2; tries += 1)
        {
            Task<string?> install;
            lock (kept)
            {
                if (!kept.TryGetValue(context, out install!) || install.IsFaulted)
                {
                    install = InstallLibraryAsync(driver, context);
                    kept[context] = install;
                    var made = install;

                    // An install that failed leaves nothing behind for the next call to reuse.
                    _ = made.ContinueWith(
                        failed =>
                        {
                            _ = failed.Exception;
                            lock (kept)
                            {
                                if (kept.TryGetValue(context, out var current) && current == made)
                                {
                                    kept.Remove(context);
                                }
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                }
            }

            string? handle;
            try
            {
                handle = await install.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (install.IsFaulted)
            {
                // A failed install is never kept for the next call to reuse.
                Forget(kept, context, install);
                throw;
            }

            if (handle is null)
            {
                Forget(kept, context, install);
                break;
            }

            try
            {
                return await SendCallAsync(
                        driver,
                        context,
                        sending,
                        LibraryByHandle,
                        name,
                        json,
                        handle,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (WebDriverBiDiErrorResponseException cause) when (cause.ErrorCode == ErrorCode.NoSuchHandle)
            {
                Forget(kept, context, install);
            }
        }

        return await SendCallAsync(driver, context, sending, LibraryCall, name, json, null, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The handles kept for <paramref name="driver"/>'s contexts; a context the browser destroyed drops its own. Upstream's <c>librariesOf</c>.</summary>
    private static Dictionary<string, Task<string?>> LibrariesOf(BiDiDriver driver)
    {
        lock (s_libraries)
        {
            if (s_libraries.TryGetValue(driver, out var kept))
            {
                return kept;
            }

            var map = new Dictionary<string, Task<string?>>(StringComparer.Ordinal);

            void ForgetContext(string id, IEnumerable<BrowsingContextInfo>? children)
            {
                lock (map)
                {
                    map.Remove(id);
                }

                foreach (var child in children ?? [])
                {
                    ForgetContext(child.BrowsingContextId, child.Children);
                }
            }

            _ = driver.BrowsingContext.OnContextDestroyed.AddObserver(info =>
                ForgetContext(info.BrowsingContextId, info.Children)
            );
            s_libraries.Add(driver, map);
            return map;
        }
    }

    private static void Forget(Dictionary<string, Task<string?>> kept, string context, Task<string?> install)
    {
        lock (kept)
        {
            if (kept.TryGetValue(context, out var current) && current == install)
            {
                kept.Remove(context);
            }
        }
    }

    /// <summary>
    /// Builds the library in the context's current document and answers the handle to it, or null when the protocol answered none: the
    /// caller then sends the whole library with its call instead. Upstream's <c>installLibrary</c>.
    /// </summary>
    private static async Task<string?> InstallLibraryAsync(BiDiDriver driver, string context)
    {
        var parameters = new CallFunctionCommandParameters(s_libraryInstall, new ContextTarget(context), false)
        {
            ResultOwnership = ResultOwnership.Root,
            SerializationOptions = new SerializationOptions { MaxObjectDepth = 0, MaxDomDepth = 0 },
        };
        var answer = await driver.Script.CallFunctionAsync(parameters).ConfigureAwait(false);
        return answer is EvaluateResultSuccess { Result: IObjectReferenceRemoteValue { Handle: { } handle } }
            ? handle
            : null;
    }

    /// <summary>
    /// Sends one library call, with the library's handle as <c>this</c> when there is one. The call may follow an install it waited for, and
    /// the input it is part of may have ended meanwhile: then it is never sent, so nothing reaches the page after the caller stopped
    /// waiting. Otherwise the input counts as sent from here (<paramref name="sending"/>). Upstream's <c>sendCall</c>.
    /// </summary>
    private static async Task<RemoteValue?> SendCallAsync(
        BiDiDriver driver,
        string context,
        Action sending,
        string declaration,
        string name,
        string json,
        string? handle,
        CancellationToken cancellationToken
    )
    {
        InputWindows.CheckInputWindow();
        sending();
        var parameters = new CallFunctionCommandParameters(declaration, new ContextTarget(context), true)
        {
            ResultOwnership = ResultOwnership.None,
            SerializationOptions = new SerializationOptions { MaxObjectDepth = 1, MaxDomDepth = 0 },
        };
        if (handle is not null)
        {
            parameters.ThisObject = new RemoteObjectReference(handle);
        }

        parameters.Arguments.Add(LocalValue.String(name));
        parameters.Arguments.Add(LocalValue.String(json));
        var answer = await driver.Script.CallFunctionAsync(parameters, null, cancellationToken).ConfigureAwait(false);
        return answer is EvaluateResultException failed
            ? throw new PageCallException(failed.ExceptionDetails.Text)
            : (answer as EvaluateResultSuccess)?.Result;
    }
}
