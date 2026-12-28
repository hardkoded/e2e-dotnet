// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The engine's page-side scripts on Chromium, run in an isolated world the page's own scripts cannot reach or break
/// (e2e-inc/e2e#3954). Playwright for .NET has no public API to evaluate in an isolated world, so the scripts run over CDP in
/// Playwright's utility world, which the page's replaced or deleted built-ins do not reach. On Firefox and WebKit the scripts stay in
/// the page's main world through Playwright, as upstream. The port's selector engines run as content scripts there, so Playwright's
/// queries and actions stay in the same isolated world. Playwright element handles are bridged through utility-world content-script
/// selector engines.
/// </summary>
internal sealed class PageWorld
{
    // The content-script engines that exchange elements with the CDP engine-world bridge. They run in Playwright's utility world, whose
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

    // The browser contexts the web engine configured: the engine's selector engines and reader scripts are registered there, so only
    // those contexts run the engine's page-side scripts in the isolated world. A plain Chromium page another test drives keeps Playwright.
    private static readonly ConditionalWeakTable<IBrowserContext, object> s_engineContexts = new();

    private static readonly ConditionalWeakTable<IElementHandle, ElementRef> s_refs = new();

    private static readonly ConditionalWeakTable<IFrame, FrameState> s_frameStates = new();

    // Upstream's `FrameState.functions`: the functions installed in a frame's document, by source.
    private static readonly ConditionalWeakTable<IFrame, ConcurrentDictionary<string, IJSHandle>> s_functions = new();

    private readonly IPage _page;

    private readonly SemaphoreSlim _targetGate = new(1, 1);

    // Upstream's chooserTurn: one upload waits for a file chooser at a time.
    private readonly SemaphoreSlim _chooserTurn = new(1, 1);

    private readonly object _targetsLock = new();

    private readonly Dictionary<IFrame, Target> _targetsByRoot = [];

    private readonly Dictionary<IFrame, IFrame> _targetRootByFrame = [];

    private Target? _pageTarget;

    private PageWorld(IPage page)
    {
        _page = page;
    }

    internal sealed record ContextState(int Id, string Name, string FrameId, string Type);

    private sealed class FrameState
    {
        public string? FrameId;
    }

    /// <summary>One CDP target (the page or an out-of-process iframe) the engine world runs in, and the contexts it reported.</summary>
    internal sealed class Target(IFrame root, ICDPSession session, bool owned)
    {
        public IFrame Root { get; } = root;

        public ICDPSession Session { get; } = session;

        public bool Owned { get; } = owned;

        public SemaphoreSlim AttachGate { get; } = new(1, 1);

        public string? FrameId { get; set; }

        public Dictionary<int, ContextState> Contexts { get; } = [];

        public Dictionary<string, int> MainByFrame { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, int> UtilityByFrame { get; } = new(StringComparer.Ordinal);

        public Dictionary<int, string> GlobalByContext { get; } = [];

        public HashSet<int> ReadersInstalled { get; } = [];

        public Dictionary<int, Task> ReaderTasks { get; } = [];

        public Dictionary<(int ContextId, string Source), Task<string>> ElementFunctions { get; } = [];
    }

    internal sealed class ElementRef(PageWorld world, IFrame frame, string group, int index)
    {
        public PageWorld World { get; } = world;

        public IFrame Frame { get; } = frame;

        public string Group { get; } = group;

        public int Index { get; } = index;

        public string? EngineObjectId { get; set; }

        public int EngineContextId { get; set; }

        public EngineObjectLease? EngineLease { get; set; }
    }

    /// <summary>
    /// One engine-world object the CDP session resolved for an element (<c>DOM.resolveNode</c> or a call's result), released with
    /// <c>Runtime.releaseObject</c> once the element or its handle is gone, instead of holding it until the execution context dies.
    /// </summary>
    internal sealed class EngineObjectLease(ICDPSession session, string objectId)
    {
        private ICDPSession? _session = session;
        private string? _objectId = objectId;

        /// <summary>Releases the object once the element is no longer used.</summary>
        public void Release() =>
            Enqueue(Interlocked.Exchange(ref _session, null), Interlocked.Exchange(ref _objectId, null));

        ~EngineObjectLease() => Release();

        [SlopwatchSuppress("SW003", "The object's session or execution context is already gone when the release runs")]
        private static void Enqueue(ICDPSession? session, string? objectId)
        {
            if (session is null || objectId is null)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await session
                        .SendAsync("Runtime.releaseObject", new Dictionary<string, object> { ["objectId"] = objectId })
                        .WaitAsync(TimeSpan.FromSeconds(2))
                        .ConfigureAwait(false);
                }
                catch
                {
                    // The session or its execution context is already gone, and the object with it.
                }
            });
        }
    }

    /// <summary>Whether <paramref name="page"/> is Chromium, the only browser whose engine scripts run in an isolated world.</summary>
    public static bool IsChromium(IPage page) => IsChromium(page.Context);

    /// <summary>Whether <paramref name="context"/> is Chromium, the only browser whose engine scripts run in an isolated world.</summary>
    public static bool IsChromium(IBrowserContext context)
    {
        try
        {
            return string.Equals(context.Browser?.BrowserType.Name, "chromium", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Marks <paramref name="context"/> as one the web engine configured, where the engine's isolated world runs.</summary>
    public static void MarkEngineContext(IBrowserContext context)
    {
        s_engineContexts.GetValue(context, static _ => new object());
    }

    /// <summary>Whether the engine's page-side scripts run in an isolated world on <paramref name="page"/> (Chromium only, as upstream).</summary>
    public static bool UsesEngineWorld(IPage page) => UsesEngineWorld(page.Context);

    /// <summary>Whether the engine's page-side scripts run in an isolated world in <paramref name="context"/> (Chromium only, as upstream).</summary>
    public static bool UsesEngineWorld(IBrowserContext context) =>
        IsChromium(context) && s_engineContexts.TryGetValue(context, out _);

    /// <summary>A fresh stash group id.</summary>
    public static string NewGroup() => Guid.NewGuid().ToString("N");

    /// <summary>The selector that makes a locator query stash each match in the utility-world store under <paramref name="group"/>.</summary>
    public static string StashSelector(string group) => StashSelectorEngine + "=" + group;

    /// <summary>The selector that resolves one stashed element back to a Playwright locator match.</summary>
    public static string RefSelector(string group, int index) => RefSelectorEngine + "=" + group + ":" + index;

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

    /// <summary>Caches every tracked handle's engine-world object and releases the utility-world group it came from.</summary>
    public static async Task CacheGroupAsync(IFrame frame, string group, IReadOnlyList<IElementHandle> handles)
    {
        var world = For(frame.Page);
        try
        {
            // A broad query (every input of a churning page) resolves many objects: batches keep the CDP round trips few while a
            // failure still stops the rest.
            foreach (var chunk in handles.Chunk(32))
            {
                await Task.WhenAll(
                        chunk.Select(async handle =>
                        {
                            if (s_refs.TryGetValue(handle, out var elementRef))
                            {
                                await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
                            }
                        })
                    )
                    .ConfigureAwait(false);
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

    /// <summary>Removes a stash group after its handles have their engine-world objects cached.</summary>
    [SlopwatchSuppress("SW003", "A group whose document is gone has already been released with it")]
    internal async Task ForgetGroupAsync(IFrame frame, string group)
    {
        try
        {
            var target = await TargetForAsync(frame).ConfigureAwait(false);
            var context = await UtilityContextIdAsync(frame, target).ConfigureAwait(false);
            await target
                .Session.SendAsync(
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

    /// <summary>
    /// Queries <paramref name="locator"/> and returns handles the engine world can evaluate. On Chromium every match is stashed in
    /// Playwright's utility world and tracked, so its engine-world object is cached; elsewhere Playwright's own handles are returned.
    /// </summary>
    public static async Task<IReadOnlyList<IElementHandle>> QueryHandlesAsync(ILocator locator, IFrame frame)
    {
        if (!UsesEngineWorld(frame.Page))
        {
            return await locator.ElementHandlesAsync().ConfigureAwait(false);
        }

        var group = NewGroup();
        var query = locator.Locator(StashSelector(group)).ElementHandlesAsync();
        IReadOnlyList<IElementHandle> matched;
        try
        {
            matched = await query.ConfigureAwait(false);
        }
        catch
        {
            _ = ForgetGroupWhenSettledAsync(frame, group, query);
            throw;
        }

        // A frame that was remounted (a frame locator resolved it again) left the old IFrame detached: the matches live in the
        // frame that owns them now.
        var trackedFrame = frame;
        if (frame.IsDetached && matched.Count > 0)
        {
            try
            {
                trackedFrame = await matched[0].OwnerFrameAsync().ConfigureAwait(false) ?? frame;
            }
            catch (Exception ex) when (ex is PlaywrightException or EngineException)
            {
                trackedFrame = frame;
            }
        }

        for (var index = 0; index < matched.Count; index++)
        {
            Track(matched[index], trackedFrame, group, index);
        }

        await CacheGroupAsync(trackedFrame, group, matched).ConfigureAwait(false);
        return matched;
    }

    /// <summary>
    /// The frame's element handle, tracked for the engine world on Chromium (resolved from the frame owner by CDP, since Playwright's
    /// frame element handle lives in the page's main world).
    /// </summary>
    public static async Task<IElementHandle> FrameElementAsync(IFrame frame)
    {
        var parent = frame.ParentFrame;
        if (!UsesEngineWorld(frame.Page) || parent is null)
        {
            return await frame.FrameElementAsync().ConfigureAwait(false);
        }

        var world = For(frame.Page);
        var ownerTarget = await world.TargetForAsync(parent).ConfigureAwait(false);
        var childTarget = await world.TargetForAsync(frame).ConfigureAwait(false);
        var childFrameId = await world.FrameIdAsync(childTarget, frame).ConfigureAwait(false);
        var owner = await ownerTarget
            .Session.SendAsync("DOM.getFrameOwner", new Dictionary<string, object> { ["frameId"] = childFrameId })
            .ConfigureAwait(false);
        var backend =
            owner is { } node && node.TryGetProperty("backendNodeId", out var id)
                ? id.GetInt32()
                : throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "the frame element could not be found",
                    retryable: true
                );
        var context = await world.EngineContextIdAsync(parent).ConfigureAwait(false);
        var resolved = await ownerTarget
            .Session.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object> { ["backendNodeId"] = backend, ["executionContextId"] = context }
            )
            .ConfigureAwait(false);
        var objectId = resolved is { } resolvedNode
            ? resolvedNode.GetProperty("object").TryGetProperty("objectId", out var objectIdValue)
                ? objectIdValue.GetString()
                : null
            : null;
        if (objectId is null)
        {
            throw StaleElement();
        }

        return await world.TrackEngineObjectAsync(parent, ownerTarget, objectId, context).ConfigureAwait(false);
    }

    /// <summary>Runs a script in a frame's engine world: the isolated utility world on Chromium, Playwright's main world elsewhere.</summary>
    public static async Task<T> FrameEvaluateAsync<T>(IFrame frame, string script, object? arg = null)
    {
        if (UsesEngineWorld(frame.Page))
        {
            return await For(frame.Page).FrameEvaluateCoreAsync<T>(frame, script, arg).ConfigureAwait(false);
        }

        if (ReadsByText(frame.Page.Context))
        {
            return await FrameTextOrChannelAsync<T>(frame, OwnBuiltins.WithKeptBuiltins(AsText(script)), arg, text =>
                    arg is null ? frame.EvaluateHandleAsync(text) : frame.EvaluateHandleAsync(text, arg)
                )
                .ConfigureAwait(false);
        }

        return arg is null
            ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    /// <summary>Runs a script in a frame's engine world for a side effect.</summary>
    public static async Task FrameRunAsync(IFrame frame, string script, object? arg = null)
    {
        await FrameEvaluateAsync<JsonElement?>(frame, script, arg).ConfigureAwait(false);
    }

    /// <summary>Runs a script in the page's main frame's engine world.</summary>
    public static Task<T> PageEvaluateAsync<T>(IPage page, string script, object? arg = null) =>
        FrameEvaluateAsync<T>(page.MainFrame, script, arg);

    /// <summary>Runs a script in the page's main frame's engine world for a side effect.</summary>
    public static async Task PageRunAsync(IPage page, string script, object? arg = null)
    {
        await PageEvaluateAsync<JsonElement?>(page, script, arg).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a raw expression in a frame's engine world over CDP on Chromium (no WithOwnBuiltins wrapping; the expression captures
    /// natives itself), and in Playwright's main world elsewhere.
    /// </summary>
    public static async Task<T?> FrameEvaluateRawAsync<T>(IFrame frame, string script, object? arg = null)
    {
        if (UsesEngineWorld(frame.Page))
        {
            return await For(frame.Page).FrameEvaluateCoreAsync<T>(frame, script, arg).ConfigureAwait(false);
        }

        if (ReadsByText(frame.Page.Context))
        {
            return await FrameTextOrChannelAsync<T>(frame, AsText(script), arg, text =>
                    arg is null ? frame.EvaluateHandleAsync(text) : frame.EvaluateHandleAsync(text, arg)
                )
                .ConfigureAwait(false);
        }

        return arg is null
            ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a script in a frame's main world, even on Chromium: for the engine's code upstream keeps in the page's world, such as the
    /// clock's control and reads (<c>screen.evaluate</c>, WebMCP and init scripts run there too, each through its own path). On Chromium
    /// it runs over CDP so a page whose deleted built-ins break Playwright's utility script still answers; elsewhere Playwright's own
    /// evaluation runs.
    /// </summary>
    public static async Task<T> FrameEvaluateMainWorldAsync<T>(
        IFrame frame,
        string script,
        object? arg = null,
        bool userGesture = false
    )
    {
        if (UsesEngineWorld(frame.Page))
        {
            var world = For(frame.Page);
            var target = await world.TargetForAsync(frame).ConfigureAwait(false);
            var contextId = await world.MainContextIdAsync(frame, target).ConfigureAwait(false);
            var globalId = await world.GlobalObjectIdAsync(target, contextId).ConfigureAwait(false);
            var parameters = new Dictionary<string, object>
            {
                ["objectId"] = globalId,
                ["functionDeclaration"] =
                    "function(__arg) { return (" + OwnBuiltins.WithOwnBuiltins(script) + ")(__arg); }",
                ["arguments"] = new object[] { CdpArgument(arg) },
                ["returnByValue"] = true,
                ["awaitPromise"] = true,
            };
            if (userGesture)
            {
                parameters["userGesture"] = true;
            }

            var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
            return ConvertResult<T>(response);
        }

        if (ReadsByText(frame.Page.Context))
        {
            return await FrameTextOrChannelAsync<T>(frame, AsText(script), arg, text =>
                    arg is null ? frame.EvaluateHandleAsync(text) : frame.EvaluateHandleAsync(text, arg)
                )
                .ConfigureAwait(false);
        }

        return arg is null
            ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    /// <summary>Runs a script in a frame's main world for a side effect.</summary>
    public static async Task FrameRunMainWorldAsync(IFrame frame, string script, object? arg = null)
    {
        await FrameEvaluateMainWorldAsync<JsonElement?>(frame, script, arg).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a raw expression in a frame's main world over CDP on Chromium (no WithOwnBuiltins wrapping, so lexical shadowing of
    /// built-ins shows), and in Playwright's main world elsewhere.
    /// </summary>
    public static async Task<T> FrameEvaluateMainWorldRawAsync<T>(IFrame frame, string script, object? arg = null)
    {
        if (UsesEngineWorld(frame.Page))
        {
            var world = For(frame.Page);
            var target = await world.TargetForAsync(frame).ConfigureAwait(false);
            var contextId = await world.MainContextIdAsync(frame, target).ConfigureAwait(false);
            var globalId = await world.GlobalObjectIdAsync(target, contextId).ConfigureAwait(false);
            var parameters = new Dictionary<string, object>
            {
                ["objectId"] = globalId,
                ["functionDeclaration"] = "function(__arg) { return (" + script + ")(__arg); }",
                ["arguments"] = new object[] { CdpArgument(arg) },
                ["returnByValue"] = true,
                ["awaitPromise"] = true,
            };
            var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
            return ConvertResult<T>(response);
        }

        if (ReadsByText(frame.Page.Context))
        {
            return await FrameTextOrChannelAsync<T>(frame, AsText(script), arg, text =>
                    arg is null ? frame.EvaluateHandleAsync(text) : frame.EvaluateHandleAsync(text, arg)
                )
                .ConfigureAwait(false);
        }

        return arg is null
            ? await frame.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await frame.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    /// <summary>
    /// The quads the browser draws the element with, a list of four x/y corner pairs each, from <c>DOM.getContentQuads</c> (upstream's
    /// <c>contentQuads</c>, <c>page.ts</c>): for a main-frame element on Chromium, where they are in page coordinates. Null otherwise.
    /// </summary>
    public static async Task<JsonElement?> ContentQuadsAsync(IElementHandle element)
    {
        if (
            !s_refs.TryGetValue(element, out var elementRef)
            || !UsesEngineWorld(elementRef.Frame.Page)
            || elementRef.Frame.ParentFrame is not null
        )
        {
            return null;
        }

        var world = elementRef.World;
        var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
        var objectId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
        var answer = await target
            .Session.SendAsync("DOM.getContentQuads", new Dictionary<string, object> { ["objectId"] = objectId })
            .ConfigureAwait(false);
        return answer?.GetProperty("quads");
    }

    /// <summary>Whether the frame runs in another renderer than its parent (upstream compares the two frames' CDP sessions). Chromium only.</summary>
    public static async Task<bool> IsOutOfProcessAsync(IFrame frame)
    {
        if (frame.ParentFrame is not { } parent || !UsesEngineWorld(frame.Page))
        {
            return false;
        }

        var world = For(frame.Page);
        var own = await world.TargetForAsync(frame).ConfigureAwait(false);
        var above = await world.TargetForAsync(parent).ConfigureAwait(false);
        return !ReferenceEquals(own.Session, above.Session);
    }

    /// <summary>
    /// Runs a script that only reads on a handle and answers its value. On Firefox and WebKit a default value is read again as text
    /// (<see cref="ByTextAsync{T}"/>). .NET-only: Playwright's own handle evaluation answers no value there once the page replaced a
    /// built-in. The script runs twice then, so it must not change the page.
    /// </summary>
    public static async Task<T> HandleEvaluateAsync<T>(IJSHandle handle, IPage page, string script, object? arg = null)
    {
        if (handle is WorldHandle world)
        {
            return await world.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
        }

        var value = arg is null
            ? await handle.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await handle.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
        var nothing = value is JsonElement json
            ? json.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            : EqualityComparer<T>.Default.Equals(value, default);
        if (!nothing || !ReadsByText(page.Context))
        {
            return value;
        }

        return await ByTextAsync<T>(OwnBuiltins.WithKeptBuiltins(AsText(script)), text =>
                arg is null ? handle.EvaluateHandleAsync(text) : handle.EvaluateHandleAsync(text, arg)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Runs an element script in its engine world; on Chromium a handle the bridge tracks runs there, untracked handles fall back to Playwright.</summary>
    public static async Task<T> ElementEvaluateAsync<T>(IElementHandle element, string script, object? arg = null)
    {
        if (s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page))
        {
            return await elementRef.World.ElementEvaluateCoreAsync<T>(elementRef, script, arg).ConfigureAwait(false);
        }

        if (await ReadsByTextElementAsync(element).ConfigureAwait(false) is { } frame)
        {
            return await ElementTextOrChannelAsync<T>(frame, element, OwnBuiltins.WithKeptBuiltins(AsText(script)), arg)
                .ConfigureAwait(false);
        }

        return arg is null
            ? await element.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await element.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="ElementEvaluateAsync{T}"/> on the first of <paramref name="elements"/> for a large script run over and over in the main
    /// world (Firefox and WebKit): the function is compiled once in the elements' frame and then called through its handle, as upstream's
    /// <c>installed</c> in <c>chromium/page.ts</c> calls a function by its object id. The handle stays in the driver, out of the page's
    /// reach. A handle a navigation left behind is installed again.
    /// </summary>
    public static async Task<T> InstalledElementsFunctionAsync<T>(
        IReadOnlyList<IElementHandle> elements,
        string script,
        object arg
    )
    {
        const string Call = "(run, arg) => run(arg.elements[0], arg)";
        IFrame? frame;
        try
        {
            frame = await elements[0].OwnerFrameAsync().ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // The page or the frame went away: the direct evaluation reports it.
            frame = null;
        }

        if (frame is null)
        {
            return await ElementEvaluateAsync<T>(elements[0], script, arg).ConfigureAwait(false);
        }

        // ElementEvaluateAsync's two forms: by text in a configured context, else as written.
        var byText = ReadsByText(frame.Page.Context);
        var source = byText ? OwnBuiltins.WithKeptBuiltins(AsText(script)) : script;
        var channel = byText ? MainWorldChannel.For(frame.Page.Context) : null;
        if (channel is not null && channel.IsActive(frame))
        {
            return await InstalledViaChannelAsync<T>(channel, frame, source, arg).ConfigureAwait(false);
        }

        var functions = s_functions.GetValue(frame, _ => new(StringComparer.Ordinal));
        while (true)
        {
            var cached = functions.TryGetValue(source, out var run);
            if (run is null)
            {
                IJSHandle made;
                try
                {
                    made = await frame.EvaluateHandleAsync("() => (" + source + ")").ConfigureAwait(false);
                }
                catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
                {
                    channel.Activate(frame);
                    return await InstalledViaChannelAsync<T>(channel, frame, source, arg).ConfigureAwait(false);
                }

                run = functions.GetOrAdd(source, made);
                if (!ReferenceEquals(run, made))
                {
                    WebSupport.DisposeQuietly(made);
                }
            }

            try
            {
                return byText
                    ? await ByTextAsync<T>(Call, call => run.EvaluateHandleAsync(call, arg)).ConfigureAwait(false)
                    : await run.EvaluateAsync<T>(Call, arg).ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (cached)
            {
                if (functions.TryRemove(new(source, run)))
                {
                    WebSupport.DisposeQuietly(run);
                }

                if (channel is not null && WebErrors.IsPageUtilityFailure(ex))
                {
                    channel.Activate(frame);
                    return await InstalledViaChannelAsync<T>(channel, frame, source, arg).ConfigureAwait(false);
                }
            }
            catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
            {
                channel.Activate(frame);
                return await InstalledViaChannelAsync<T>(channel, frame, source, arg).ConfigureAwait(false);
            }
        }
    }

    // Compiles the script once in the frame's main world through the channel, then calls it with the element list as upstream's
    // installed does. .NET-only.
    private static async Task<T> InstalledViaChannelAsync<T>(
        MainWorldChannel channel,
        IFrame frame,
        string source,
        object arg
    )
    {
        const string Call = "(run, arg) => run(arg.elements[0], arg)";
        var functions = s_functions.GetValue(frame, _ => new(StringComparer.Ordinal));
        while (true)
        {
            var cached = functions.TryGetValue(source, out var run);
            if (run is not WorldHandle { Channel: var owner } || !ReferenceEquals(owner, channel))
            {
                if (run is not null)
                {
                    functions.TryRemove(new(source, run));
                    WebSupport.DisposeQuietly(run);
                }

                cached = false;
                run = null;
            }

            if (run is null)
            {
                var made = await channel.FrameHandleAsync(frame, "() => (" + source + ")", null).ConfigureAwait(false);
                run = functions.GetOrAdd(source, made);
                if (!ReferenceEquals(run, made))
                {
                    WebSupport.DisposeQuietly(made);
                }
            }

            try
            {
                var text = await channel.InvokeTextAsync(frame, Call, [run, arg]).ConfigureAwait(false);
                return ParseText<T>(text);
            }
            catch (PlaywrightException) when (cached)
            {
                if (functions.TryRemove(new(source, run)))
                {
                    WebSupport.DisposeQuietly(run);
                }
            }
        }
    }

    /// <summary>
    /// Runs an element script in the page's main world, for the engine's code upstream keeps there (a custom element's own
    /// <c>focus()</c>, which only its own world sees). On Chromium it runs over CDP so deleted page built-ins do not break it.
    /// </summary>
    public static async Task<T> ElementEvaluateMainWorldAsync<T>(
        IElementHandle element,
        string script,
        object? arg = null
    )
    {
        if (s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page))
        {
            var world = elementRef.World;
            var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
            var engineObjectId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
            var contextId = await world.MainContextIdAsync(elementRef.Frame, target).ConfigureAwait(false);
            var stub = await ResolveInContextAsync(target, engineObjectId, contextId).ConfigureAwait(false);
            try
            {
                var source = OwnBuiltins.WithOwnBuiltins(script);
                var parameters = new Dictionary<string, object>
                {
                    ["objectId"] = stub,
                    ["functionDeclaration"] = "function(__arg) { return (" + source + ")(this, __arg); }",
                    ["arguments"] = new object[] { CdpArgument(arg) },
                    ["returnByValue"] = true,
                    ["awaitPromise"] = true,
                };
                var response = await target
                    .Session.SendAsync("Runtime.callFunctionOn", parameters)
                    .ConfigureAwait(false);
                return ConvertResult<T>(response);
            }
            finally
            {
                await ReleaseAsync(target.Session, stub).ConfigureAwait(false);
            }
        }

        if (await ReadsByTextElementAsync(element).ConfigureAwait(false) is { } frame)
        {
            return await ElementTextOrChannelAsync<T>(frame, element, AsText(script), arg).ConfigureAwait(false);
        }

        return arg is null
            ? await element.EvaluateAsync<T>(script).ConfigureAwait(false)
            : await element.EvaluateAsync<T>(script, arg).ConfigureAwait(false);
    }

    // Resolves an engine-world object into another context's objectId for one call, through its backend node.
    private static async Task<string> ResolveInContextAsync(Target target, string engineObjectId, int contextId)
    {
        var described = await target
            .Session.SendAsync("DOM.describeNode", new Dictionary<string, object> { ["objectId"] = engineObjectId })
            .ConfigureAwait(false);
        var backend =
            described is { } node && node.TryGetProperty("node", out var describedNode)
                ? describedNode.GetProperty("backendNodeId").GetInt32()
                : throw StaleElement();
        var resolved = await target
            .Session.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object> { ["backendNodeId"] = backend, ["executionContextId"] = contextId }
            )
            .ConfigureAwait(false);
        return
            resolved is { } answer
            && answer.TryGetProperty("object", out var resolvedObject)
            && resolvedObject.TryGetProperty("objectId", out var objectId)
            ? objectId.GetString() ?? throw StaleElement()
            : throw StaleElement();
    }

    /// <summary>
    /// Runs an element script whose argument carries the element list under <c>elements</c>, in the engine world on Chromium when the
    /// handles are tracked (with the handlers as object references), else through Playwright.
    /// </summary>
    public static async Task<T> ElementsFunctionAsync<T>(
        IReadOnlyList<IElementHandle> elements,
        string script,
        Func<object> normalArg,
        object? fallbackArg = null
    )
    {
        var first = elements[0];
        if (!s_refs.TryGetValue(first, out var elementRef) || !UsesEngineWorld(elementRef.Frame.Page))
        {
            return await ElementEvaluateAsync<T>(first, script, normalArg()).ConfigureAwait(false);
        }

        var world = elementRef.World;
        var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
        var firstId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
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
                    ["objectId"] = await world.EngineObjectIdOfAsync(element).ConfigureAwait(false),
                }
            );
        }

        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = firstId,
            ["functionDeclaration"] =
                "function(arg, ...els) { if (arg !== null && arg !== undefined) arg.elements = els; return ("
                + script
                + ")(this, arg); }",
            ["arguments"] = arguments.ToArray(),
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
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
            && UsesEngineWorld(elementRef.Frame.Page)
        )
        {
            var world = elementRef.World;
            var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
            var firstId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
            var arguments = new List<object>();
            for (var i = 1; i < first.Count; i++)
            {
                arguments.Add(
                    new Dictionary<string, object>
                    {
                        ["objectId"] = await world.EngineObjectIdOfAsync(first[i]).ConfigureAwait(false),
                    }
                );
            }

            foreach (var element in second)
            {
                arguments.Add(
                    new Dictionary<string, object>
                    {
                        ["objectId"] = await world.EngineObjectIdOfAsync(element).ConfigureAwait(false),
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
            var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
            return ConvertResult<bool>(response);
        }

        return await ElementEvaluateAsync<bool>(
                first[0],
                "(_, { read, again }) => read.every((element, at) => element === again[at])",
                new { read = first, again = second }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Whether the element or its class defines its own <c>focus()</c>, asked in the engine world (upstream's
    /// <c>e2e.hasCustomFocus</c> in <c>node-ops.ts</c>). A custom element's own <c>focus()</c> lives in the page's main world, where
    /// the engine world cannot call it (e2e-inc/e2e#3954).
    /// </summary>
    public static async Task<bool> HasCustomFocusAsync(IElementHandle element)
    {
        if (!s_refs.TryGetValue(element, out var elementRef) || !UsesEngineWorld(elementRef.Frame.Page))
        {
            return false;
        }

        try
        {
            return await elementRef
                .World.ElementEvaluateCoreAsync<bool>(
                    elementRef,
                    """
                    (el) => {
                      const hasCustomFocus = globalThis[Symbol.for("e2e.hasCustomFocus")];
                      return typeof hasCustomFocus === "function" && hasCustomFocus(el) === true;
                    }
                    """,
                    null
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is PlaywrightException or EngineException)
        {
            return false;
        }
    }

    /// <summary>
    /// Calls the element's own <c>focus()</c> in the page's main world, where a custom element defines it, and optionally resets its
    /// selection as upstream's <c>FOCUS_CUSTOM_ELEMENT</c> does (e2e-inc/e2e#3954).
    /// </summary>
    public static async Task FocusCustomAsync(IElementHandle element, bool resetSelection)
    {
        await ElementEvaluateMainWorldAsync<JsonElement?>(
                element,
                """
                (el, resetSelection) => {
                  if (typeof el.focus !== "function") return null;
                  const root = el.getRootNode?.();
                  const wasFocused = (root?.activeElement ?? null) === el;
                  el.focus();
                  if (el.focus === globalThis.HTMLElement?.prototype?.focus) el.focus();
                  if (resetSelection && !wasFocused && el.localName === "input" && typeof el.setSelectionRange === "function") {
                    try { el.setSelectionRange(0, 0); } catch {}
                  }
                  return null;
                }
                """,
                resetSelection
            )
            .ConfigureAwait(false);
    }

    /// <summary>Runs an element script returning an element or null, resolving the result back to a tracked Playwright handle.</summary>
    public static async Task<IElementHandle?> ElementEvaluateHandleAsync(
        IElementHandle element,
        string script,
        object? arg = null
    )
    {
        if (s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page))
        {
            return await elementRef.World.ElementEvaluateHandleCoreAsync(elementRef, script, arg).ConfigureAwait(false);
        }

        script = OwnBuiltins.WithKeptBuiltins(script);
        var channel = await MainWorldChannelForElementAsync(element).ConfigureAwait(false);
        if (channel.channel is not null && channel.channel.IsActive(channel.frame!))
        {
            return await channel.channel.ElementHandleAsync(element, script, arg).ConfigureAwait(false);
        }

        try
        {
            return await PlaywrightElementHandleAsync(element, script, arg).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (channel.channel is not null && WebErrors.IsPageUtilityFailure(ex))
        {
            channel.channel.Activate(channel.frame!);
            return await channel.channel.ElementHandleAsync(element, script, arg).ConfigureAwait(false);
        }
    }

    private static async Task<(MainWorldChannel? channel, IFrame? frame)> MainWorldChannelForElementAsync(
        IElementHandle element
    )
    {
        var frame = await ReadsByTextElementAsync(element).ConfigureAwait(false);
        return (frame is null ? null : MainWorldChannel.For(frame.Page.Context), frame);
    }

    private static async Task<IElementHandle?> PlaywrightElementHandleAsync(
        IElementHandle element,
        string script,
        object? arg
    )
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

    /// <summary>
    /// Runs an element script in its engine world and answers a handle to whatever it returns, such as a watch object the engine
    /// reads later (upstream holds these in its isolated world). Untracked handles fall back to Playwright.
    /// </summary>
    public static async Task<IJSHandle> ElementEvaluateJsHandleAsync(
        IElementHandle element,
        string script,
        object? arg = null
    )
    {
        if (s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page))
        {
            var world = elementRef.World;
            var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
            var objectId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);

            // Not disposed: the object id is the element's own cached one, released with its lease.
            var self = new EngineHandle(
                world,
                elementRef.Frame,
                target,
                objectId,
                value: null,
                elementRef.EngineContextId
            );
            return await self.EvaluateHandleAsync(script, arg).ConfigureAwait(false);
        }

        script = OwnBuiltins.WithKeptBuiltins(script);
        var channel = await MainWorldChannelForElementAsync(element).ConfigureAwait(false);
        if (channel.channel is not null && channel.channel.IsActive(channel.frame!))
        {
            return await channel.channel.ElementJsHandleAsync(element, script, arg).ConfigureAwait(false);
        }

        try
        {
            return arg is null
                ? await element.EvaluateHandleAsync(script).ConfigureAwait(false)
                : await element.EvaluateHandleAsync(script, arg).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (channel.channel is not null && WebErrors.IsPageUtilityFailure(ex))
        {
            channel.channel.Activate(channel.frame!);
            return await channel.channel.ElementJsHandleAsync(element, script, arg).ConfigureAwait(false);
        }
    }

    /// <summary>Whether <paramref name="element"/> is a handle the engine world can reach.</summary>
    public static bool IsTracked(IElementHandle element) =>
        s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page);

    /// <summary>A file input <c>attach</c> sets (the <c>input</c> of upstream's <c>attach</c>, <c>actions.ts</c>).</summary>
    public abstract record FileInput
    {
        /// <summary>Whether the engine's scripts run apart from the page's (upstream's <c>isolatedEngine</c>).</summary>
        public bool IsolatedEngine => this is IsolatedFileInput;
    }

    /// <summary>A file input of the engine world, by its CDP object.</summary>
    public sealed record IsolatedFileInput(IFrame Frame, string ObjectId, int ContextId) : FileInput;

    /// <summary>A file input of a page without an engine world, as on Firefox and WebKit, by its Playwright handle.</summary>
    public sealed record MainWorldFileInput(IElementHandle Element) : FileInput;

    /// <summary><paramref name="element"/> as a <see cref="FileInput"/>, usable while the handle is.</summary>
    public static async Task<FileInput> FileInputAsync(IElementHandle element)
    {
        if (!IsTracked(element))
        {
            return new MainWorldFileInput(element);
        }

        var elementRef = s_refs.TryGetValue(element, out var found) ? found : throw StaleElement();
        var objectId = await elementRef.World.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
        return new IsolatedFileInput(elementRef.Frame, objectId, elementRef.EngineContextId);
    }

    /// <summary>Runs an element script on a file input, in the engine world where the page has one.</summary>
    public static async Task<T> FileInputEvaluateAsync<T>(FileInput file, string script, object? arg = null)
    {
        if (file is MainWorldFileInput main)
        {
            return await ElementEvaluateAsync<T>(main.Element, script, arg).ConfigureAwait(false);
        }

        var input = (IsolatedFileInput)file;
        var world = For(input.Frame.Page);
        var target = await world.TargetForAsync(input.Frame).ConfigureAwait(false);
        return await world
            .CallInstalledAsync<T>(target, input.ContextId, input.ObjectId, script, arg)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs an element script on a file input in the page's main world, without binding built-ins to <c>globalThis</c> (upstream's
    /// <c>callOnMainWorldNode</c> for <c>SET_RELATIVE_PATHS</c>).
    /// </summary>
    public static async Task<T> FileInputEvaluateMainWorldAsync<T>(
        IsolatedFileInput input,
        string script,
        object? arg = null
    )
    {
        var world = For(input.Frame.Page);
        var target = await world.TargetForAsync(input.Frame).ConfigureAwait(false);
        var contextId = await world.MainContextIdAsync(input.Frame, target).ConfigureAwait(false);
        var stub = await ResolveInContextAsync(target, input.ObjectId, contextId).ConfigureAwait(false);
        try
        {
            return await CallOnObjectAsync<T>(target, stub, script, arg).ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync(target.Session, stub).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sets a file input to local paths with CDP's <c>DOM.setFileInputFiles</c> (upstream's <c>attach</c>, <c>actions.ts</c>).
    /// A directory is listed after the call returns, so the wait is for the event that says it was.
    /// </summary>
    [SlopwatchSuppress("SW003", "Listeners went away with their document, so there is none to remove")]
    public static async Task SetFileInputFilesAsync(
        IsolatedFileInput input,
        IReadOnlyList<string> paths,
        bool directory,
        OperationBudget budget
    )
    {
        var target = await For(input.Frame.Page).TargetForAsync(input.Frame).ConfigureAwait(false);

        // As upstream, the input is given a user gesture first.
        await target
            .Session.SendAsync(
                "Runtime.callFunctionOn",
                new Dictionary<string, object>
                {
                    ["objectId"] = input.ObjectId,
                    ["functionDeclaration"] = "function () {}",
                    ["userGesture"] = true,
                }
            )
            .ConfigureAwait(false);
        string? watch = null;
        if (directory)
        {
            var response = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = input.ObjectId,
                        ["functionDeclaration"] = "function() { return (" + PageScript.WatchFileInput + ")(this); }",
                    }
                )
                .ConfigureAwait(false);
            watch = response?.GetProperty("result").GetProperty("objectId").GetString() ?? throw StaleElement();
        }

        try
        {
            // A cancelled or timed-out upload sets no files.
            budget.ThrowIfExpired();
            await target
                .Session.SendAsync(
                    "DOM.setFileInputFiles",
                    new Dictionary<string, object> { ["files"] = paths, ["objectId"] = input.ObjectId }
                )
                .ConfigureAwait(false);
            if (watch is not null)
            {
                await CallOnObjectAsync<bool>(target, watch, "(watch) => watch.promise", null).ConfigureAwait(false);
            }
        }
        finally
        {
            if (watch is not null)
            {
                try
                {
                    await CallOnObjectAsync<object?>(target, watch, "(watch) => watch.stop()", null)
                        .ConfigureAwait(false);
                }
                catch (PlaywrightException)
                {
                    // The document that held the listeners went away, and they with it.
                }

                await ReleaseAsync(target.Session, watch).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="trigger"/> with the page's file choosers held back over CDP, and hands the input of the chooser it opens,
    /// read from <c>Page.fileChooserOpened</c> and resolved in the engine world, to <paramref name="use"/> (upstream's
    /// <c>CdpPage.withFileChooser</c>, <c>page.ts</c>). One upload waits for a chooser at a time. The sessions are this call's own:
    /// detaching them ends the interception, so a later tap on a file input cancels its chooser as before.
    /// </summary>
    public static async Task WithFileChooserAsync(
        IPage page,
        Func<Task> trigger,
        Func<FileInput, Task> use,
        OperationBudget budget,
        Func<EngineException> noChooser
    )
    {
        var world = For(page);
        // Remaining throws the timeout once the budget is spent; a wait that ends a timer tick early goes around again.
        while (!await world._chooserTurn.WaitAsync(budget.Remaining(), budget.CancellationToken).ConfigureAwait(false))
        { }

        // The sessions this call opened; null once it ended, so a setup it gave up on keeps none.
        var interception = new ChooserInterception();
        try
        {
            var opened = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
            await budget.WithinAsync(InterceptChoosersAsync(page, interception, opened)).ConfigureAwait(false);
            await budget.WithinAsync(trigger()).ConfigureAwait(false);
            JsonElement? chooser;
            try
            {
                chooser = await budget
                    .AwaitingAsync(
                        opened.Task.WaitAsync(
                            TimeSpan.FromMilliseconds(budget.PlaywrightTimeout),
                            budget.CancellationToken
                        ),
                        noChooser
                    )
                    .ConfigureAwait(false);
            }
            catch (System.TimeoutException)
            {
                throw noChooser();
            }

            budget.ThrowIfExpired();
            await world.UseChooserAsync(chooser, use, budget).ConfigureAwait(false);
        }
        finally
        {
            foreach (var session in interception.Close())
            {
                await DetachQuietlyAsync(session).ConfigureAwait(false);
            }

            world._chooserTurn.Release();
        }
    }

    // Upstream's interceptChoosers: every page and out-of-process frame holds its chooser back and says which input opened it.
    [SlopwatchSuppress(
        "SW003",
        "A frame without its own CDP session, or one that went away, opens no chooser of its own"
    )]
    private static async Task InterceptChoosersAsync(
        IPage page,
        ChooserInterception interception,
        TaskCompletionSource<JsonElement?> opened
    )
    {
        foreach (var frame in page.Frames.ToArray())
        {
            var main = ReferenceEquals(frame, page.MainFrame);
            try
            {
                var session = main
                    ? await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false)
                    : await page.Context.NewCDPSessionAsync(frame).ConfigureAwait(false);
                if (!interception.Add(session))
                {
                    await DetachQuietlyAsync(session).ConfigureAwait(false);
                    return;
                }

                session.Event("Page.fileChooserOpened").OnEvent += (_, payload) => opened.TrySetResult(payload);
                await session.SendAsync("Page.enable").ConfigureAwait(false);
                await session
                    .SendAsync(
                        "Page.setInterceptFileChooserDialog",
                        new Dictionary<string, object> { ["enabled"] = true }
                    )
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException) when (!main)
            {
                // A frame of its parent's process has no session of its own, and a frame can go away meanwhile.
            }
        }
    }

    // The sessions one upload holds choosers back on. Closing hands them out once; a session that arrives after is refused.
    private sealed class ChooserInterception
    {
        private readonly object _gate = new();
        private List<ICDPSession>? _sessions = [];

        public bool Add(ICDPSession session)
        {
            lock (_gate)
            {
                _sessions?.Add(session);
                return _sessions is not null;
            }
        }

        public IReadOnlyList<ICDPSession> Close()
        {
            lock (_gate)
            {
                var sessions = _sessions ?? [];
                _sessions = null;
                return sessions;
            }
        }
    }

    private async Task UseChooserAsync(JsonElement? chooser, Func<FileInput, Task> use, OperationBudget budget)
    {
        if (
            chooser is not { } opened
            || !opened.TryGetProperty("frameId", out var frameId)
            || !opened.TryGetProperty("backendNodeId", out var backendNodeId)
        )
        {
            throw StaleElement();
        }

        foreach (var frame in _page.Frames.ToArray())
        {
            Target target;
            try
            {
                target = await TargetForAsync(frame).ConfigureAwait(false);
                if (await FrameIdAsync(target, frame).ConfigureAwait(false) != frameId.GetString())
                {
                    continue;
                }
            }
            catch (Exception ex) when (ex is PlaywrightException or EngineException)
            {
                // A frame that went away is not the chooser's.
                continue;
            }

            var contextId = await EngineContextIdAsync(frame).ConfigureAwait(false);
            var resolved = await target
                .Session.SendAsync(
                    "DOM.resolveNode",
                    new Dictionary<string, object>
                    {
                        ["backendNodeId"] = backendNodeId.GetInt32(),
                        ["executionContextId"] = contextId,
                    }
                )
                .ConfigureAwait(false);
            var objectId = resolved?.GetProperty("object").GetProperty("objectId").GetString() ?? throw StaleElement();
            try
            {
                await budget.WithinAsync(use(new IsolatedFileInput(frame, objectId, contextId))).ConfigureAwait(false);
            }
            finally
            {
                await ReleaseAsync(target.Session, objectId).ConfigureAwait(false);
            }

            return;
        }

        throw StaleElement();
    }

    /// <summary>
    /// Whether a tracked handle still belongs to its frame's current document on Chromium: false once the frame loaded another document,
    /// where the element cannot be found again and a query would only read the new one.
    /// </summary>
    public static async Task<bool> IsFreshAsync(IElementHandle handle)
    {
        if (!s_refs.TryGetValue(handle, out var elementRef) || !UsesEngineWorld(elementRef.Frame.Page))
        {
            return true;
        }

        try
        {
            var contextId = await elementRef.World.EngineContextIdAsync(elementRef.Frame).ConfigureAwait(false);
            if (elementRef.EngineObjectId is null)
            {
                await elementRef.World.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
            }

            return elementRef.EngineContextId == contextId;
        }
        catch (Exception ex) when (ex is PlaywrightException or EngineException)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="target"/> is one of <paramref name="candidates"/>, run in the engine world on Chromium.</summary>
    public static async Task<bool> ContainsElementAsync(IElementHandle target, IReadOnlyList<IElementHandle> candidates)
    {
        if (candidates.Count == 0)
        {
            return false;
        }

        if (!s_refs.TryGetValue(target, out var elementRef) || !UsesEngineWorld(elementRef.Frame.Page))
        {
            return await ElementEvaluateAsync<bool>(target, "(target, hits) => hits.includes(target)", candidates)
                .ConfigureAwait(false);
        }

        var world = elementRef.World;
        try
        {
            var cdpTarget = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
            var targetId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
            var arguments = new List<object>();
            foreach (var candidate in candidates)
            {
                arguments.Add(
                    new Dictionary<string, object>
                    {
                        ["objectId"] = await world.EngineObjectIdOfAsync(candidate).ConfigureAwait(false),
                    }
                );
            }

            var response = await cdpTarget
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = targetId,
                        ["functionDeclaration"] =
                            "function() { for (const candidate of arguments) if (candidate === this) return true; return false; }",
                        ["arguments"] = arguments.ToArray(),
                        ["returnByValue"] = true,
                    }
                )
                .ConfigureAwait(false);
            return ConvertResult<bool>(response);
        }
        catch (EngineException ex) when (ex.Code == EngineErrorCodes.NodeStale)
        {
            // An element whose document left cannot be among the current matches.
            return false;
        }
    }

    /// <summary>
    /// Runs <c>querySelectorAll</c> on a tracked element in the engine world (the native method there, unaffected by the page's
    /// replaced ones) and returns tracked handles. Untracked handles or other browsers use Playwright's own query.
    /// </summary>
    public static async Task<IReadOnlyList<IElementHandle>> QuerySelectorAllAsync(
        IElementHandle element,
        string selector
    ) => await QuerySelectorAllCoreAsync(element, selector, fromDocument: false).ConfigureAwait(false);

    /// <summary>
    /// <c>querySelectorAll</c> in the document <paramref name="target"/> belongs to, in the engine world on Chromium when the handle is
    /// tracked (upstream's <c>probeMatches</c> reads a document through the pinned element).
    /// </summary>
    public static async Task<IReadOnlyList<IElementHandle>> QueryDocumentAllAsync(
        IElementHandle target,
        string selector
    ) => await QuerySelectorAllCoreAsync(target, selector, fromDocument: true).ConfigureAwait(false);

    private static async Task<IReadOnlyList<IElementHandle>> QuerySelectorAllCoreAsync(
        IElementHandle element,
        string selector,
        bool fromDocument
    )
    {
        if (!s_refs.TryGetValue(element, out var elementRef) || !UsesEngineWorld(elementRef.Frame.Page))
        {
            if (fromDocument)
            {
                var frame = await ReadsByTextElementAsync(element).ConfigureAwait(false);
                var channel = frame is null ? null : MainWorldChannel.For(frame!.Page.Context);
                if (channel is not null && channel.IsActive(frame!))
                {
                    return await element
                        .QuerySelectorAllAsync(MainWorldChannel.DocumentQuerySelector(selector))
                        .ConfigureAwait(false);
                }

                try
                {
                    var documentHandle = await element.EvaluateHandleAsync("() => document").ConfigureAwait(false);
                    try
                    {
                        return documentHandle.AsElement() is { } root
                            ? await root.QuerySelectorAllAsync(selector).ConfigureAwait(false)
                            : [];
                    }
                    finally
                    {
                        WebSupport.DisposeQuietly(documentHandle);
                    }
                }
                catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
                {
                    channel.Activate(frame!);
                    return await element
                        .QuerySelectorAllAsync(MainWorldChannel.DocumentQuerySelector(selector))
                        .ConfigureAwait(false);
                }
            }

            return await element.QuerySelectorAllAsync(selector).ConfigureAwait(false);
        }

        var world = elementRef.World;
        var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
        var objectId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
        var rootExpression = fromDocument ? "(this.ownerDocument ?? this)" : "this";
        var response = await target
            .Session.SendAsync(
                "Runtime.callFunctionOn",
                new Dictionary<string, object>
                {
                    ["objectId"] = objectId,
                    ["functionDeclaration"] =
                        "function(selector) { return Array.from(" + rootExpression + ".querySelectorAll(selector)); }",
                    ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = selector } },
                    ["returnByValue"] = false,
                    ["awaitPromise"] = true,
                }
            )
            .ConfigureAwait(false);
        var arrayId = ObjectResult(response);
        if (arrayId is null)
        {
            return [];
        }

        var handles = new List<IElementHandle>();
        var contextId = await world.EngineContextIdAsync(elementRef.Frame).ConfigureAwait(false);
        try
        {
            var lengthResponse = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = arrayId,
                        ["functionDeclaration"] = "function() { return this.length; }",
                        ["returnByValue"] = true,
                    }
                )
                .ConfigureAwait(false);
            var count = ConvertResult<int>(lengthResponse);
            for (var index = 0; index < count; index++)
            {
                var itemResponse = await target
                    .Session.SendAsync(
                        "Runtime.callFunctionOn",
                        new Dictionary<string, object>
                        {
                            ["objectId"] = arrayId,
                            ["functionDeclaration"] = "function(index) { return this[index] ?? null; }",
                            ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = index } },
                            ["returnByValue"] = false,
                        }
                    )
                    .ConfigureAwait(false);
                if (ObjectResult(itemResponse) is { } itemId)
                {
                    handles.Add(
                        await world
                            .TrackEngineObjectAsync(elementRef.Frame, target, itemId, contextId)
                            .ConfigureAwait(false)
                    );
                }
            }
        }
        finally
        {
            await ReleaseAsync(target.Session, arrayId).ConfigureAwait(false);
        }

        return handles;
    }

    /// <summary>
    /// Compiles a function source in a frame's engine world on Chromium and returns a handle to it; elsewhere Playwright's own
    /// <c>EvaluateHandleAsync</c> does. The default of the document reader's compile seam.
    /// </summary>
    public static async Task<IJSHandle> CompileFunctionAsync(IFrame frame, string source)
    {
        if (!UsesEngineWorld(frame.Page))
        {
            return await EvaluateHandleAsync(frame, source).ConfigureAwait(false);
        }

        var world = For(frame.Page);
        var target = await world.TargetForAsync(frame).ConfigureAwait(false);
        var contextId = await world.EngineContextIdAsync(frame).ConfigureAwait(false);
        // As Playwright's own evaluation: a function the expression evaluates to is called, so `() => (fn)` answers `fn`.
        var response = await target
            .Session.SendAsync(
                "Runtime.evaluate",
                new Dictionary<string, object>
                {
                    ["contextId"] = contextId,
                    ["expression"] =
                        "(() => { const value = ("
                        + source
                        + "); return typeof value === \"function\" ? value() : value; })()",
                    ["returnByValue"] = false,
                    ["awaitPromise"] = true,
                }
            )
            .ConfigureAwait(false);
        if (response is { } root && root.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        var objectId = ObjectResult(response);
        if (objectId is null)
        {
            return new EngineHandle(world, frame, target, null, ValueOf(response), contextId);
        }

        return new EngineHandle(world, frame, target, objectId, null, contextId);
    }

    /// <summary>
    /// Evaluates an expression that answers a handle in a page's engine world on Chromium and in Playwright's main world elsewhere
    /// (.NET-only: lets the tests' reader seams hold handles in the world the handle's own evaluation runs in).
    /// </summary>
    public static Task<IJSHandle> EvaluateHandleAsync(IPage page, string expression, object? arg = null) =>
        EvaluateHandleAsync(page.MainFrame, expression, arg);

    /// <summary><see cref="EvaluateHandleAsync(IPage, string, object?)"/> in one frame.</summary>
    public static async Task<IJSHandle> EvaluateHandleAsync(IFrame frame, string expression, object? arg = null)
    {
        if (!UsesEngineWorld(frame.Page))
        {
            expression = OwnBuiltins.WithKeptBuiltins(expression);
            var channel = ReadsByText(frame.Page.Context) ? MainWorldChannel.For(frame.Page.Context) : null;
            if (channel is not null && channel.IsActive(frame))
            {
                return await channel.FrameHandleAsync(frame, expression, arg).ConfigureAwait(false);
            }

            try
            {
                return arg is null
                    ? await frame.EvaluateHandleAsync(expression).ConfigureAwait(false)
                    : await frame.EvaluateHandleAsync(expression, arg).ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
            {
                channel.Activate(frame);
                return await channel.FrameHandleAsync(frame, expression, arg).ConfigureAwait(false);
            }
        }

        var source = arg is null
            ? expression
            : "() => (" + expression + ")(" + JsonSerializer.Serialize(arg, JsonDefaults.Options) + ")";
        return await CompileFunctionAsync(frame, source).ConfigureAwait(false);
    }

    /// <summary>Invokes <c>expression</c> on a handle from the document reader's compile seam. The default of its read seam.</summary>
    public static Task<IJSHandle> CallHandleAsync(IJSHandle handle, string expression, object? arg)
    {
        return handle.EvaluateHandleAsync(expression, arg);
    }

    /// <summary>
    /// The first element <paramref name="locator"/> matches, waiting up to <paramref name="timeoutMs"/> for it, tracked for the engine
    /// world on Chromium (where Playwright's own handle would live in the page's main world).
    /// </summary>
    public static async Task<IElementHandle> LocatorElementHandleAsync(ILocator locator, IFrame frame, float timeoutMs)
    {
        if (!UsesEngineWorld(frame.Page))
        {
            return await locator
                .ElementHandleAsync(new LocatorElementHandleOptions { Timeout = timeoutMs })
                .ConfigureAwait(false);
        }

        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            // Strict, as Playwright's ElementHandleAsync is: a second match throws here.
            var left = timeoutMs - (float)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            await locator
                .WaitForAsync(
                    new Microsoft.Playwright.LocatorWaitForOptions
                    {
                        State = Microsoft.Playwright.WaitForSelectorState.Attached,
                        Timeout = timeoutMs == 0 ? 0 : Math.Max(1, left),
                    }
                )
                .ConfigureAwait(false);
            var matches = await QueryHandlesAsync(locator, frame).ConfigureAwait(false);
            if (matches.Count == 1)
            {
                return matches[0];
            }

            // The page changed between the wait and the query (an app that renders the element again), so both run again.
            foreach (var match in matches)
            {
                WebSupport.DisposeQuietly(match);
            }

            if (timeoutMs != 0 && left <= 0)
            {
                throw new System.TimeoutException($"Timeout {timeoutMs}ms exceeded");
            }
        }
    }

    /// <summary>
    /// Runs <paramref name="script"/> on the first element <paramref name="locator"/> matches, in the engine world on Chromium, and
    /// answers the handle it returns (null when it returned no element).
    /// </summary>
    public static async Task<IJSHandle> LocatorEvaluateHandleAsync(
        ILocator locator,
        IFrame frame,
        string script,
        object? arg,
        float timeoutMs
    )
    {
        if (!UsesEngineWorld(frame.Page))
        {
            var channel = ReadsByText(frame.Page.Context) ? MainWorldChannel.For(frame.Page.Context) : null;
            if (channel is not null && channel.IsActive(frame))
            {
                return await LocatorViaChannelAsync(channel, locator, frame, script, arg, timeoutMs)
                    .ConfigureAwait(false);
            }

            try
            {
                return await locator
                    .EvaluateHandleAsync(
                        OwnBuiltins.WithKeptBuiltins(script),
                        arg,
                        new LocatorEvaluateHandleOptions { Timeout = timeoutMs }
                    )
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
            {
                channel.Activate(frame);
                return await LocatorViaChannelAsync(channel, locator, frame, script, arg, timeoutMs)
                    .ConfigureAwait(false);
            }
        }

        var element = await LocatorElementHandleAsync(locator, frame, timeoutMs).ConfigureAwait(false);
        try
        {
            return (IJSHandle?)await ElementEvaluateHandleAsync(element, script, arg).ConfigureAwait(false)
                ?? new NullHandle();
        }
        finally
        {
            WebSupport.DisposeQuietly(element);
        }
    }

    // Resolves the locator's first match to an element and runs the script on it through the channel. .NET-only.
    private static async Task<IJSHandle> LocatorViaChannelAsync(
        MainWorldChannel channel,
        ILocator locator,
        IFrame frame,
        string script,
        object? arg,
        float timeoutMs
    )
    {
        var element = await locator
            .ElementHandleAsync(new LocatorElementHandleOptions { Timeout = timeoutMs })
            .ConfigureAwait(false)
            ?? throw new PlaywrightException("Error: the locator matched no element");
        try
        {
            var picked = await channel
                .ElementHandleAsync(element, OwnBuiltins.WithKeptBuiltins(script), arg)
                .ConfigureAwait(false);
            return (IJSHandle?)picked ?? new NullHandle();
        }
        finally
        {
            WebSupport.DisposeQuietly(element);
        }
    }

    /// <summary>A handle to <c>null</c>: what an element script that returned no element answers.</summary>
    private sealed class NullHandle : IJSHandle
    {
        public IElementHandle? AsElement() => null;

        public Task<T> EvaluateAsync<T>(string expression, object? arg = null) => Task.FromResult(default(T)!);

        public Task<JsonElement?> EvaluateAsync(string expression, object? arg = null) =>
            Task.FromResult<JsonElement?>(null);

        public Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null) =>
            Task.FromResult<IJSHandle>(this);

        public Task<Dictionary<string, IJSHandle>> GetPropertiesAsync() =>
            Task.FromResult(new Dictionary<string, IJSHandle>());

        public Task<IJSHandle> GetPropertyAsync(string propertyName) => Task.FromResult<IJSHandle>(this);

        public Task<JsonElement?> JsonValueAsync() => Task.FromResult<JsonElement?>(null);

        public Task<T> JsonValueAsync<T>() => Task.FromResult(default(T)!);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>A CDP handle to an engine-world object: implements Playwright's <see cref="IJSHandle"/> over the engine's isolated world.</summary>
    internal sealed class EngineHandle(
        PageWorld world,
        IFrame frame,
        Target target,
        string? objectId,
        JsonElement? value,
        int contextId
    ) : IJSHandle
    {
        private bool _disposed;

        /// <summary>The engine-world object id this handle wraps, or null for a primitive value.</summary>
        public string? ObjectId { get; } = objectId;

        public async Task<T> EvaluateAsync<T>(string expression, object? arg = null)
        {
            var answer = await EvaluateByValueAsync(expression, arg).ConfigureAwait(false);
            return answer is { } raw ? raw.Deserialize<T>(JsonDefaults.Options)! : default!;
        }

        public async Task<JsonElement?> EvaluateAsync(string expression, object? arg = null)
        {
            return await EvaluateByValueAsync(expression, arg).ConfigureAwait(false);
        }

        public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
        {
            if (_disposed)
            {
                throw new PlaywrightException("JSHandle is disposed!");
            }

            if (ObjectId is null)
            {
                return new EngineHandle(world, frame, target, null, value: null, contextId);
            }

            var response = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = ObjectId,
                        ["functionDeclaration"] = "function(__arg) { return (" + expression + ")(this, __arg); }",
                        ["arguments"] = new object[] { await ArgumentAsync(arg).ConfigureAwait(false) },
                        ["returnByValue"] = false,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            if (response is { } root && root.TryGetProperty("exceptionDetails", out var details))
            {
                throw ScriptFailure(details);
            }

            var resultId = ObjectResult(response);
            if (resultId is null)
            {
                return new EngineHandle(world, frame, target, null, ValueOf(response), contextId);
            }

            if (await IsElementAsync(target, resultId).ConfigureAwait(false))
            {
                return await world.TrackEngineObjectAsync(frame, target, resultId, contextId).ConfigureAwait(false);
            }

            return new EngineHandle(world, frame, target, resultId, null, contextId);
        }

        public async Task<IJSHandle> GetPropertyAsync(string propertyName)
        {
            if (_disposed || ObjectId is null)
            {
                throw new PlaywrightException("JSHandle is disposed!");
            }

            var response = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = ObjectId,
                        ["functionDeclaration"] = "function(name) { return this[name]; }",
                        ["arguments"] = new object[] { new Dictionary<string, object> { ["value"] = propertyName } },
                        ["returnByValue"] = false,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            if (response is { } root && root.TryGetProperty("exceptionDetails", out var details))
            {
                throw ScriptFailure(details);
            }

            var resultId = ObjectResult(response);
            if (resultId is null)
            {
                return new EngineHandle(world, frame, target, null, ValueOf(response), contextId);
            }

            if (await IsElementAsync(target, resultId).ConfigureAwait(false))
            {
                return await world.TrackEngineObjectAsync(frame, target, resultId, contextId).ConfigureAwait(false);
            }

            return new EngineHandle(world, frame, target, resultId, null, contextId);
        }

        public async Task<Dictionary<string, IJSHandle>> GetPropertiesAsync()
        {
            var properties = new Dictionary<string, IJSHandle>(StringComparer.Ordinal);
            if (_disposed || ObjectId is null)
            {
                return properties;
            }

            var answer = await target
                .Session.SendAsync(
                    "Runtime.getProperties",
                    new Dictionary<string, object> { ["objectId"] = ObjectId, ["ownProperties"] = true }
                )
                .ConfigureAwait(false);
            if (
                answer is not { } root
                || !root.TryGetProperty("result", out var result)
                || result.ValueKind != JsonValueKind.Array
            )
            {
                return properties;
            }

            foreach (var property in result.EnumerateArray())
            {
                if (
                    !property.TryGetProperty("name", out var nameValue)
                    || nameValue.GetString() is not { } name
                    || !property.TryGetProperty("value", out var propertyValue)
                )
                {
                    continue;
                }

                var propertyId = propertyValue.TryGetProperty("objectId", out var id) ? id.GetString() : null;
                if (propertyId is null)
                {
                    properties[name] = new EngineHandle(
                        world,
                        frame,
                        target,
                        null,
                        propertyValue.TryGetProperty("value", out var primitive) ? primitive.Clone() : null,
                        contextId
                    );
                    continue;
                }

                if (await IsElementAsync(target, propertyId).ConfigureAwait(false))
                {
                    properties[name] = await world
                        .TrackEngineObjectAsync(frame, target, propertyId, contextId)
                        .ConfigureAwait(false);
                }
                else
                {
                    properties[name] = new EngineHandle(world, frame, target, propertyId, null, contextId);
                }
            }

            return properties;
        }

        public async Task<JsonElement?> JsonValueAsync()
        {
            if (_disposed || ObjectId is null)
            {
                return value?.Clone();
            }

            var response = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = ObjectId,
                        ["functionDeclaration"] = "function() { return this; }",
                        ["returnByValue"] = true,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            return ValueOf(response)?.Clone();
        }

        public async Task<T> JsonValueAsync<T>()
        {
            var answer = await JsonValueAsync().ConfigureAwait(false);
            return answer is { } raw ? raw.Deserialize<T>(JsonDefaults.Options)! : default!;
        }

        public IElementHandle? AsElement() => null;

        private async Task<Dictionary<string, object>> ArgumentAsync(object? arg)
        {
            if (arg is EngineHandle { ObjectId: { } otherId } && !ReferenceEquals(arg, this))
            {
                return new Dictionary<string, object> { ["objectId"] = otherId };
            }

            if (arg is IElementHandle element && s_refs.TryGetValue(element, out var elementRef))
            {
                return new Dictionary<string, object>
                {
                    ["objectId"] = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false),
                };
            }

            return CdpArgument(arg);
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
            return ObjectId is null ? ValueTask.CompletedTask : new ValueTask(ReleaseAsync(target.Session, ObjectId));
        }

        private async Task<JsonElement?> EvaluateByValueAsync(string expression, object? arg)
        {
            if (_disposed)
            {
                throw new PlaywrightException("JSHandle is disposed!");
            }

            if (ObjectId is null)
            {
                return null;
            }

            var response = await target
                .Session.SendAsync(
                    "Runtime.callFunctionOn",
                    new Dictionary<string, object>
                    {
                        ["objectId"] = ObjectId,
                        ["functionDeclaration"] = "function(__arg) { return (" + expression + ")(this, __arg); }",
                        ["arguments"] = new object[] { await ArgumentAsync(arg).ConfigureAwait(false) },
                        ["returnByValue"] = true,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            if (response is { } root && root.TryGetProperty("exceptionDetails", out var details))
            {
                throw ScriptFailure(details);
            }

            return ValueOf(response)?.Clone();
        }

        private static async Task<bool> IsElementAsync(Target target, string objectId)
        {
            try
            {
                var described = await target
                    .Session.SendAsync("DOM.describeNode", new Dictionary<string, object> { ["objectId"] = objectId })
                    .ConfigureAwait(false);
                return described is { } response
                    && response.TryGetProperty("node", out var node)
                    && node.TryGetProperty("nodeType", out var nodeType)
                    && nodeType.GetInt32() is 1 or 9;
            }
            catch (PlaywrightException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The engine-world object id of a tracked handle; on Chromium the object comes from the isolated utility world, elsewhere from the
    /// main world.
    /// </summary>
    private static async Task<string> EngineObjectIdOfAsync(PageWorld world, IElementHandle handle)
    {
        if (!s_refs.TryGetValue(handle, out var elementRef))
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the element was not created through the page fallback",
                retryable: true
            );
        }

        return await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
    }

    private async Task<string> EngineObjectIdAsync(ElementRef element)
    {
        var contextId = await EngineContextIdAsync(element.Frame).ConfigureAwait(false);
        if (
            element.EngineObjectId is { } known
            && element.EngineLease is not null
            && element.EngineContextId == contextId
        )
        {
            return known;
        }

        var target = await TargetForAsync(element.Frame).ConfigureAwait(false);
        var utilityObject = await UtilityObjectIdAsync(element, target).ConfigureAwait(false);
        if (UsesEngineWorld(element.Frame.Page))
        {
            // Playwright's utility world is the engine world on Chromium, so the object resolved from the stash is already in the
            // execution context the engine calls use: no need to round-trip it through DOM.describeNode and DOM.resolveNode.
            var utilityContext = await UtilityContextIdAsync(element.Frame, target).ConfigureAwait(false);
            element.EngineLease?.Release();
            element.EngineObjectId = utilityObject;
            element.EngineContextId = utilityContext;
            element.EngineLease = new EngineObjectLease(target.Session, utilityObject);
            return utilityObject;
        }

        JsonElement? described;
        try
        {
            described = await target
                .Session.SendAsync("DOM.describeNode", new Dictionary<string, object> { ["objectId"] = utilityObject })
                .ConfigureAwait(false);
        }
        finally
        {
            await ReleaseAsync(target.Session, utilityObject).ConfigureAwait(false);
        }

        var backendNodeId =
            described is { } nodeResponse && nodeResponse.TryGetProperty("node", out var node)
                ? node.GetProperty("backendNodeId").GetInt32()
                : throw StaleElement();
        var engineContext = await EngineContextIdAsync(element.Frame).ConfigureAwait(false);
        var resolved = await target
            .Session.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object>
                {
                    ["backendNodeId"] = backendNodeId,
                    ["executionContextId"] = engineContext,
                }
            )
            .ConfigureAwait(false);
        var objectId =
            resolved is { } answer
            && answer.TryGetProperty("object", out var resolvedObject)
            && resolvedObject.TryGetProperty("objectId", out var id)
                ? id.GetString() ?? throw StaleElement()
                : throw StaleElement();
        element.EngineLease?.Release();
        element.EngineObjectId = objectId;
        element.EngineContextId = engineContext;
        element.EngineLease = new EngineObjectLease(target.Session, objectId);
        return objectId;
    }

    private async Task<string> EngineObjectIdOfAsync(IElementHandle handle)
    {
        return await EngineObjectIdOfAsync(this, handle).ConfigureAwait(false);
    }

    private async Task<string> UtilityObjectIdAsync(ElementRef element, Target target)
    {
        var contextId = await UtilityContextIdAsync(element.Frame, target).ConfigureAwait(false);
        var group = JsonSerializer.Serialize(element.Group);
        var expression =
            "(() => { const list = globalThis.__e2e_iso_refs?.get("
            + group
            + "); return list?.["
            + element.Index
            + "] ?? null; })()";
        for (var attempt = 0; ; attempt++)
        {
            var response = await target
                .Session.SendAsync(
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
            if (result.TryGetProperty("objectId", out var objectId) && objectId.GetString() is { Length: > 0 } id)
            {
                return id;
            }

            if (attempt > 0)
            {
                throw StaleElement();
            }

            // A query after a recovery or a frame remount ran in the page's newer utility world than the one mapped when it began.
            var refreshed = await WaitForChangedUtilityContextAsync(element.Frame, target, contextId)
                .ConfigureAwait(false);
            if (refreshed is null || refreshed.Value == contextId)
            {
                throw StaleElement();
            }

            contextId = refreshed.Value;
        }
    }

    private async Task<int?> WaitForChangedUtilityContextAsync(IFrame frame, Target target, int current)
    {
        var frameId = await FrameIdAsync(target, frame).ConfigureAwait(false);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            lock (target)
            {
                if (
                    target.UtilityByFrame.TryGetValue(frameId, out var mapped)
                    && mapped != current
                    && target.Contexts.ContainsKey(mapped)
                )
                {
                    return mapped;
                }
            }

            await Task.Delay(5).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Makes a tracked Playwright element handle for an engine-world element object (stashing it for the ref selector).</summary>
    private async Task<IElementHandle> TrackEngineObjectAsync(
        IFrame frame,
        Target target,
        string engineObjectId,
        int engineContextId,
        int? knownBackendNodeId = null
    )
    {
        var backendNodeId = knownBackendNodeId;
        if (backendNodeId is null)
        {
            var described = await target
                .Session.SendAsync("DOM.describeNode", new Dictionary<string, object> { ["objectId"] = engineObjectId })
                .ConfigureAwait(false);
            backendNodeId =
                described is { } nodeResponse && nodeResponse.TryGetProperty("node", out var node)
                    ? node.GetProperty("backendNodeId").GetInt32()
                    : throw StaleElement();
        }
        var utilityContext = await UtilityContextIdAsync(frame, target).ConfigureAwait(false);
        var resolved = await target
            .Session.SendAsync(
                "DOM.resolveNode",
                new Dictionary<string, object>
                {
                    ["backendNodeId"] = backendNodeId.Value,
                    ["executionContextId"] = utilityContext,
                }
            )
            .ConfigureAwait(false);
        var utilityObject = resolved?.GetProperty("object").GetProperty("objectId").GetString();
        if (utilityObject is null)
        {
            throw StaleElement();
        }

        var group = NewGroup();
        await target
            .Session.SendAsync(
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
        await ReleaseAsync(target.Session, utilityObject).ConfigureAwait(false);
        try
        {
            return await ResolveHandleAsync(frame, group, 0, engineObjectId, engineContextId, target.Session)
                .ConfigureAwait(false);
        }
        finally
        {
            await ForgetGroupAsync(frame, group).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// A function the engine installed once in an execution context, as upstream's <c>installed</c> (page.ts): every call runs the
    /// same function object with the element it names, instead of sending the source again.
    /// </summary>
    private async Task<string> InstalledElementFunctionAsync(Target target, int contextId, string source)
    {
        Task<string> install;
        var key = (contextId, source);
        lock (target)
        {
            if (!target.ElementFunctions.TryGetValue(key, out install!))
            {
                install = InstallElementFunctionAsync(target, contextId, source);
                target.ElementFunctions[key] = install;
            }
        }

        try
        {
            return await install.ConfigureAwait(false);
        }
        catch
        {
            lock (target)
            {
                if (target.ElementFunctions.TryGetValue(key, out var current) && ReferenceEquals(current, install))
                {
                    target.ElementFunctions.Remove(key);
                }
            }

            throw;
        }
    }

    private static async Task<string> InstallElementFunctionAsync(Target target, int contextId, string source)
    {
        var response = await target
            .Session.SendAsync(
                "Runtime.evaluate",
                new Dictionary<string, object> { ["contextId"] = contextId, ["expression"] = "(" + source + ")" }
            )
            .ConfigureAwait(false);
        return ObjectResult(response)
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the page could not install the engine function",
                retryable: true
            );
    }

    private async Task<T> ElementEvaluateCoreAsync<T>(ElementRef element, string script, object? arg)
    {
        var target = await TargetForAsync(element.Frame).ConfigureAwait(false);
        var objectId = await EngineObjectIdAsync(element).ConfigureAwait(false);
        return await CallInstalledAsync<T>(target, element.EngineContextId, objectId, script, arg)
            .ConfigureAwait(false);
    }

    // Calls an element script, installed once in the object's execution context, with the object as its element.
    private async Task<T> CallInstalledAsync<T>(
        Target target,
        int contextId,
        string objectId,
        string script,
        object? arg
    )
    {
        var installed = await InstalledElementFunctionAsync(target, contextId, script).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = installed,
            ["functionDeclaration"] = "function(element, __arg) { return this(element, __arg); }",
            ["arguments"] = new object[]
            {
                new Dictionary<string, object> { ["objectId"] = objectId },
                CdpArgument(arg),
            },
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    // Calls a script with the object as its element, sending the source with the call.
    private static async Task<T> CallOnObjectAsync<T>(Target target, string objectId, string script, object? arg)
    {
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] = "function(__arg) { return (" + script + ")(this, __arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    private async Task<IElementHandle?> ElementEvaluateHandleCoreAsync(ElementRef element, string script, object? arg)
    {
        var world = element.World;
        var target = await TargetForAsync(element.Frame).ConfigureAwait(false);
        var objectId = await world.EngineObjectIdAsync(element).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = objectId,
            ["functionDeclaration"] = "function(__arg) { return (" + script + ")(this, __arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = false,
            ["awaitPromise"] = true,
        };
        var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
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

        var described = await target
            .Session.SendAsync("DOM.describeNode", new Dictionary<string, object> { ["objectId"] = resultObject })
            .ConfigureAwait(false);
        if (
            described is not { } nodeResponse
            || !nodeResponse.GetProperty("node").TryGetProperty("nodeType", out var nodeType)
            || nodeType.GetInt32() is not (1 or 9)
        )
        {
            await ReleaseAsync(target.Session, resultObject).ConfigureAwait(false);
            return null;
        }

        var resultContext = await world.EngineContextIdAsync(element.Frame).ConfigureAwait(false);
        var backend = nodeResponse.GetProperty("node").GetProperty("backendNodeId").GetInt32();
        return await world
            .TrackEngineObjectAsync(element.Frame, target, resultObject, resultContext, backend)
            .ConfigureAwait(false);
    }

    /// <summary>Resolves a stashed element back to a Playwright element handle, throwing <c>NODE_STALE</c> when it left the document.</summary>
    public static async Task<IElementHandle> ResolveHandleAsync(
        IFrame frame,
        string group,
        int index,
        string? engineObjectId = null,
        int? engineContextId = null,
        ICDPSession? session = null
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
            EngineObjectId = engineObjectId,
            EngineContextId = engineContextId ?? 0,
            EngineLease =
                engineObjectId is not null && session is not null
                    ? new EngineObjectLease(session, engineObjectId)
                    : null,
        };
        s_refs.AddOrUpdate(handles[0], elementRef);
        return handles[0];
    }

    private async Task EnsurePageTargetAsync()
    {
        if (_pageTarget is not null)
        {
            return;
        }

        await _targetGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_pageTarget is not null)
            {
                return;
            }

            if (_page.IsClosed)
            {
                throw new EngineException(EngineErrorCodes.EngineFailure, "the page is closed", retryable: false);
            }

            var cdp = await _page.Context.NewCDPSessionAsync(_page).ConfigureAwait(false);
            var target = new Target(_page.MainFrame, cdp, owned: false);
            try
            {
                await AttachTargetAsync(target).ConfigureAwait(false);
            }
            catch
            {
                await DetachQuietlyAsync(cdp).ConfigureAwait(false);
                throw;
            }

            _page.Close += (_, _) => _ = DetachAllAsync();
            _page.FrameDetached += (_, detached) => ForgetFrame(detached);
            _pageTarget = target;
        }
        finally
        {
            _targetGate.Release();
        }
    }

    private async Task AttachTargetAsync(Target target)
    {
        target.Session.Event("Runtime.executionContextCreated").OnEvent += (_, payload) =>
            OnContextCreated(target, payload);
        target.Session.Event("Runtime.executionContextDestroyed").OnEvent += (_, payload) =>
            OnContextDestroyed(target, payload);
        target.Session.Event("Runtime.executionContextsCleared").OnEvent += (_, payload) => OnContextsCleared(target);
        target.Session.Event("Runtime.consoleAPICalled").OnEvent += (_, payload) =>
            ReleaseConsoleArguments(target, payload);
        target.Session.Event("Runtime.exceptionThrown").OnEvent += (_, payload) => ReleaseException(target, payload);
        await target.Session.SendAsync("Runtime.enable").ConfigureAwait(false);
    }

    /// <summary>
    /// The extra CDP session hears each console call too: releasing its argument objects at once keeps the page's logged objects
    /// collectable, as they are once Chromium's console history drops them on Playwright's own session.
    /// </summary>
    private static void ReleaseConsoleArguments(Target target, JsonElement? payload)
    {
        if (
            payload is not { } value
            || !value.TryGetProperty("args", out var args)
            || args.ValueKind != JsonValueKind.Array
        )
        {
            return;
        }

        foreach (var argument in args.EnumerateArray())
        {
            ReleaseEventObject(target, argument);
        }
    }

    private static void ReleaseException(Target target, JsonElement? payload)
    {
        if (
            payload is not { } value
            || !value.TryGetProperty("exceptionDetails", out var details)
            || !details.TryGetProperty("exception", out var exception)
        )
        {
            return;
        }

        ReleaseEventObject(target, exception);
    }

    [SlopwatchSuppress("SW003", "The target or its logged object is already gone when the release runs")]
    private static void ReleaseEventObject(Target target, JsonElement remote)
    {
        if (
            remote.ValueKind != JsonValueKind.Object
            || !remote.TryGetProperty("objectId", out var objectId)
            || objectId.GetString() is not { Length: > 0 } id
        )
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await target
                    .Session.SendAsync("Runtime.releaseObject", new Dictionary<string, object> { ["objectId"] = id })
                    .WaitAsync(TimeSpan.FromSeconds(2))
                    .ConfigureAwait(false);
            }
            catch
            {
                // The session or its object is already gone.
            }
        });
    }

    [SlopwatchSuppress("SW003", "The target is already gone when its CDP session detaches")]
    private async Task DetachAllAsync()
    {
        Target[] targets;
        lock (_targetsLock)
        {
            targets = _targetsByRoot.Values.Append(_pageTarget).OfType<Target>().ToArray();
            _targetsByRoot.Clear();
            _targetRootByFrame.Clear();
        }

        foreach (var target in targets)
        {
            await DetachQuietlyAsync(target.Session).ConfigureAwait(false);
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

    private static bool IsUnder(IFrame frame, IFrame root)
    {
        for (var at = frame; at is not null; at = at.ParentFrame)
        {
            if (ReferenceEquals(at, root))
            {
                return true;
            }
        }

        return false;
    }

    private void ForgetFrame(IFrame frame)
    {
        lock (_targetsLock)
        {
            _targetRootByFrame.Remove(frame);
            foreach (
                var key in _targetRootByFrame
                    .Where(pair => ReferenceEquals(pair.Value, frame))
                    .Select(pair => pair.Key)
                    .ToList()
            )
            {
                _targetRootByFrame.Remove(key);
            }

            if (_targetsByRoot.Remove(frame, out var target))
            {
                _ = DetachQuietlyAsync(target.Session);
            }
        }
    }

    [SlopwatchSuppress("SW003", "A frame without its own CDP session belongs to its parent's session")]
    private async Task<Target> TargetForAsync(IFrame frame)
    {
        if (ReferenceEquals(frame, _page.MainFrame))
        {
            await EnsurePageTargetAsync().ConfigureAwait(false);
            return _pageTarget!;
        }

        lock (_targetsLock)
        {
            if (_targetRootByFrame.TryGetValue(frame, out var knownRoot))
            {
                if (!knownRoot.IsDetached && IsUnder(frame, knownRoot))
                {
                    if (ReferenceEquals(knownRoot, _page.MainFrame))
                    {
                        if (_pageTarget is { } existing)
                        {
                            return existing;
                        }
                    }
                    else if (_targetsByRoot.TryGetValue(knownRoot, out var existingTarget))
                    {
                        return existingTarget;
                    }
                }
                else
                {
                    _targetRootByFrame.Remove(frame);
                    if (!ReferenceEquals(knownRoot, _page.MainFrame) && _targetsByRoot.Remove(knownRoot, out var stale))
                    {
                        _ = DetachQuietlyAsync(stale.Session);
                    }
                }
            }
        }

        await EnsurePageTargetAsync().ConfigureAwait(false);
        await _targetGate.WaitAsync().ConfigureAwait(false);
        try
        {
            lock (_targetsLock)
            {
                if (
                    _targetRootByFrame.TryGetValue(frame, out var knownRoot)
                    && !knownRoot.IsDetached
                    && IsUnder(frame, knownRoot)
                )
                {
                    if (ReferenceEquals(knownRoot, _page.MainFrame))
                    {
                        return _pageTarget!;
                    }

                    if (_targetsByRoot.TryGetValue(knownRoot, out var existingTarget))
                    {
                        return existingTarget;
                    }
                }
            }

            IFrame root = _page.MainFrame;
            ICDPSession? owned = null;
            for (var current = frame; current.ParentFrame is not null; current = current.ParentFrame)
            {
                try
                {
                    owned = await _page.Context.NewCDPSessionAsync(current).ConfigureAwait(false);
                    root = current;
                    break;
                }
                catch (PlaywrightException ex)
                    when (ex.Message.Contains("does not have a separate CDP session", StringComparison.Ordinal))
                {
                    // Part of the parent frame's session: ask for that one.
                }
            }

            if (owned is not null && _targetsByRoot.TryGetValue(root, out var already))
            {
                await DetachQuietlyAsync(owned).ConfigureAwait(false);
                lock (_targetsLock)
                {
                    _targetRootByFrame[frame] = root;
                }

                return already;
            }

            if (owned is null)
            {
                lock (_targetsLock)
                {
                    _targetRootByFrame[frame] = _page.MainFrame;
                }

                return _pageTarget!;
            }

            var target = new Target(root, owned, owned: true);
            try
            {
                await AttachTargetAsync(target).ConfigureAwait(false);
            }
            catch
            {
                await DetachQuietlyAsync(owned).ConfigureAwait(false);
                throw;
            }

            lock (_targetsLock)
            {
                _targetsByRoot[root] = target;
                _targetRootByFrame[frame] = root;
            }

            return target;
        }
        finally
        {
            _targetGate.Release();
        }
    }

    private static void OnContextCreated(Target target, JsonElement? payload)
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
        var utilityWorld = type != "default" && name.StartsWith("__playwright_utility_world", StringComparison.Ordinal);
        lock (target)
        {
            target.Contexts[id] = new ContextState(id, name, frameId, type);
            if (type == "default")
            {
                target.MainByFrame[frameId] = id;
            }
            else if (utilityWorld)
            {
                // Runtime.enable reports an existing document's worlds again, possibly older ones first: the newest utility world is
                // the one Playwright evaluates in (a recovered page has a new one beside the old page's).
                if (!target.UtilityByFrame.TryGetValue(frameId, out var knownUtility) || id > knownUtility)
                {
                    target.UtilityByFrame[frameId] = id;
                }
            }

            target.GlobalByContext.Remove(id);
            target.ReadersInstalled.Remove(id);
            target.ReaderTasks.Remove(id);
            foreach (var key in target.ElementFunctions.Keys.Where(key => key.ContextId == id).ToList())
            {
                target.ElementFunctions.Remove(key);
            }
        }

        if (utilityWorld)
        {
            // A new document's engine world gets the reader receiver and the frame channel patch at once (upstream's script to
            // evaluate on new documents in its isolated world).
            var install = InstallEngineWorldAsync(target, id);
            lock (target)
            {
                if (target.Contexts.ContainsKey(id))
                {
                    target.ReaderTasks[id] = install;
                }
            }
        }
    }

    private static void OnContextDestroyed(Target target, JsonElement? payload)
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

        lock (target)
        {
            target.Contexts.Remove(id);
            target.GlobalByContext.Remove(id);
            target.ReadersInstalled.Remove(id);
            target.ReaderTasks.Remove(id);
            foreach (var key in target.ElementFunctions.Keys.Where(key => key.ContextId == id).ToList())
            {
                target.ElementFunctions.Remove(key);
            }

            foreach (var key in target.MainByFrame.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
            {
                target.MainByFrame.Remove(key);
            }

            foreach (var key in target.UtilityByFrame.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
            {
                target.UtilityByFrame.Remove(key);
            }
        }
    }

    private static void OnContextsCleared(Target target)
    {
        lock (target)
        {
            target.Contexts.Clear();
            target.MainByFrame.Clear();
            target.UtilityByFrame.Clear();
            target.GlobalByContext.Clear();
            target.ReadersInstalled.Clear();
            target.ReaderTasks.Clear();
            target.ElementFunctions.Clear();
        }
    }

    private async Task<string> FrameIdAsync(Target target, IFrame frame)
    {
        if (s_frameStates.TryGetValue(frame, out var existing) && existing.FrameId is { } known)
        {
            return known;
        }

        var chain = new List<IFrame>();
        for (var current = frame; current is not null; current = current.ParentFrame)
        {
            chain.Insert(0, current);
            if (ReferenceEquals(current, target.Root))
            {
                break;
            }
        }

        var tree = await target.Session.SendAsync("Page.getFrameTree").ConfigureAwait(false);
        if (
            tree is not { } response
            || !response.TryGetProperty("frameTree", out var root)
            || chain.Count == 0
            || !ReferenceEquals(chain[0], target.Root)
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
    private async Task<int> ContextIdAsync(Target target, IFrame frame, bool utility)
    {
        if (frame.IsDetached)
        {
            throw new EngineException(EngineErrorCodes.NodeStale, "the frame left the document", retryable: true);
        }

        var frameId = await FrameIdAsync(target, frame).ConfigureAwait(false);
        for (var attempt = 0; attempt < 100; attempt++)
        {
            lock (target)
            {
                var map = utility ? target.UtilityByFrame : target.MainByFrame;
                if (map.TryGetValue(frameId, out var id) && target.Contexts.ContainsKey(id))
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
                await target.Session.SendAsync("Runtime.enable").ConfigureAwait(false);
            }

            await Task.Delay(5).ConfigureAwait(false);
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            utility ? "the frame has no Playwright utility world" : "the frame has no main world",
            retryable: true
        );
    }

    private async Task<int> MainContextIdAsync(IFrame frame, Target target) =>
        await ContextIdAsync(target, frame, utility: false).ConfigureAwait(false);

    private async Task<int> UtilityContextIdAsync(IFrame frame, Target target) =>
        await ContextIdAsync(target, frame, utility: true).ConfigureAwait(false);

    /// <summary>The engine-world execution context of <paramref name="frame"/>: the isolated utility world on Chromium, else the main world.</summary>
    private async Task<int> EngineContextIdAsync(IFrame frame)
    {
        var target = await TargetForAsync(frame).ConfigureAwait(false);
        if (!UsesEngineWorld(frame.Page))
        {
            return await MainContextIdAsync(frame, target).ConfigureAwait(false);
        }

        var contextId = await UtilityContextIdAsync(frame, target).ConfigureAwait(false);
        await EnsureReaderAsync(target, contextId).ConfigureAwait(false);
        return contextId;
    }

    /// <summary>
    /// Installs the isolated reader's receiver and the frame channel patch in a document's engine world and replays what the
    /// main-world hook could not deliver, once per execution context (upstream's <c>Page.addScriptToEvaluateOnNewDocument</c> for the
    /// receiver plus <c>READER_SCRIPTS.replay</c>).
    /// </summary>
    [SlopwatchSuppress("SW003", "A document that went away while its receiver installed has nothing left to install")]
    private static async Task InstallEngineWorldAsync(Target target, int contextId)
    {
        try
        {
            var install =
                DocumentScripts.IsolatedReaderReceiver
                + "\n;\n"
                + DocumentScripts.IsolatedReaderReplay
                + "\n;\n"
                + DocumentScripts.FrameChannelPatch
                + "\n;true";
            var response = await target
                .Session.SendAsync(
                    "Runtime.evaluate",
                    new Dictionary<string, object>
                    {
                        ["contextId"] = contextId,
                        ["expression"] = install,
                        ["returnByValue"] = true,
                        ["awaitPromise"] = true,
                    }
                )
                .ConfigureAwait(false);
            if (response is { } root && root.TryGetProperty("exceptionDetails", out var details))
            {
                throw ScriptFailure(details);
            }

            lock (target)
            {
                if (target.Contexts.ContainsKey(contextId))
                {
                    target.ReadersInstalled.Add(contextId);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A document that navigated away as its receiver installed gets a fresh context that installs it again.
        }
    }

    /// <summary>Awaits the install started when the utility context was created; starts one when the install was never scheduled.</summary>
    private static async Task EnsureReaderAsync(Target target, int contextId)
    {
        Task? existing;
        lock (target)
        {
            if (target.ReadersInstalled.Contains(contextId))
            {
                return;
            }

            target.ReaderTasks.TryGetValue(contextId, out existing);
        }

        if (existing is not null)
        {
            await existing.ConfigureAwait(false);
            return;
        }

        await InstallEngineWorldAsync(target, contextId).ConfigureAwait(false);
    }

    [SlopwatchSuppress("SW003", "A context that went away has no global object left to keep")]
    private async Task<string> GlobalObjectIdAsync(Target target, int contextId)
    {
        lock (target)
        {
            if (target.GlobalByContext.TryGetValue(contextId, out var known))
            {
                return known;
            }
        }

        var response = await target
            .Session.SendAsync(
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

        lock (target)
        {
            target.GlobalByContext[contextId] = objectId;
        }

        return objectId;
    }

    private async Task<T> FrameEvaluateCoreAsync<T>(IFrame frame, string script, object? arg)
    {
        var target = await TargetForAsync(frame).ConfigureAwait(false);
        var contextId = await EngineContextIdAsync(frame).ConfigureAwait(false);
        var globalId = await GlobalObjectIdAsync(target, contextId).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["objectId"] = globalId,
            ["functionDeclaration"] = "function(__arg) { return (" + script + ")(__arg); }",
            ["arguments"] = new object[] { CdpArgument(arg) },
            ["returnByValue"] = true,
            ["awaitPromise"] = true,
        };
        var response = await target.Session.SendAsync("Runtime.callFunctionOn", parameters).ConfigureAwait(false);
        return ConvertResult<T>(response);
    }

    /// <summary>
    /// Scrolls the element into view the way the browser does (upstream's <c>DOM.scrollIntoViewIfNeeded</c> on the frame's own
    /// session): over CDP on Chromium. Playwright's own scroll waits for a cross-origin frame below the fold to be stable, which never
    /// reports, so a frame's element scrolls itself into its ancestors' view in the page elsewhere.
    /// </summary>
    public static async Task ScrollIntoViewIfNeededAsync(IElementHandle element, OperationBudget budget)
    {
        budget.ThrowIfCancellationRequested();
        if (s_refs.TryGetValue(element, out var elementRef) && UsesEngineWorld(elementRef.Frame.Page))
        {
            var world = elementRef.World;
            var target = await world.TargetForAsync(elementRef.Frame).ConfigureAwait(false);
            var objectId = await world.EngineObjectIdAsync(elementRef).ConfigureAwait(false);
            budget.ThrowIfCancellationRequested();
            if (budget.Expired)
            {
                return;
            }

            await target
                .Session.SendAsync(
                    "DOM.scrollIntoViewIfNeeded",
                    new Dictionary<string, object> { ["objectId"] = objectId }
                )
                .ConfigureAwait(false);
            return;
        }

        var frame = elementRef?.Frame;
        if (frame is null)
        {
            try
            {
                frame = await OwnerFrameAsync(element).ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                frame = null;
            }
        }

        budget.ThrowIfCancellationRequested();
        if (budget.Expired)
        {
            return;
        }

        if (frame is null || frame.ParentFrame is null)
        {
            await element
                .ScrollIntoViewIfNeededAsync(
                    new ElementHandleScrollIntoViewIfNeededOptions { Timeout = budget.PlaywrightTimeout }
                )
                .ConfigureAwait(false);
            return;
        }

        await ElementEvaluateAsync<object?>(
                element,
                "(el) => Element.prototype.scrollIntoView.call(el, { block: 'nearest', inline: 'nearest', behavior: 'instant' })"
            )
            .ConfigureAwait(false);
    }

    /// <summary>Releases one CDP object handle on the session that owns <paramref name="frame"/>'s target.</summary>
    internal async Task ReleaseObjectAsync(IFrame frame, string objectId)
    {
        var target = await TargetForAsync(frame).ConfigureAwait(false);
        await ReleaseAsync(target.Session, objectId).ConfigureAwait(false);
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

    private static JsonElement? ValueOf(JsonElement? response)
    {
        if (response is not { } root)
        {
            return null;
        }

        if (root.TryGetProperty("exceptionDetails", out var details))
        {
            throw ScriptFailure(details);
        }

        if (!root.TryGetProperty("result", out var result))
        {
            return null;
        }

        if (result.TryGetProperty("value", out var value))
        {
            return value.Clone();
        }

        return null;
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

    /// <summary>The main-world evaluation channel of <paramref name="page"/>'s context, when it has one. .NET-only.</summary>
    public static MainWorldChannel? ChannelFor(IPage page) => MainWorldChannel.For(page.Context);

    // Whether a context's value reads go through a string handle: a configured Firefox or WebKit context. .NET-only.
    public static bool ReadsByText(IBrowserContext context)
    {
        try
        {
            return s_engineContexts.TryGetValue(context, out _)
                && context.Browser?.BrowserType.Name is "firefox" or "webkit";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<IFrame?> ReadsByTextElementAsync(IElementHandle element)
    {
        try
        {
            return await element.OwnerFrameAsync().ConfigureAwait(false) is { } frame && ReadsByText(frame.Page.Context)
                ? frame
                : null;
        }
        catch (PlaywrightException)
        {
            // The page or the frame went away: the direct evaluation reports it as it always did.
            return null;
        }
    }

    private static async Task<bool> ReadsByTextAsync(IElementHandle element) =>
        await ReadsByTextElementAsync(element).ConfigureAwait(false) is not null;

    // A function that answers its result as JSON text. The replacer reads each value from its holder, past a toJSON the page put on a
    // prototype (Prototype.js 1.6 does on Array). .NET-only.
    internal static string AsText(string script) =>
        "async (...args) => { const source = ("
        + script
        + "); "
        + "const value = typeof source === \"function\" ? await source(...args) : await source; "
        + "return (globalThis."
        + OwnBuiltins.KeptKey
        + "?.stringify ?? JSON.stringify)(value, function (key) { return this[key]; }) ?? null; }";

    // Takes the result as a string from a handle. Playwright's serializer on Firefox and WebKit answers no value for any other result
    // once the page replaced a built-in, such as `window.Map = 1`, and raises nothing. .NET-only.
    private static async Task<T> ByTextAsync<T>(string script, Func<string, Task<IJSHandle>> evaluate)
    {
        var handle = await evaluate(script).ConfigureAwait(false);
        try
        {
            return ParseText<T>(await handle.JsonValueAsync<string?>().ConfigureAwait(false));
        }
        finally
        {
            WebSupport.DisposeQuietly(handle);
        }
    }

    /// <summary>Reads a value the page-side boundary wrote as JSON text. .NET-only.</summary>
    internal static T ParseText<T>(string? text)
    {
        if (text is null)
        {
            return default!;
        }

        using var document = JsonDocument.Parse(
            text,
            new JsonDocumentOptions { MaxDepth = JsonDefaults.ObservationDepth }
        );
        var value = document.RootElement;
        if (value.ValueKind == JsonValueKind.Null)
        {
            return default!;
        }

        return typeof(T) == typeof(JsonElement) || typeof(T) == typeof(JsonElement?)
            ? (T)(object)value.Clone()
            : value.Deserialize<T>(JsonDefaults.ObservationOptions)!;
    }

    // Runs a frame's text-returning script through the main-world channel when the page broke Playwright's own evaluation, or
    // through Playwright first and the channel when that failure is the page's replaced built-ins. .NET-only.
    private static async Task<T> FrameTextOrChannelAsync<T>(
        IFrame frame,
        string expression,
        object? arg,
        Func<string, Task<IJSHandle>> evaluate
    )
    {
        var channel = MainWorldChannel.For(frame.Page.Context);
        if (channel is not null && channel.IsActive(frame))
        {
            return ParseText<T>(await channel.FrameTextAsync(frame, expression, arg).ConfigureAwait(false));
        }

        try
        {
            return await ByTextAsync<T>(expression, evaluate).ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
        {
            channel.Activate(frame);
            return ParseText<T>(await channel.FrameTextAsync(frame, expression, arg).ConfigureAwait(false));
        }
    }

    // The element form of FrameTextOrChannelAsync. .NET-only.
    private static async Task<T> ElementTextOrChannelAsync<T>(
        IFrame frame,
        IElementHandle element,
        string expression,
        object? arg
    )
    {
        var channel = MainWorldChannel.For(frame.Page.Context);
        if (channel is not null && channel.IsActive(frame))
        {
            return ParseText<T>(await channel.ElementTextAsync(element, expression, arg).ConfigureAwait(false));
        }

        try
        {
            return await ByTextAsync<T>(expression, text =>
                    arg is null ? element.EvaluateHandleAsync(text) : element.EvaluateHandleAsync(text, arg)
                )
                .ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (channel is not null && WebErrors.IsPageUtilityFailure(ex))
        {
            channel.Activate(frame);
            return ParseText<T>(await channel.ElementTextAsync(element, expression, arg).ConfigureAwait(false));
        }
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
