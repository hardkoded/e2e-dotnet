// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A Chromium page's fallback when the page declares top-level classes whose names shadow JavaScript built-ins (e2e-inc/e2e#3818).
/// Playwright's own in-page utility script and selector engines run in the page's main world and fail there with <c>Object.is is not
/// a function</c>. The port's engine scripts run in the same main world over CDP instead, with upstream's <c>withOwnBuiltins</c>
/// bindings, and Playwright element handles are bridged through utility-world content-script selector engines.
/// </summary>
internal sealed class PageWorld
{
    // The content-script engines that exchange elements with the CDP main-world bridge. They run in Playwright's utility world, whose
    // built-ins the page cannot shadow, and share their global store with the CDP session's utility-world context.
    public const string StashSelectorEngine = "e2e-iso-stash";

    public const string RefSelectorEngine = "e2e-iso-ref";

    public const string StashSelectorEngineSource = """
        () => {
          const queryAll = (root, group) => {
            const refs = (globalThis.__e2e_iso_refs ||= new Map());
            let list = refs.get(group);
            if (!list) {
              list = [];
              refs.set(group, list);
            }
            list.push(root);
            return [root];
          };
          return { queryAll, query: (root, group) => queryAll(root, group)[0] ?? null };
        }
        """;

    public const string RefSelectorEngineSource = """
        () => {
          const queryAll = (root, body) => {
            const at = body.lastIndexOf(":");
            const group = body.slice(0, at);
            const index = Number(body.slice(at + 1));
            const element = (globalThis.__e2e_iso_refs ||= new Map()).get(group)?.[index];
            return element && element.isConnected ? [element] : [];
          };
          return { queryAll, query: (root, body) => queryAll(root, body)[0] ?? null };
        }
        """;

    private static readonly ConditionalWeakTable<IPage, PageWorld> s_worlds = new();

    private static readonly ConditionalWeakTable<IElementHandle, ElementRef> s_refs = new();

    private static readonly ConditionalWeakTable<IFrame, FrameState> s_frameStates = new();

    private readonly IPage _page;

    private readonly SemaphoreSlim _attachGate = new(1, 1);

    private readonly object _gate = new();

    private readonly Dictionary<int, ContextState> _contexts = new();

    private readonly Dictionary<string, int> _mainByFrame = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _utilityByFrame = new(StringComparer.Ordinal);

    private readonly Dictionary<int, string> _globalByContext = new();

    private ICDPSession? _cdp;

    private volatile bool _shadowed;

    private PageWorld(IPage page)
    {
        _page = page;
    }

    private sealed record ContextState(int Id, string Name, string FrameId, string Type);

    private sealed class FrameState
    {
        public string? FrameId;
    }

    internal sealed class ElementRef(PageWorld world, IFrame frame, string group, int index)
    {
        public PageWorld World { get; } = world;

        public IFrame Frame { get; } = frame;

        public string Group { get; } = group;

        public int Index { get; } = index;

        public string? MainObjectId { get; set; }

        public int MainContextId { get; set; }
    }

    /// <summary>Whether this page is known to declare classes that shadow the built-ins Playwright's in-page scripts need.</summary>
    public bool IsShadowed => _shadowed;

    /// <summary>Marks the page as shadowed after one of its in-page scripts failed the way such a page makes Playwright fail.</summary>
    public void MarkShadowed() => _shadowed = true;

    /// <summary>Marks <paramref name="page"/> shadowed for its frame helpers.</summary>
    public static void MarkShadowed(IPage page) => For(page).MarkShadowed();

    /// <summary>Whether <paramref name="page"/> is already known to shadow built-ins.</summary>
    public static bool IsPageShadowed(IPage page) => TryGet(page)?.IsShadowed == true;

    // Lexical shadowing (class Object {}, class Symbol {}, ...) leaves the global properties native but hides them from unqualified
    // identifiers. A page that replaced the global properties themselves is issue #4499, not this fallback.
    private const string ShadowingExpression = """
        (() => {
          try {
            const native = typeof globalThis.Object.is === "function"
              && globalThis.Symbol.iterator !== undefined
              && typeof globalThis.Map.prototype.set === "function"
              && typeof globalThis.Set.prototype.add === "function"
              && typeof globalThis.Promise.resolve === "function"
              && typeof globalThis.Array.isArray === "function"
              && typeof globalThis.JSON.stringify === "function"
              && typeof globalThis.Element.prototype.getAttribute === "function"
              && typeof globalThis.HTMLElement.prototype.click === "function"
              && typeof globalThis.Event.prototype.preventDefault === "function"
              && typeof globalThis.Document.prototype.querySelector === "function"
              && globalThis.Node.ELEMENT_NODE !== undefined;
            if (!native) return false;
            return typeof Object.is !== "function"
              || typeof Symbol.iterator !== "symbol"
              || typeof Map.prototype.set !== "function"
              || typeof Set.prototype.add !== "function"
              || typeof Promise.resolve !== "function"
              || typeof Array.isArray !== "function"
              || typeof JSON.stringify !== "function"
              || typeof Element.prototype.getAttribute !== "function"
              || typeof HTMLElement.prototype.click !== "function"
              || typeof Event.prototype.preventDefault !== "function"
              || typeof Document.prototype.querySelector !== "function"
              || Node.ELEMENT_NODE === undefined;
          } catch {
            return false;
          }
        })()
        """;

    /// <summary>
    /// Whether <paramref name="page"/> declares top-level classes that shadow the built-ins Playwright's in-page scripts need,
    /// checked in the main world over CDP. A page that already triggered the fallback is known without another check.
    /// </summary>
    [SlopwatchSuppress("SW003", "A page or frame that went away while asked has no answer to give")]
    public static async Task<bool> IsShadowingBuiltinsAsync(IPage page)
    {
        var world = TryGet(page);
        if (world is { IsShadowed: true })
        {
            return true;
        }

        if (!IsChromium(page) || page.IsClosed)
        {
            return false;
        }

        world ??= For(page);
        try
        {
            var cdp = await world.CdpAsync().ConfigureAwait(false);
            var contextId = await world.MainContextIdAsync(page.MainFrame).ConfigureAwait(false);
            var response = await cdp.SendAsync(
                    "Runtime.evaluate",
                    new Dictionary<string, object>
                    {
                        ["contextId"] = contextId,
                        ["expression"] = ShadowingExpression,
                        ["returnByValue"] = true,
                    }
                )
                .ConfigureAwait(false);
            if (
                response is { } root
                && root.TryGetProperty("result", out var result)
                && result.TryGetProperty("value", out var value)
                && value.ValueKind is JsonValueKind.True
            )
            {
                world.MarkShadowed();
                return true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A page or frame that went away while it was asked has no answer to give.
        }

        return false;
    }

    /// <summary>A fresh stash group id.</summary>
    public static string NewGroup() => Guid.NewGuid().ToString("N");

    /// <summary>The selector that makes a locator query stash each match in the utility-world store under <paramref name="group"/>.</summary>
    public static string StashSelector(string group) => StashSelectorEngine + "=" + group;

    /// <summary>The selector that resolves one stashed element back to a Playwright locator match.</summary>
    public static string RefSelector(string group, int index) => RefSelectorEngine + "=" + group + ":" + index;

    /// <summary>Whether this page is Chromium, the only browser whose CDP main-world fallback exists.</summary>
    public static bool IsChromium(IPage page)
    {
        try
        {
            return string.Equals(
                page.Context.Browser?.BrowserType.Name,
                "chromium",
                StringComparison.OrdinalIgnoreCase
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static PageWorld? TryGet(IPage page)
    {
        return s_worlds.TryGetValue(page, out var world) ? world : null;
    }

    private static PageWorld For(IPage page)
    {
        return s_worlds.GetValue(page, static key => new PageWorld(key));
    }

    /// <summary>Registers <paramref name="handle"/> as the element stashed under (<paramref name="group"/>, <paramref name="index"/>).</summary>
    public static void Track(IElementHandle handle, IFrame frame, string group, int index)
    {
        s_refs.AddOrUpdate(handle, new ElementRef(For(frame.Page), frame, group, index));
    }

    /// <summary>Caches every tracked handle's main-world object and releases the utility-world group it came from.</summary>
    public static async Task CacheGroupAsync(IFrame frame, string group, IReadOnlyList<IElementHandle> handles)
    {
        var world = For(frame.Page);
        try
        {
            foreach (var handle in handles)
            {
                if (s_refs.TryGetValue(handle, out var elementRef))
                {
                    await world.MainObjectIdAsync(elementRef).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            await world.ForgetGroupAsync(frame, group).ConfigureAwait(false);
        }
    }

    /// <summary>Schedules release of a query's utility-world group once the query settles.</summary>
    [SlopwatchSuppress("SW003", "An abandoned query's fault is observed by DisposeAllWhenSettled")]
    public static async Task ForgetGroupWhenSettledAsync(IFrame frame, string group, Task query)
    {
        try
        {
            await query.ConfigureAwait(false);
        }
        catch
        {
            // The caller handles the abandoned query's fault.
        }

        await For(frame.Page).ForgetGroupAsync(frame, group).ConfigureAwait(false);
    }

    /// <summary>Removes a stash group after its handles have their main-world objects cached.</summary>
    [SlopwatchSuppress("SW003", "A group whose document is gone has already been released with it")]
    internal async Task ForgetGroupAsync(IFrame frame, string group)
    {
        try
        {
            var cdp = await CdpAsync().ConfigureAwait(false);
            var context = await UtilityContextIdAsync(frame).ConfigureAwait(false);
            await cdp.SendAsync(
                    "Runtime.evaluate",
                    new Dictionary<string, object>
                    {
                        ["contextId"] = context,
                        ["expression"] = "globalThis.__e2e_iso_refs?.delete(" + JsonSerializer.Serialize(group) + ")",
                        ["returnByValue"] = true,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The document or utility world is already gone.
        }
    }

    /// <summary>The frame of an element handle, read from the bridge when the handle was tracked there (Playwright's own owner-frame read fails on shadowed pages).</summary>
    public static async Task<IFrame?> OwnerFrameAsync(IElementHandle handle)
    {
        if (s_refs.TryGetValue(handle, out var elementRef))
        {
            return elementRef.Frame;
        }

        return await handle.OwnerFrameAsync().ConfigureAwait(false);
    }

    /// <summary>Runs a script in a frame's main world, falling back to CDP with native built-ins when the page shadows them.</summary>
    public static async Task<T> FrameEvaluateAsync<T>(IFrame frame, string script, object? arg = null)
    {
        var world = TryGet(frame.Page);
        if (world is { IsShadowed: true })
        {
            return await world.FrameEvaluateCoreAsync<T>(frame, script, arg, ownBuiltins: true).ConfigureAwait(false);
        }

        try
        {
            return arg is null
                ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
                : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (IsChromium(frame.Page) && WebErrors.IsPageUtilityFailure(ex))
        {
            if (!await IsShadowingBuiltinsAsync(frame.Page).ConfigureAwait(false))
            {
                throw;
            }

            return await For(frame.Page)
                .FrameEvaluateCoreAsync<T>(frame, script, arg, ownBuiltins: true)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Runs a script in a frame's main world for a side effect, falling back to CDP when needed.</summary>
    public static async Task FrameRunAsync(IFrame frame, string script, object? arg = null)
    {
        await FrameEvaluateAsync<JsonElement?>(frame, script, arg).ConfigureAwait(false);
    }

    /// <summary>Runs a script in the page's main frame, falling back to CDP when the page shadows built-ins.</summary>
    public static Task<T> PageEvaluateAsync<T>(IPage page, string script, object? arg = null) =>
        FrameEvaluateAsync<T>(page.MainFrame, script, arg);

    /// <summary>Runs a script in the page's main frame for a side effect.</summary>
    public static async Task PageRunAsync(IPage page, string script, object? arg = null)
    {
        await PageEvaluateAsync<JsonElement?>(page, script, arg).ConfigureAwait(false);
    }

    /// <summary>Runs a raw expression in a frame's main world over CDP (no WithOwnBuiltins wrapping; the expression captures natives itself).</summary>
    public static async Task<T?> FrameEvaluateRawAsync<T>(IFrame frame, string script, object? arg = null)
    {
        var world = TryGet(frame.Page);
        if (world is { IsShadowed: true })
        {
            return await world.FrameEvaluateCoreAsync<T>(frame, script, arg, ownBuiltins: false).ConfigureAwait(false);
        }

        try
        {
            return arg is null
                ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
                : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (IsChromium(frame.Page) && WebErrors.IsPageUtilityFailure(ex))
        {
            if (!await IsShadowingBuiltinsAsync(frame.Page).ConfigureAwait(false))
            {
                throw;
            }

            return await For(frame.Page)
                .FrameEvaluateCoreAsync<T>(frame, script, arg, ownBuiltins: false)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Runs an element script in its main world, falling back to CDP when the page shadows built-ins.</summary>
    public static async Task<T> ElementEvaluateAsync<T>(IElementHandle element, string script, object? arg = null)
    {
        if (s_refs.TryGetValue(element, out var elementRef) && elementRef.World.IsShadowed)
        {
            return await elementRef.World.ElementEvaluateCoreAsync<T>(elementRef, script, arg).ConfigureAwait(false);
        }

        try
        {
            return arg is null
                ? await element.EvaluateAsync<T>(script).ConfigureAwait(false)
                : await element.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
        }
        catch (PlaywrightException ex)
            when (s_refs.TryGetValue(element, out elementRef)
                && IsChromium(elementRef.Frame.Page)
                && WebErrors.IsPageUtilityFailure(ex)
            )
        {
            if (!await IsShadowingBuiltinsAsync(elementRef.Frame.Page).ConfigureAwait(false))
            {
                throw;
            }

            return await elementRef.World.ElementEvaluateCoreAsync<T>(elementRef, script, arg).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs an element script whose argument carries the element list under <c>elements</c>, falling back to CDP with the handlers as
    /// object references.
    /// </summary>
    public static async Task<T> ElementsFunctionAsync<T>(
        IReadOnlyList<IElementHandle> elements,
        string script,
        Func<object> normalArg,
        object? fallbackArg = null
    )
    {
        var first = elements[0];
        if (!s_refs.TryGetValue(first, out var elementRef) || !elementRef.World.IsShadowed)
        {
            return await first.EvaluateAsync<T>(script, normalArg()).ConfigureAwait(false);
        }

        var cdp = await elementRef.World.CdpAsync().ConfigureAwait(false);
        var firstId = await elementRef.World.MainObjectIdAsync(elementRef).ConfigureAwait(false);
        var arguments = new List<object>
        {
            fallbackArg is null
                ? new Dictionary<string, object> { ["value"] = new Dictionary<string, object>() }
                : CdpArgument(fallbackArg),
        };
        foreach (var element in elements)
        {
            arguments.Add(
                new Dictionary<string, object>
                {
                    ["objectId"] = await elementRef.World.MainObjectIdOfAsync(element).ConfigureAwait(false),
                }
            );
        }

        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = firstId,
            ["functionDeclaration"] =
                "function(arg, ...els) { if (arg !== null && arg !== undefined) arg.elements = els; return ("
                + OwnBuiltins.WithOwnBuiltins(script)
                + ")(this, arg); }",
            ["arguments"] = arguments.ToArray(),
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await cdp.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    /// <summary>Whether two match lists name the same elements in the same order.</summary>
    public static async Task<bool> SameElementsAsync(
        IReadOnlyList<IElementHandle> first,
        IReadOnlyList<IElementHandle> second
    )
    {
        if (
            first[0] is { } firstElement
            && s_refs.TryGetValue(firstElement, out var elementRef)
            && elementRef.World.IsShadowed
        )
        {
            var world = elementRef.World;
            var cdp = await world.CdpAsync().ConfigureAwait(false);
            var firstId = await world.MainObjectIdAsync(elementRef).ConfigureAwait(false);
            var arguments = new List<object>();
            for (var i = 1; i < first.Count; i++)
            {
                arguments.Add(
                    new Dictionary<string, object>
                    {
                        ["objectId"] = await world.MainObjectIdOfAsync(first[i]).ConfigureAwait(false),
                    }
                );
            }

            foreach (var element in second)
            {
                arguments.Add(
                    new Dictionary<string, object>
                    {
                        ["objectId"] = await world.MainObjectIdOfAsync(element).ConfigureAwait(false),
                    }
                );
            }

            var count = first.Count;
            var parameters = new Dictionary<string, object>
            {
                ["objectId"] = firstId,
                ["functionDeclaration"] =
                    "function() { const n = "
                    + count
                    + "; for (let i = 0; i < n; i++) { const read = i === 0 ? this : arguments[i - 1]; const again = arguments[(n - 1) + i]; if (read !== again) return false; } return true; }",
                ["arguments"] = arguments.ToArray(),
                ["returnByValue"] = true,
            };
            var response = await cdp.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
            return ConvertResult<bool>(response);
        }

        return await first[0]
            .EvaluateAsync<bool>(
                "(_, { read, again }) => read.every((element, at) => element === again[at])",
                new { read = first, again = second }
            )
            .ConfigureAwait(false);
    }

    /// <summary>Runs an element script returning an element or null, resolving the result back to a Playwright handle.</summary>
    public static async Task<IElementHandle?> ElementEvaluateHandleAsync(
        IElementHandle element,
        string script,
        object? arg = null
    )
    {
        if (s_refs.TryGetValue(element, out var elementRef) && elementRef.World.IsShadowed)
        {
            return await elementRef.World.ElementEvaluateHandleCoreAsync(elementRef, script, arg).ConfigureAwait(false);
        }

        try
        {
            var picked = arg is null
                ? await element.EvaluateHandleAsync(script).ConfigureAwait(false)
                : await element.EvaluateHandleAsync(script, arg).ConfigureAwait(false);
            if (picked is IElementHandle pickedElement)
            {
                return pickedElement;
            }

            WebSupport.DisposeQuietly(picked);
            return null;
        }
        catch (PlaywrightException ex)
            when (s_refs.TryGetValue(element, out elementRef)
                && IsChromium(elementRef.Frame.Page)
                && WebErrors.IsPageUtilityFailure(ex)
            )
        {
            if (!await IsShadowingBuiltinsAsync(elementRef.Frame.Page).ConfigureAwait(false))
            {
                throw;
            }

            return await elementRef.World.ElementEvaluateHandleCoreAsync(elementRef, script, arg).ConfigureAwait(false);
        }
    }

    private async Task EnsureAttachedAsync()
    {
        if (_cdp is not null)
        {
            return;
        }

        await _attachGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_cdp is not null)
            {
                return;
            }

            if (_page.IsClosed)
            {
                throw new EngineException(EngineErrorCodes.EngineFailure, "the page is closed", retryable: false);
            }

            var cdp = await _page.Context.NewCDPSessionAsync(_page).ConfigureAwait(false);
            try
            {
                cdp.Event("Runtime.executionContextCreated").OnEvent += OnContextCreated;
                cdp.Event("Runtime.executionContextDestroyed").OnEvent += OnContextDestroyed;
                cdp.Event("Runtime.executionContextsCleared").OnEvent += OnContextsCleared;
                await cdp.SendAsync("Runtime.enable").ConfigureAwait(false);
                _page.Close += (_, _) => _ = DetachQuietlyAsync(cdp);
                _cdp = cdp;
            }
            catch
            {
                await DetachQuietlyAsync(cdp).ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _attachGate.Release();
        }
    }

    [SlopwatchSuppress("SW003", "The target is already gone when its CDP session detaches")]
    private static async Task DetachQuietlyAsync(ICDPSession cdp)
    {
        try
        {
            await cdp.DetachAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The target is already gone.
        }
    }

    private void OnContextCreated(object? sender, JsonElement? payload)
    {
        if (payload is not { } value || !value.TryGetProperty("context", out var context))
        {
            return;
        }

        var id = context.GetProperty("id").GetInt32();
        var name = context.TryGetProperty("name", out var nameValue)
            ? nameValue.GetString() ?? string.Empty
            : string.Empty;
        var frameId =
            context.TryGetProperty("auxData", out var aux) && aux.TryGetProperty("frameId", out var frame)
                ? frame.GetString() ?? string.Empty
                : string.Empty;
        var type =
            context.TryGetProperty("auxData", out aux) && aux.TryGetProperty("type", out var kind)
                ? kind.GetString() ?? string.Empty
                : string.Empty;
        lock (_gate)
        {
            _contexts[id] = new ContextState(id, name, frameId, type);
            if (type == "default")
            {
                _mainByFrame[frameId] = id;
            }
            else if (name.StartsWith("__playwright_utility_world", StringComparison.Ordinal))
            {
                _utilityByFrame[frameId] = id;
            }

            _globalByContext.Remove(id);
        }
    }

    private void OnContextDestroyed(object? sender, JsonElement? payload)
    {
        if (payload is not { } value)
        {
            return;
        }

        var id = value.TryGetProperty("executionContextId", out var idValue) ? idValue.GetInt32() : -1;
        if (id < 0)
        {
            return;
        }

        lock (_gate)
        {
            _contexts.Remove(id);
            _globalByContext.Remove(id);
            foreach (var key in _mainByFrame.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
            {
                _mainByFrame.Remove(key);
            }

            foreach (var key in _utilityByFrame.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
            {
                _utilityByFrame.Remove(key);
            }
        }
    }

    private void OnContextsCleared(object? sender, JsonElement? payload)
    {
        lock (_gate)
        {
            _contexts.Clear();
            _mainByFrame.Clear();
            _utilityByFrame.Clear();
            _globalByContext.Clear();
        }
    }

    private async Task<string> FrameIdAsync(IFrame frame)
    {
        if (s_frameStates.TryGetValue(frame, out var existing) && existing.FrameId is { } known)
        {
            return known;
        }

        var cdp = await CdpAsync().ConfigureAwait(false);
        var chain = new List<IFrame>();
        for (var current = frame; current is not null; current = current.ParentFrame)
        {
            chain.Insert(0, current);
        }

        var tree = await cdp.SendAsync("Page.getFrameTree").ConfigureAwait(false);
        if (
            tree is not { } response
            || !response.TryGetProperty("frameTree", out var root)
            || chain.Count == 0
            || !ReferenceEquals(chain[0], _page.MainFrame)
        )
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the frame could not be mapped to its CDP frame",
                retryable: true
            );
        }

        var node = root;
        for (var i = 1; i < chain.Count; i++)
        {
            var wanted = chain[i];
            JsonElement? chosen = null;
            if (node.TryGetProperty("childFrames", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                var candidates = new List<JsonElement>();
                foreach (var child in children.EnumerateArray())
                {
                    if (
                        child.TryGetProperty("frame", out var childFrame)
                        && childFrame.TryGetProperty("url", out var url)
                        && string.Equals(url.GetString(), wanted.Url, StringComparison.Ordinal)
                    )
                    {
                        candidates.Add(child);
                    }
                }

                if (candidates.Count == 1)
                {
                    chosen = candidates[0];
                }
                else if (candidates.Count > 1)
                {
                    var siblings = (wanted.ParentFrame?.ChildFrames ?? [])
                        .Where(child => child.Url == wanted.Url)
                        .ToList();
                    var index = siblings.IndexOf(wanted);
                    if (index >= 0 && index < candidates.Count)
                    {
                        chosen = candidates[index];
                    }
                }

                if (chosen is null && wanted.ParentFrame is { } parent)
                {
                    var index = parent.ChildFrames.ToList().IndexOf(wanted);
                    var all = children.EnumerateArray().ToList();
                    if (index >= 0 && index < all.Count)
                    {
                        chosen = all[index];
                    }
                }
            }

            if (chosen is not { } next || !next.TryGetProperty("frame", out var frameNode))
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "the frame could not be mapped to its CDP frame",
                    retryable: true
                );
            }

            node = next;
        }

        var id = node.GetProperty("frame").GetProperty("id").GetString()
            ?? throw new EngineException(EngineErrorCodes.EngineFailure, "the frame has no CDP id", retryable: true);
        var state = s_frameStates.GetValue(frame, static _ => new FrameState());
        state.FrameId = id;
        return id;
    }

    [SlopwatchSuppress("SW003", "A frame that cannot be queried still gets a utility world when Playwright needs it")]
    private async Task<int> ContextIdAsync(IFrame frame, bool utility)
    {
        await EnsureAttachedAsync().ConfigureAwait(false);
        var frameId = await FrameIdAsync(frame).ConfigureAwait(false);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            lock (_gate)
            {
                var map = utility ? _utilityByFrame : _mainByFrame;
                if (map.TryGetValue(frameId, out var id) && _contexts.ContainsKey(id))
                {
                    return id;
                }
            }

            if (attempt == 0 && utility)
            {
                // Playwright creates a frame's utility world on its first selector query.
                try
                {
                    var roots = await frame.Locator(":root").ElementHandlesAsync().ConfigureAwait(false);
                    foreach (var root in roots)
                    {
                        WebSupport.DisposeQuietly(root);
                    }
                }
                catch (PlaywrightException)
                {
                    // A frame that cannot be queried still gets its utility world when Playwright next needs it.
                }
            }
            else if (attempt == 10)
            {
                var cdp = await CdpAsync().ConfigureAwait(false);
                await cdp.SendAsync("Runtime.enable").ConfigureAwait(false);
            }

            await Task.Delay(5).ConfigureAwait(false);
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            utility ? "the frame has no Playwright utility world" : "the frame has no main world",
            retryable: true
        );
    }

    private async Task<ICDPSession> CdpAsync()
    {
        await EnsureAttachedAsync().ConfigureAwait(false);
        return _cdp!;
    }

    private async Task<int> MainContextIdAsync(IFrame frame) =>
        await ContextIdAsync(frame, utility: false).ConfigureAwait(false);

    private async Task<int> UtilityContextIdAsync(IFrame frame) =>
        await ContextIdAsync(frame, utility: true).ConfigureAwait(false);

    private async Task<string> GlobalObjectIdAsync(int contextId)
    {
        lock (_gate)
        {
            if (_globalByContext.TryGetValue(contextId, out var known))
            {
                return known;
            }
        }

        var cdp = await CdpAsync().ConfigureAwait(false);
        var response = await cdp.SendAsync(
                "Runtime.evaluate",
                new Dictionary<string, object> { ["contextId"] = contextId, ["expression"] = "globalThis" }
            )
            .ConfigureAwait(false);
        var objectId = response?.GetProperty("result").GetProperty("objectId").GetString();
        if (objectId is null)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the page's global object is unavailable",
                retryable: true
            );
        }

        lock (_gate)
        {
            _globalByContext[contextId] = objectId;
        }

        return objectId;
    }

    private async Task<T> FrameEvaluateCoreAsync<T>(IFrame frame, string script, object? arg, bool ownBuiltins)
    {
        var cdp = await CdpAsync().ConfigureAwait(false);
        var contextId = await MainContextIdAsync(frame).ConfigureAwait(false);
        var globalId = await GlobalObjectIdAsync(contextId).ConfigureAwait(false);
        var wrapped = ownBuiltins ? OwnBuiltins.WithOwnBuiltins(script) : script;
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = globalId,
            ["functionDeclaration"] = "function(__arg) { return (" + wrapped + ")(__arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await cdp.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    /// <summary>
    /// Runs the web reader's <c>PageScript.Collect</c> in a shadowed frame's main world and returns its metadata together with the
    /// element list the read left in the page.
    /// </summary>
    public static async Task<(JsonElement Sent, ElementList? List)> CollectDocumentAsync(
        IFrame frame,
        object options,
        bool publish,
        bool base64
    )
    {
        var world = For(frame.Page);
        var cdp = await world.CdpAsync().ConfigureAwait(false);
        var contextId = await world.MainContextIdAsync(frame).ConfigureAwait(false);
        var globalId = await world.GlobalObjectIdAsync(contextId).ConfigureAwait(false);
        var result = await cdp.SendAsync(
                "Runtime.callFunctionOn",
                new Dictionary<string, object>
                {
                    ["objectId"] = globalId,
                    ["functionDeclaration"] =
                        "function(__arg) { return (" + OwnBuiltins.WithOwnBuiltins(PageScript.Collect) + ")(__arg); }",
                    ["arguments"] = new object[] { CdpArgument(options) },
                    ["returnByValue"] = false,
                    ["awaitPromise"] = true,
                }
            )
            .ConfigureAwait(false);
        var resultObject = ObjectResult(result)
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the document read returned no result",
                retryable: true
            );
        try
        {
            var metadata = await cdp.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = resultObject,
                        ["functionDeclaration"] =
                            "function(base64) { return ("
                            + OwnBuiltins.WithOwnBuiltins(ReadNode.TransferDocumentMetadataFunction)
                            + ")(this, base64); }",
                        ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = base64 } },
                        ["returnByValue"] = true,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            var sent = ConvertResult<JsonElement>(metadata);
            ElementList? list = null;
            if (publish)
            {
                var elements = await cdp.SendAsync(
                        "Runtime.callFunctionOn",
                        new Dictionary<string, object>
                        {
                            ["objectId"] = resultObject,
                            ["functionDeclaration"] = "function() { return this.elements ?? null; }",
                            ["arguments"] = Array.Empty<object>(),
                            ["returnByValue"] = false,
                            ["awaitPromise"] = true,
                        }
                    )
                    .ConfigureAwait(false);
                if (ObjectResult(elements) is { } elementsObject)
                {
                    list = new ElementList(world, frame, elementsObject);
                }
            }

            return (sent, list);
        }
        finally
        {
            await ReleaseAsync(cdp, resultObject).ConfigureAwait(false);
        }
    }

    /// <summary>Fetches one element of an observation's main-world elements array and resolves it to a tracked Playwright handle.</summary>
    internal async Task<IElementHandle> FetchArrayElementAsync(IFrame frame, string arrayObjectId, int index)
    {
        var cdp = await CdpAsync().ConfigureAwait(false);
        var response = await cdp.SendAsync(
                "Runtime.callFunctionOn",
                new Dictionary<string, object>
                {
                    ["objectId"] = arrayObjectId,
                    ["functionDeclaration"] = "function(index) { return this[index] ?? null; }",
                    ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = index } },
                    ["returnByValue"] = false,
                    ["awaitPromise"] = true,
                }
            )
            .ConfigureAwait(false);
        var elementObject = ObjectResult(response)
            ?? throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"observation node {index} lost its element",
                retryable: true
            );
        var stored = false;
        try
        {
            var described = await cdp.SendAsync(
                    "DOM.describeNode",
                    new Dictionary<string, object> { ["objectId"] = elementObject }
                )
                .ConfigureAwait(false);
            if (
                described is not { } nodeResponse
                || !nodeResponse.GetProperty("node").TryGetProperty("nodeType", out var nodeType)
                || nodeType.GetInt32() != 1
            )
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    $"observation node {index} lost its element",
                    retryable: true
                );
            }

            var backend = nodeResponse.GetProperty("node").GetProperty("backendNodeId").GetInt32();
            var utilityContext = await UtilityContextIdAsync(frame).ConfigureAwait(false);
            var resolved = await cdp.SendAsync(
                    "DOM.resolveNode",
                    new Dictionary<string, object>
                    {
                        ["backendNodeId"] = backend,
                        ["executionContextId"] = utilityContext,
                    }
                )
                .ConfigureAwait(false);
            var utilityObject = resolved?.GetProperty("object").GetProperty("objectId").GetString();
            if (utilityObject is null)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    $"observation node {index} lost its element",
                    retryable: true
                );
            }

            var mainContext = await MainContextIdAsync(frame).ConfigureAwait(false);
            var group = NewGroup();
            await cdp.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = utilityObject,
                        ["functionDeclaration"] =
                            "function(group) { const refs = (globalThis.__e2e_iso_refs ||= new Map()); refs.set(group, [this]); return true; }",
                        ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = group } },
                        ["returnByValue"] = true,
                    }
                )
                .ConfigureAwait(false);
            await ReleaseAsync(cdp, utilityObject).ConfigureAwait(false);
            try
            {
                stored = true;
                return await ResolveHandleAsync(frame, group, 0, elementObject, mainContext).ConfigureAwait(false);
            }
            finally
            {
                await ForgetGroupAsync(frame, group).ConfigureAwait(false);
            }
        }
        catch (PlaywrightException ex)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"observation node {index} lost its element",
                retryable: true,
                ex
            );
        }
        finally
        {
            if (!stored)
            {
                await ReleaseAsync(cdp, elementObject).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Releases one CDP object handle the observation fallback kept alive.</summary>
    internal async Task ReleaseObjectAsync(string objectId)
    {
        if (_cdp is null)
        {
            return;
        }

        await ReleaseAsync(_cdp, objectId).ConfigureAwait(false);
    }

    private static string? ObjectResult(JsonElement? response)
    {
        if (response is not { } root)
        {
            return null;
        }

        if (root.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        return root.TryGetProperty("result", out var result) && result.TryGetProperty("objectId", out var objectId)
            ? objectId.GetString()
            : null;
    }

    private async Task<string> MainObjectIdOfAsync(IElementHandle handle)
    {
        if (!s_refs.TryGetValue(handle, out var elementRef))
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the element was not created through the page fallback",
                retryable: true
            );
        }

        return await MainObjectIdAsync(elementRef).ConfigureAwait(false);
    }

    private async Task<string> MainObjectIdAsync(ElementRef element)
    {
        var contextId = await MainContextIdAsync(element.Frame).ConfigureAwait(false);
        if (element.MainObjectId is { } known && element.MainContextId == contextId)
        {
            return known;
        }

        var cdp = await CdpAsync().ConfigureAwait(false);
        var utilityObject = await UtilityObjectIdAsync(element).ConfigureAwait(false);
        JsonElement? described;
        try
        {
            described = await cdp.SendAsync(
                    "DOM.describeNode",
                    new Dictionary<string, object> { ["objectId"] = utilityObject }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync(cdp, utilityObject).ConfigureAwait(false);
        }

        var backendNodeId = described?.GetProperty("node").GetProperty("backendNodeId").GetInt32()
            ?? throw StaleElement();
        var resolved = await cdp.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object> { ["backendNodeId"] = backendNodeId, ["executionContextId"] = contextId }
            )
            .ConfigureAwait(false);
        var objectId = resolved?.GetProperty("object").GetProperty("objectId").GetString() ?? throw StaleElement();
        element.MainObjectId = objectId;
        element.MainContextId = contextId;
        return objectId;
    }

    private async Task<string> UtilityObjectIdAsync(ElementRef element)
    {
        var cdp = await CdpAsync().ConfigureAwait(false);
        var contextId = await UtilityContextIdAsync(element.Frame).ConfigureAwait(false);
        var group = JsonSerializer.Serialize(element.Group);
        var expression =
            "(() => { const list = globalThis.__e2e_iso_refs?.get("
            + group
            + "); return list?.["
            + element.Index
            + "] ?? null; })()";
        var response = await cdp.SendAsync(
                "Runtime.evaluate",
                new Dictionary<string, object>
                {
                    ["contextId"] = contextId,
                    ["expression"] = expression,
                    ["returnByValue"] = false,
                }
            )
            .ConfigureAwait(false);
        if (response is not { } value)
        {
            throw StaleElement();
        }

        if (value.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        var result = value.GetProperty("result");
        if (
            !result.TryGetProperty("objectId", out var objectId)
            || objectId.GetString() is not { } id
            || id.Length == 0
        )
        {
            throw StaleElement();
        }

        return id;
    }

    private async Task<T> ElementEvaluateCoreAsync<T>(ElementRef element, string script, object? arg)
    {
        var cdp = await CdpAsync().ConfigureAwait(false);
        var objectId = await MainObjectIdAsync(element).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] =
                "function(__arg) { return (" + OwnBuiltins.WithOwnBuiltins(script) + ")(this, __arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await cdp.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    private async Task<IElementHandle?> ElementEvaluateHandleCoreAsync(ElementRef element, string script, object? arg)
    {
        var cdp = await CdpAsync().ConfigureAwait(false);
        var objectId = await MainObjectIdAsync(element).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] =
                "function(__arg) { return (" + OwnBuiltins.WithOwnBuiltins(script) + ")(this, __arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = false,
            ["awaitPromise"] = true,
        };
        var response = await cdp.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        if (response is not { } root)
        {
            return null;
        }

        if (root.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        var result = root.GetProperty("result");
        if (
            !result.TryGetProperty("objectId", out var objectIdValue)
            || objectIdValue.GetString() is not { } resultObject
        )
        {
            return null;
        }

        var described = await cdp.SendAsync(
                "DOM.describeNode",
                new Dictionary<string, object> { ["objectId"] = resultObject }
            )
            .ConfigureAwait(false);
        if (
            described is not { } nodeResponse
            || !nodeResponse.GetProperty("node").TryGetProperty("nodeType", out var nodeType)
            || nodeType.GetInt32() != 1
        )
        {
            await ReleaseAsync(cdp, resultObject).ConfigureAwait(false);
            return null;
        }

        var backend = nodeResponse.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        var resultContext = await MainContextIdAsync(element.Frame).ConfigureAwait(false);
        var utilityContext = await UtilityContextIdAsync(element.Frame).ConfigureAwait(false);
        var resolved = await cdp.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object> { ["backendNodeId"] = backend, ["executionContextId"] = utilityContext }
            )
            .ConfigureAwait(false);
        var utilityObject = resolved?.GetProperty("object").GetProperty("objectId").GetString();
        if (utilityObject is null)
        {
            await ReleaseAsync(cdp, resultObject).ConfigureAwait(false);
            return null;
        }

        var group = NewGroup();
        await cdp.SendAsync(
                "Runtime.callFunctionOn",
                new Dictionary<string, object>
                {
                    ["objectId"] = utilityObject,
                    ["functionDeclaration"] =
                        "function(group) { const refs = (globalThis.__e2e_iso_refs ||= new Map()); refs.set(group, [this]); return true; }",
                    ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = group } },
                    ["returnByValue"] = true,
                }
            )
            .ConfigureAwait(false);
        await ReleaseAsync(cdp, utilityObject).ConfigureAwait(false);
        try
        {
            return await ResolveHandleAsync(element.Frame, group, 0, resultObject, resultContext).ConfigureAwait(false);
        }
        finally
        {
            await ForgetGroupAsync(element.Frame, group).ConfigureAwait(false);
        }
    }

    /// <summary>Resolves a stashed element back to a Playwright element handle, throwing <c>NODE_STALE</c> when it left the document.</summary>
    public static async Task<IElementHandle> ResolveHandleAsync(
        IFrame frame,
        string group,
        int index,
        string? mainObjectId = null,
        int? mainContextId = null
    )
    {
        var handles = await frame.Locator(RefSelector(group, index)).ElementHandlesAsync().ConfigureAwait(false);
        if (handles.Count == 0)
        {
            throw StaleElement();
        }

        for (var i = 1; i < handles.Count; i++)
        {
            WebSupport.DisposeQuietly(handles[i]);
        }

        var elementRef = new ElementRef(For(frame.Page), frame, group, index)
        {
            MainObjectId = mainObjectId,
            MainContextId = mainContextId ?? 0,
        };
        s_refs.AddOrUpdate(handles[0], elementRef);
        return handles[0];
    }

    private static Dictionary<string, object> CdpArgument(object? arg)
    {
        if (arg is null)
        {
            return new Dictionary<string, object> { ["unserializableValue"] = "undefined" };
        }

        return new Dictionary<string, object>
        {
            ["value"] = JsonSerializer.SerializeToElement(arg, JsonDefaults.Options),
        };
    }

    private static T ConvertResult<T>(JsonElement? response)
    {
        if (response is not { } root)
        {
            return default!;
        }

        if (root.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        if (!root.TryGetProperty("result", out var result))
        {
            return default!;
        }

        if (result.TryGetProperty("value", out var value))
        {
            if (typeof(T) == typeof(JsonElement))
            {
                return (T)(object)value.Clone();
            }

            if (typeof(T) == typeof(JsonElement?))
            {
                return (T)(object)(JsonElement?)value.Clone();
            }

            return value.Deserialize<T>(JsonDefaults.Options)!;
        }

        if (result.TryGetProperty("unserializableValue", out var raw) && raw.GetString() is { } text)
        {
            if (typeof(T) == typeof(double) || typeof(T) == typeof(double?))
            {
                if (text == "NaN")
                {
                    return (T)(object)double.NaN;
                }

                if (text == "Infinity")
                {
                    return (T)(object)double.PositiveInfinity;
                }

                if (text == "-Infinity")
                {
                    return (T)(object)double.NegativeInfinity;
                }
            }
        }

        return default!;
    }

    private static PlaywrightException ScriptFailure(JsonElement details)
    {
        var text =
            details.TryGetProperty("exception", out var exception)
            && exception.TryGetProperty("description", out var description)
            && description.ValueKind is JsonValueKind.String
                ? description.GetString() ?? string.Empty
            : details.TryGetProperty("text", out var summary) && summary.ValueKind is JsonValueKind.String
                ? summary.GetString() ?? string.Empty
            : string.Empty;
        var line = text.IndexOf('\n', StringComparison.Ordinal);
        var message = line < 0 ? text : text[..line];
        return new PlaywrightException(message);
    }

    private static EngineException StaleElement()
    {
        return new EngineException(EngineErrorCodes.NodeStale, "the element left the document", retryable: true);
    }

    [SlopwatchSuppress("SW003", "The context may already be gone when releasing a CDP object")]
    private static async Task ReleaseAsync(ICDPSession cdp, string objectId)
    {
        try
        {
            await cdp.SendAsync("Runtime.releaseObject", new Dictionary<string, object> { ["objectId"] = objectId })
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The context may already be gone.
        }
    }
}
