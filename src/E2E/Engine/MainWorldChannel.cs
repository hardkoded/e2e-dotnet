// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// An evaluation channel for Playwright's main world on Firefox and WebKit, where Playwright's own in-page utility script
/// breaks once the page replaces or deletes a built-in such as <c>window.Array</c> (Playwright's <c>parseEvaluationResultValue</c>
/// calls the page's <c>Array.isArray</c> before any expression runs). .NET-only: Playwright for .NET has no public isolated-world
/// evaluation API there, and upstream reads Firefox and WebKit from an isolated world (e2e-inc/e2e#4280).
/// </summary>
/// <remarks>
/// A content-script selector engine in Playwright's utility world (whose built-ins the page cannot replace) passes each request to
/// a listener the port installs in the page's main world: an init script before page scripts on the main frame (and every WebKit
/// frame), or a script element injected into a Firefox subframe, whose init scripts Playwright does not run after navigation. The
/// listener captures the natives it needs from literals or before page scripts, evaluates the engine's or the caller's function,
/// and writes the reply onto the document element as attributes, which the port reads through Playwright's utility world. Requests
/// and replies avoid the page's <c>JSON</c>, <c>Array</c>, <c>Map</c>, <c>Object</c> and <c>Function</c> globals.
/// </remarks>
internal sealed class MainWorldChannel
{
    /// <summary>Playwright selector engine name of <see cref="DispatchEngineSource"/>.</summary>
    public const string DispatchSelectorEngine = "e2e-main";

    /// <summary>
    /// The content-script selector engine (runs in Playwright's utility world) that marks argument elements, passes requests to
    /// the main-world listener, queries a document, and cleans markers. Its selector body is base64 JSON. .NET-only.
    /// </summary>
    public const string DispatchEngineSource = """
        () => {
          const decode = (b64) => {
            const binary = atob(b64);
            const bytes = new Uint8Array(binary.length);
            for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
            return new TextDecoder().decode(bytes);
          };
          const carrier = (doc, text) => {
            const el = doc.createElement('e2e-channel');
            el.textContent = text;
            return el;
          };
          const queryAll = (root, body) => {
            const doc = root.nodeType === 9 ? root : (root.ownerDocument ?? document);
            let request;
            try {
              request = JSON.parse(decode(body));
            } catch (e) {
              return [carrier(doc, 'error')];
            }
            const html = doc.documentElement;
            if (request.op === 'mark') {
              const el = root.nodeType === 1 ? root : html;
              if (!el) return [carrier(doc, 'error')];
              const name = request.prefix + '-mark-' + request.token;
              const current = el.getAttribute(name);
              el.setAttribute(name, current === null || current === '' ? String(request.slot) : current + ',' + String(request.slot));
              return [el];
            }
            if (request.op === 'query-all') {
              const scope = root.nodeType === 9 ? root : (root.ownerDocument ?? document);
              const found = scope.querySelectorAll(request.selector);
              const out = [];
              for (let i = 0; i < found.length; i++) out.push(found[i]);
              return out;
            }
            if (request.op === 'clean') {
              if (html) {
                const markName = request.prefix + '-mark-' + request.token;
                const marks = doc.querySelectorAll('[' + markName + ']');
                for (let i = 0; i < marks.length; i++) marks[i].removeAttribute(markName);
                const retName = request.prefix + '-ret-' + request.token;
                const rets = doc.querySelectorAll('[' + retName + ']');
                for (let i = 0; i < rets.length; i++) rets[i].removeAttribute(retName);
                html.removeAttribute(request.prefix + '-reply-' + request.token);
              }
              return [html ?? carrier(doc, 'clean')];
            }
            if (!html) return [carrier(doc, 'unready')];
            const ready = request.prefix + '-ready';
            if (html.getAttribute(ready) !== '1' && request.bootstrap) {
              const script = doc.createElement('script');
              script.textContent = decode(request.bootstrap);
              (doc.head || html).appendChild(script);
              script.remove();
            }
            if (html.getAttribute(ready) !== '1') return [carrier(doc, 'unready')];
            if (request.op !== 'dispatch') return [carrier(doc, 'error')];
            html.setAttribute(request.prefix + '-req-id', request.id);
            html.setAttribute(request.prefix + '-req-token', request.token);
            html.setAttribute(request.prefix + '-req-expr', request.expression);
            html.setAttribute(request.prefix + '-req-mode', request.mode);
            html.setAttribute(request.prefix + '-req-args', request.args);
            doc.dispatchEvent(new Event(request.prefix + '-evt'));
            return [carrier(doc, 'ready')];
          };
          return { queryAll, query: (root, body) => queryAll(root, body)[0] ?? null };
        }
        """;

    /// <summary>The bootstrap the listener installs in a document's main world. .NET-only.</summary>
    private static string Bootstrap(string prefix) =>
        $$"""
            (() => {
              const doc = document;
              const htmlNow = () => doc.documentElement;
              const Obj = ({}).constructor;
              const Arr = [].constructor;
              const Str = ''.constructor;
              const Num = (0).constructor;
              const Bool = true.constructor;
              const Fn = (() => {}).constructor;
              const Reg = (/(?:)/).constructor;
              const isArr = Arr.isArray;
              const objectKeys = Obj.keys;
              const objectCreate = Obj.create;
              const objectDefine = Obj.defineProperty;
              const objectFreeze = Obj.freeze;
              const objectNames = Obj.getOwnPropertyNames;
              const objectDescriptor = Obj.getOwnPropertyDescriptor;
              const getAttr = Element.prototype.getAttribute;
              const setAttr = Element.prototype.setAttribute;
              const removeAttr = Element.prototype.removeAttribute;
              const qsa = Document.prototype.querySelectorAll;
              const addLocal = doc.addEventListener.bind(doc);
              const prefix = {{JsonSerializer.Serialize(prefix)}};
              const eventName = prefix + '-evt';
              const readyAttr = prefix + '-ready';
              const guard = prefix + '-installed';
              const reqIdAttr = prefix + '-req-id';
              const reqTokenAttr = prefix + '-req-token';
              const reqExprAttr = prefix + '-req-expr';
              const reqModeAttr = prefix + '-req-mode';
              const reqArgsAttr = prefix + '-req-args';
              const markPrefix = prefix + '-mark-';
              const retPrefix = prefix + '-ret-';
              const replyPrefix = prefix + '-reply-';
              const keptKey = '__e2eBuiltins';
              const markReady = () => {
                const h = htmlNow();
                if (h && getAttr.call(h, readyAttr) !== '1') {
                  try { setAttr.call(h, readyAttr, '1'); } catch (e) {}
                }
              };
              const seedBuiltins = () => {
                try {
                  if (objectDescriptor(globalThis, keptKey)) return;
                  const kept = objectCreate(null);
                  const names = objectNames(globalThis);
                  for (let i = 0; i < names.length; i++) {
                    const name = names[i];
                    if (name < 'A' || name >= '[') continue;
                    const descriptor = objectDescriptor(globalThis, name);
                    if (descriptor && 'value' in descriptor && descriptor.value !== undefined) kept[name] = descriptor.value;
                  }
                  kept.Array = Arr;
                  kept.Object = Obj;
                  kept.String = Str;
                  kept.Number = Num;
                  kept.Boolean = Bool;
                  kept.Function = Fn;
                  kept.RegExp = Reg;
                  try {
                    const json = globalThis.JSON;
                    if (json && typeof json === 'object' && typeof json.stringify === 'function') kept.stringify = json.stringify;
                  } catch (e) {}
                  objectDefine(globalThis, keptKey, {
                    value: objectFreeze(kept),
                    enumerable: false,
                    configurable: false,
                    writable: false,
                  });
                } catch (e) {}
              };
              if (doc[guard]) {
                seedBuiltins();
                markReady();
                return;
              }
              doc[guard] = '1';
              seedBuiltins();
              markReady();
              addLocal('DOMContentLoaded', markReady);
              addLocal('readystatechange', markReady);
              const handles = objectCreate(null);
              let next = 1;
              const reply = (id, kind, value) => {
                const h = htmlNow();
                if (!h) return;
                try {
                  setAttr.call(h, replyPrefix + id, kind + '\n' + (value === undefined || value === null ? '' : Str(value)));
                } catch (e) {}
              };
              const decodeValue = (node, els) => {
                if (!isArr(node)) return node;
                const tag = node[0];
                if (tag === 'a') {
                  const out = [];
                  for (let i = 1; i < node.length; i++) out[i - 1] = decodeValue(node[i], els);
                  return out;
                }
                if (tag === 'o') {
                  const out = {};
                  for (let i = 1; i + 1 < node.length; i += 2) {
                    const key = node[i];
                    if (key === '__proto__') continue;
                    out[key] = decodeValue(node[i + 1], els);
                  }
                  return out;
                }
                if (tag === 'el') {
                  const found = els[Str(node[1])];
                  if (found === undefined) throw new Error('Element is not attached to the DOM');
                  return found;
                }
                if (tag === 'h') {
                  if (!(node[1] in handles)) throw new Error('JSHandle is disposed!');
                  return handles[node[1]];
                }
                if (tag === 'u') return undefined;
                if (tag === 'f') {
                  const text = Str(node[1]);
                  if (text === 'NaN') return 0 / 0;
                  if (text === 'Infinity') return 1 / 0;
                  if (text === '-Infinity') return -1 / 0;
                  return -0;
                }
                return undefined;
              };
              addLocal(eventName, (event) => {
                const h = htmlNow();
                if (!h) return;
                let id, token, expression, mode, argsText;
                try {
                  id = getAttr.call(h, reqIdAttr);
                  token = getAttr.call(h, reqTokenAttr);
                  expression = getAttr.call(h, reqExprAttr);
                  mode = getAttr.call(h, reqModeAttr);
                  argsText = getAttr.call(h, reqArgsAttr);
                } catch (e) {
                  return;
                }
                try {
                  removeAttr.call(h, reqIdAttr);
                  removeAttr.call(h, reqTokenAttr);
                  removeAttr.call(h, reqExprAttr);
                  removeAttr.call(h, reqModeAttr);
                  removeAttr.call(h, reqArgsAttr);
                } catch (e) {}
                if (mode === 'release') {
                  delete handles[expression];
                  return;
                }
                const els = objectCreate(null);
                const markName = markPrefix + token;
                const retName = retPrefix + token;
                try {
                  const marked = qsa.call(doc, '[' + markName + ']');
                  for (let i = 0; i < marked.length; i++) {
                    const el = marked[i];
                    const value = getAttr.call(el, markName);
                    if (value !== null) {
                      const slots = value.split(',');
                      for (let j = 0; j < slots.length; j++) els[slots[j]] = el;
                    }
                    removeAttr.call(el, markName);
                  }
                } catch (e) {}
                (async () => {
                  try {
                    let fn;
                    try {
                      fn = Fn('return (' + expression + ');')();
                    } catch (e) {
                      reply(id, 'error', (e && e.name ? Str(e.name) : 'Error') + '\n' + (e && e.message ? Str(e.message) : Str(e)));
                      return;
                    }
                    try {
                      const wire = argsText ? Fn('return (' + argsText + ');')() : [];
                      const args = [];
                      for (let i = 0; i < wire.length; i++) args[i] = decodeValue(wire[i], els);
                      let value = fn;
                      if (typeof value === 'function') value = value(...args);
                      value = await value;
                      if (mode === 'text') {
                        if (value === null || value === undefined) reply(id, 'null', '');
                        else if (typeof value === 'string') reply(id, 'text', value);
                        else reply(id, 'error', 'TypeError\nthe evaluation returned no text');
                      } else if (mode === 'handle') {
                        if (value !== null && value !== undefined && typeof value === 'object' && value.nodeType === 1) {
                          setAttr.call(value, retName, '0');
                          reply(id, 'element', '');
                        } else {
                          const key = Str(next++);
                          handles[key] = value;
                          reply(id, 'handle', key);
                        }
                      } else {
                        reply(id, 'error', 'Error\nunknown page channel mode');
                      }
                    } catch (e) {
                      reply(id, 'error', (e && e.name ? Str(e.name) : 'Error') + '\n' + (e && e.message ? Str(e.message) : Str(e)));
                    }
                  } catch (e) {
                    reply(id, 'error', 'Error\n' + Str(e));
                  }
                })();
              });
            })();
            """;

    private static readonly ConditionalWeakTable<IBrowserContext, MainWorldChannel> s_channels = new();

    private readonly ConditionalWeakTable<IFrame, FrameState> _frames = new();

    private readonly ConditionalWeakTable<IPage, object> _watched = new();

    private readonly IBrowserContext _context;

    private readonly string _prefix;

    private MainWorldChannel(IBrowserContext context)
    {
        _context = context;
        _prefix = "data-e2e-ch-" + Guid.NewGuid().ToString("N");
    }

    private sealed class FrameState
    {
        public long Generation;

        public bool Active;
    }

    /// <summary>The channel of a browser context the web engine configured on Firefox or WebKit, if any.</summary>
    public static MainWorldChannel? For(IBrowserContext context) =>
        s_channels.TryGetValue(context, out var channel) ? channel : null;

    /// <summary>Installs the main-world listener init script on a configured Firefox or WebKit context. .NET-only.</summary>
    public static async Task ConfigureAsync(IBrowserContext context)
    {
        if (For(context) is not null)
        {
            return;
        }

        var channel = new MainWorldChannel(context);
        if (!s_channels.TryAdd(context, channel))
        {
            return;
        }

        await context.AddInitScriptAsync(Bootstrap(channel._prefix)).ConfigureAwait(false);
        channel.WatchPages();
    }

    private void WatchPages()
    {
        foreach (var page in _context.Pages)
        {
            Watch(page);
        }

        _context.Page += (_, page) => Watch(page);
    }

    private void Watch(IPage page)
    {
        if (!_watched.TryAdd(page, new object()))
        {
            return;
        }

        page.FrameNavigated += (_, frame) => Forget(frame);
        page.FrameDetached += (_, frame) => Forget(frame);
    }

    /// <summary>Whether the channel already carries this frame's evaluations.</summary>
    public bool IsActive(IFrame frame) => _frames.TryGetValue(frame, out var state) && state.Active;

    /// <summary>Starts routing this frame's main-world evaluations through the channel.</summary>
    public void Activate(IFrame frame) => State(frame).Active = true;

    private FrameState State(IFrame frame) => _frames.GetValue(frame, static _ => new FrameState());

    private long Generation(IFrame frame) => _frames.TryGetValue(frame, out var state) ? state.Generation : 0;

    private void Forget(IFrame frame)
    {
        if (_frames.TryGetValue(frame, out var state))
        {
            state.Generation++;
            state.Active = false;
        }
    }

    private string Attr(string suffix) => _prefix + suffix;

    /// <summary>An explicit JavaScript <c>undefined</c> in the channel's argument wire format.</summary>
    internal sealed class UndefinedArg
    {
        public static readonly UndefinedArg Value = new();

        private UndefinedArg() { }
    }

    private sealed record Reply(string Kind, string Value, IElementHandle? Element = null);

    /// <summary>Invokes <paramref name="expression"/> with <paramref name="args"/> in the frame's main world and returns its text result.</summary>
    public async Task<string?> InvokeTextAsync(IFrame frame, string expression, object?[] args)
    {
        var reply = await SendAsync(frame, expression, "text", args).ConfigureAwait(false);
        return reply.Kind == "text" ? reply.Value : null;
    }

    /// <summary>Runs <paramref name="expression"/> in the frame's main world and returns its text result (or null).</summary>
    public async Task<string?> FrameTextAsync(IFrame frame, string expression, object? arg)
    {
        var reply = await SendAsync(frame, expression, "text", [arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        return reply.Kind == "text" ? reply.Value : null;
    }

    /// <summary>Runs <paramref name="expression"/> in <paramref name="element"/>'s main world and returns its text result.</summary>
    public async Task<string?> ElementTextAsync(IElementHandle element, string expression, object? arg)
    {
        var frame = await OwnerFrameAsync(element).ConfigureAwait(false);
        var reply = await SendAsync(frame, expression, "text", [element, arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        return reply.Kind == "text" ? reply.Value : null;
    }

    /// <summary>Runs <paramref name="expression"/> on <paramref name="handle"/>'s value in the main world and returns its text result.</summary>
    public async Task<string?> HandleTextAsync(WorldHandle handle, string expression, object? arg)
    {
        EnsureAlive(handle);
        var reply = await SendAsync(handle.Frame, expression, "text", [handle, arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        return reply.Kind == "text" ? reply.Value : null;
    }

    /// <summary>
    /// Evaluates <paramref name="expression"/> in the frame's main world, calls it when it is a function (with the optional
    /// argument), and returns a handle to the result.
    /// </summary>
    public async Task<IJSHandle> FrameHandleAsync(IFrame frame, string expression, object? arg)
    {
        var reply = await SendAsync(frame, expression, "handle", [arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        return AsHandle(reply, frame);
    }

    /// <summary>Runs <paramref name="expression"/> on <paramref name="element"/> in the main world and answers a handle to the result.</summary>
    public async Task<IJSHandle> ElementJsHandleAsync(IElementHandle element, string expression, object? arg)
    {
        var frame = await OwnerFrameAsync(element).ConfigureAwait(false);
        var reply = await SendAsync(frame, expression, "handle", [element, arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        return AsHandle(reply, frame);
    }

    /// <summary>Runs <paramref name="expression"/> on <paramref name="element"/> and answers the element it returned, if any.</summary>
    public async Task<IElementHandle?> ElementHandleAsync(IElementHandle element, string expression, object? arg)
    {
        var frame = await OwnerFrameAsync(element).ConfigureAwait(false);
        var reply = await SendAsync(frame, expression, "handle", [element, arg is null ? UndefinedArg.Value : arg])
            .ConfigureAwait(false);
        if (reply.Kind == "element")
        {
            return reply.Element;
        }

        if (reply.Kind == "handle")
        {
            WebSupport.DisposeQuietly(new WorldHandle(this, frame, reply.Value));
        }

        return null;
    }

    /// <summary>Runs <paramref name="expression"/> on <paramref name="handle"/>'s value and answers a handle to the result.</summary>
    public async Task<IJSHandle> HandleHandleAsync(WorldHandle handle, string expression, object? arg)
    {
        EnsureAlive(handle);
        var reply = await SendAsync(
                handle.Frame,
                expression,
                "handle",
                [handle, arg is null ? UndefinedArg.Value : arg]
            )
            .ConfigureAwait(false);
        return AsHandle(reply, handle.Frame);
    }

    private IJSHandle AsHandle(Reply reply, IFrame frame)
    {
        if (reply.Kind == "element" && reply.Element is not null)
        {
            return reply.Element;
        }

        if (reply.Kind == "handle")
        {
            return new WorldHandle(this, frame, reply.Value);
        }

        throw new PlaywrightException("Error\nthe evaluation returned no handle");
    }

    private static void EnsureAlive(WorldHandle handle)
    {
        if (handle.IsDisposed)
        {
            throw new PlaywrightException("Error: JSHandle is disposed!");
        }
    }

    private static async Task<IFrame> OwnerFrameAsync(IElementHandle element)
    {
        return await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false)
            ?? throw new PlaywrightException("Error: Element is not attached to the DOM");
    }

    /// <summary>Sends one request through the utility-world engine and reads the listener's reply. .NET-only.</summary>
    private async Task<Reply> SendAsync(IFrame frame, string expression, string mode, object?[] args)
    {
        var token = Guid.NewGuid().ToString("N");
        var generation = Generation(frame);
        try
        {
            var encoder = new WireEncoder(this, token);
            var wire = await encoder.EncodeAsync(args).ConfigureAwait(false);
            var status = await DispatchAsync(frame, token, expression, mode, wire, withBootstrap: false)
                .ConfigureAwait(false);
            if (status == "unready")
            {
                status = await DispatchAsync(frame, token, expression, mode, wire, withBootstrap: true)
                    .ConfigureAwait(false);
            }

            if (status != "ready")
            {
                throw new PlaywrightException(
                    "Error: the page's main world evaluation channel is unavailable in this frame (" + status + ")"
                );
            }

            return await ReadReplyAsync(frame, token, generation).ConfigureAwait(false);
        }
        finally
        {
            _ = CleanTokenAsync(frame, token);
        }
    }

    private async Task<string> DispatchAsync(
        IFrame frame,
        string token,
        string expression,
        string mode,
        string wire,
        bool withBootstrap
    )
    {
        var body = new Dictionary<string, object?>
        {
            ["op"] = "dispatch",
            ["prefix"] = _prefix,
            ["id"] = token,
            ["token"] = token,
            ["expression"] = expression,
            ["mode"] = mode,
            ["args"] = wire,
        };
        if (withBootstrap)
        {
            body["bootstrap"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Bootstrap(_prefix)));
        }

        var selector =
            DispatchSelectorEngine
            + "="
            + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body)));
        return await frame.Locator(selector).TextContentAsync().ConfigureAwait(false) ?? "error";
    }

    private async Task<Reply> ReadReplyAsync(IFrame frame, string token, long generation)
    {
        var html = frame.Locator("html");
        var replyAttr = Attr("-reply-" + token);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var delay = 2;
        string? raw;
        while (true)
        {
            if (frame.IsDetached || frame.Page.IsClosed)
            {
                throw new PlaywrightException("Target page, context or browser has been closed");
            }

            if (Generation(frame) != generation)
            {
                throw new PlaywrightException("Execution context was destroyed, most likely because of a navigation.");
            }

            raw = await html.GetAttributeAsync(replyAttr).ConfigureAwait(false);
            if (raw is not null)
            {
                break;
            }

            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(30))
            {
                throw new PlaywrightException("Timeout 30000ms exceeded");
            }

            await Task.Delay(delay).ConfigureAwait(false);
            delay = Math.Min(delay * 2, 50);
        }

        var at = raw.IndexOf('\n', StringComparison.Ordinal);
        var kind = at < 0 ? raw : raw[..at];
        var value = at < 0 ? "" : raw[(at + 1)..];
        if (kind == "error")
        {
            var split = value.IndexOf('\n', StringComparison.Ordinal);
            var name = split < 0 ? "Error" : value[..split];
            var message = split < 0 ? value : value[(split + 1)..];
            throw new PlaywrightException((name.Length == 0 ? "Error" : name) + ": " + message);
        }

        if (kind == "null")
        {
            return new Reply("null", "");
        }

        if (kind == "text" || kind == "handle")
        {
            return new Reply(kind, value);
        }

        if (kind == "element")
        {
            var matches = await frame
                .QuerySelectorAllAsync("css=[" + Attr("-ret-" + token) + "]")
                .ConfigureAwait(false);
            IElementHandle? element = null;
            foreach (var match in matches)
            {
                if (element is null)
                {
                    element = match;
                }
                else
                {
                    WebSupport.DisposeQuietly(match);
                }
            }

            if (element is null)
            {
                throw new PlaywrightException("Error: Element is not attached to the DOM");
            }

            return new Reply("element", "", element);
        }

        throw new PlaywrightException("Error: unknown page channel reply (" + kind + ")");
    }

    [SlopwatchSuppress("SW003", "Best-effort cleanup; a document that went away has no markers left")]
    private async Task CleanTokenAsync(IFrame frame, string token)
    {
        try
        {
            if (frame.IsDetached || frame.Page.IsClosed)
            {
                return;
            }

            var selector =
                DispatchSelectorEngine
                + "="
                + Convert.ToBase64String(
                    Encoding.UTF8.GetBytes(
                        JsonSerializer.Serialize(
                            new
                            {
                                op = "clean",
                                prefix = _prefix,
                                token,
                            }
                        )
                    )
                );
            await frame.Locator(selector).CountAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A document that went away has no markers left to clean.
        }
    }

    /// <summary>Removes a handle from the listener's registry without waiting. .NET-only.</summary>
    [SlopwatchSuppress("SW003", "Best-effort release; the page or its document may already be gone")]
    public async Task ReleaseAsync(WorldHandle handle)
    {
        var frame = handle.Frame;
        try
        {
            if (frame.IsDetached || frame.Page.IsClosed)
            {
                return;
            }

            await DispatchAsync(frame, Guid.NewGuid().ToString("N"), handle.Key, "release", "", withBootstrap: false)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The page or its document went away, and the registry with it.
        }
    }

    /// <summary>The selector that queries <paramref name="selector"/> in the target element's document from the utility world.</summary>
    public static string DocumentQuerySelector(string selector) =>
        DispatchSelectorEngine
        + "="
        + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { op = "query-all", selector })));

    private sealed class WireEncoder(MainWorldChannel channel, string token)
    {
        private readonly StringBuilder _wire = new();

        private readonly Dictionary<IElementHandle, int> _slots = new(ReferenceEqualityComparer.Instance);

        public async Task<string> EncodeAsync(object?[] args)
        {
            _wire.Append('[');
            for (var i = 0; i < args.Length; i++)
            {
                if (i > 0)
                {
                    _wire.Append(',');
                }

                await EncodeValueAsync(args[i]).ConfigureAwait(false);
            }

            _wire.Append(']');
            return _wire.ToString();
        }

        private async Task EncodeValueAsync(object? value)
        {
            switch (value)
            {
                case null:
                    _wire.Append("null");
                    return;
                case UndefinedArg:
                    _wire.Append("[\"u\"]");
                    return;
                case string text:
                    AppendString(text);
                    return;
                case bool boolean:
                    _wire.Append(boolean ? "true" : "false");
                    return;
                case double number:
                    AppendNumber(number);
                    return;
                case float number:
                    AppendNumber(number);
                    return;
                case decimal number:
                    _wire.Append(number.ToString(CultureInfo.InvariantCulture));
                    return;
                case sbyte or byte or short or ushort or int or uint or long or ulong:
                    _wire.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
                case IElementHandle element:
                    await EncodeElementAsync(element).ConfigureAwait(false);
                    return;
                case IJSHandle handle:
                    if (handle is WorldHandle world && ReferenceEquals(world.Channel, channel) && !world.IsDisposed)
                    {
                        _wire.Append("[\"h\",");
                        AppendString(world.Key);
                        _wire.Append(']');
                        return;
                    }

                    throw new PlaywrightException("JSHandles can be evaluated only in the context they were created!");
                case JsonElement json:
                    await EncodeJsonAsync(json).ConfigureAwait(false);
                    return;
                case JsonNode node:
                    await EncodeJsonAsync(JsonSerializer.SerializeToElement(node)).ConfigureAwait(false);
                    return;
                case byte[] bytes:
                    AppendString(Convert.ToBase64String(bytes));
                    return;
                case IDictionary dictionary:
                {
                    _wire.Append("[\"o\"");
                    foreach (DictionaryEntry entry in dictionary)
                    {
                        _wire.Append(',');
                        AppendString(Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? "");
                        _wire.Append(',');
                        await EncodeValueAsync(entry.Value).ConfigureAwait(false);
                    }

                    _wire.Append(']');
                    return;
                }
                case IEnumerable sequence:
                {
                    _wire.Append("[\"a\"");
                    foreach (var item in sequence)
                    {
                        _wire.Append(',');
                        await EncodeValueAsync(item).ConfigureAwait(false);
                    }

                    _wire.Append(']');
                    return;
                }
                default:
                    await EncodeObjectAsync(value).ConfigureAwait(false);
                    return;
            }
        }

        private async Task EncodeElementAsync(IElementHandle element)
        {
            if (!_slots.TryGetValue(element, out var slot))
            {
                slot = _slots.Count;
                _slots[element] = slot;
                var mark =
                    DispatchSelectorEngine
                    + "="
                    + Convert.ToBase64String(
                        Encoding.UTF8.GetBytes(
                            JsonSerializer.Serialize(
                                new
                                {
                                    op = "mark",
                                    prefix = channel._prefix,
                                    token,
                                    slot,
                                }
                            )
                        )
                    );
                var made = await element.QuerySelectorAsync(mark).ConfigureAwait(false);
                if (made is null)
                {
                    throw new PlaywrightException("Error: Element is not attached to the DOM");
                }

                await made.DisposeAsync().ConfigureAwait(false);
            }

            _wire.Append("[\"el\",");
            _wire.Append(slot.ToString(CultureInfo.InvariantCulture));
            _wire.Append(']');
        }

        private async Task EncodeJsonAsync(JsonElement json)
        {
            switch (json.ValueKind)
            {
                case JsonValueKind.Undefined:
                    _wire.Append("[\"u\"]");
                    return;
                case JsonValueKind.Null:
                    _wire.Append("null");
                    return;
                case JsonValueKind.True:
                    _wire.Append("true");
                    return;
                case JsonValueKind.False:
                    _wire.Append("false");
                    return;
                case JsonValueKind.String:
                    AppendString(json.GetString() ?? "");
                    return;
                case JsonValueKind.Number:
                    _wire.Append(json.GetRawText());
                    return;
                case JsonValueKind.Array:
                {
                    _wire.Append("[\"a\"");
                    foreach (var item in json.EnumerateArray())
                    {
                        _wire.Append(',');
                        await EncodeJsonAsync(item).ConfigureAwait(false);
                    }

                    _wire.Append(']');
                    return;
                }
                case JsonValueKind.Object:
                {
                    _wire.Append("[\"o\"");
                    foreach (var property in json.EnumerateObject())
                    {
                        _wire.Append(',');
                        AppendString(property.Name);
                        _wire.Append(',');
                        await EncodeJsonAsync(property.Value).ConfigureAwait(false);
                    }

                    _wire.Append(']');
                    return;
                }
                default:
                    _wire.Append("null");
                    return;
            }
        }

        private async Task EncodeObjectAsync(object value)
        {
            var type = value.GetType();
            if (IsJsonScalar(type))
            {
                await EncodeJsonAsync(JsonSerializer.SerializeToElement(value)).ConfigureAwait(false);
                return;
            }

            _wire.Append("[\"o\"");
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length != 0)
                {
                    continue;
                }

                _wire.Append(',');
                AppendString(property.Name);
                _wire.Append(',');
                await EncodeValueAsync(property.GetValue(value)).ConfigureAwait(false);
            }

            _wire.Append(']');
        }

        private void AppendNumber(double number)
        {
            if (double.IsNaN(number))
            {
                _wire.Append("[\"f\",\"NaN\"]");
            }
            else if (double.IsPositiveInfinity(number))
            {
                _wire.Append("[\"f\",\"Infinity\"]");
            }
            else if (double.IsNegativeInfinity(number))
            {
                _wire.Append("[\"f\",\"-Infinity\"]");
            }
            else if (number == 0 && double.IsNegative(number))
            {
                _wire.Append("-0");
            }
            else
            {
                _wire.Append(number.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static bool IsJsonScalar(Type type)
        {
            var underlying = Nullable.GetUnderlyingType(type) ?? type;
            return underlying.IsEnum
                || underlying == typeof(decimal)
                || underlying == typeof(DateTime)
                || underlying == typeof(DateTimeOffset)
                || underlying == typeof(Guid)
                || underlying == typeof(TimeSpan)
                || underlying == typeof(Uri);
        }

        private void AppendString(string text)
        {
            _wire.Append('"');
            foreach (var c in text)
            {
                switch (c)
                {
                    case '"':
                        _wire.Append("\\\"");
                        break;
                    case '\\':
                        _wire.Append("\\\\");
                        break;
                    case '\b':
                        _wire.Append("\\b");
                        break;
                    case '\f':
                        _wire.Append("\\f");
                        break;
                    case '\n':
                        _wire.Append("\\n");
                        break;
                    case '\r':
                        _wire.Append("\\r");
                        break;
                    case '\t':
                        _wire.Append("\\t");
                        break;
                    default:
                        if (c < 0x20 || c >= 0x7f)
                        {
                            _wire.Append("\\u");
                            _wire.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            _wire.Append(c);
                        }

                        break;
                }
            }

            _wire.Append('"');
        }
    }
}
