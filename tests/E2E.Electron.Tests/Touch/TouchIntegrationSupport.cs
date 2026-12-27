// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using E2E.Internal;
using AppWindows = E2E.Electron.Windows;
using WindowReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Touch;

/// <summary>A touch event one of the pages recorded. Upstream's <c>TouchRecord</c> in <c>integration/touch.test.ts</c>.</summary>
internal sealed record TouchRecord(string Type, double X, double Y, double At, bool Shift);

/// <summary>What a page reads of the device. Upstream's inline <c>device()</c> in <c>integration/touch.test.ts</c>.</summary>
internal sealed record TouchDevice(int Points, bool Events, bool Coarse, bool NoHover);

/// <summary>What the first script reads of the device. Upstream's <c>window.first</c>.</summary>
internal sealed record TouchFirst(int Points, bool Events);

/// <summary>A border box read from the page. Upstream's inline page read in <c>integration/touch.test.ts</c>.</summary>
internal sealed record TouchRect(double Left, double Top, double Right, double Bottom);

/// <summary>A content box read from the page. Upstream's inline page read in <c>integration/touch.test.ts</c>.</summary>
internal sealed record TouchBox(double X, double Y, double Width, double Height);

/// <summary>
/// The pages, apps, and helpers of upstream's <c>packages/electron/tests/integration/touch.test.ts</c>. .NET-only holder: C# has no
/// free functions, and a JS function passed to <c>evaluate</c> is passed as its source text.
/// </summary>
internal static class TouchIntegration
{
    /// <summary>What the first script reads of the device, every event as <c>type:pointerType:id</c>, and each touch event's first changed touch with its time and modifiers. Upstream's <c>RECORD</c>.</summary>
    public const string Record = """
        globalThis.first = { points: navigator.maxTouchPoints, events: 'ontouchstart' in window };
        globalThis.log = [];
        globalThis.touches = [];
        for (const type of ['touchstart', 'touchmove', 'touchend', 'touchcancel', 'pointerdown', 'click', 'dblclick', 'contextmenu']) {
          document.addEventListener(type, (event) => {
            log.push(type + ':' + (event.pointerType ?? '') + ':' + (event.target.closest?.('[id]')?.id ?? ''));
            const touch = event.changedTouches?.[0];
            if (touch !== undefined) touches.push({ type, x: touch.clientX, y: touch.clientY, at: performance.now(), shift: event.shiftKey });
          }, { capture: true, passive: true });
        }
        """;

    public static readonly string Page = $$"""
        <title>Touch</title>
        <style>body { margin: 0 } #list { height: 150px; overflow: auto } #card, #zone { display: inline-block; width: 120px; height: 60px }</style>
        <button id="tap">Tap</button>
        <label id="agree"><input type="checkbox" id="box"> Agree</label>
        <div id="list" role="list" aria-label="Items"><div style="height: 2000px">Rows</div></div>
        <div id="card" role="button" aria-label="Card">Card</div><div id="zone" role="region" aria-label="Zone">Zone</div>
        <script>{{Record}}</script>
        """;

    /// <summary>A checkbox a label draws, below the part of a list in view. Upstream's <c>FAR_DROP_PAGE</c>.</summary>
    public static readonly string FarDropPage = $$"""
        <title>Far drop</title>
        <style>body { margin: 0 } #card { width: 120px; height: 60px } #list { position: relative; height: 100px; overflow: auto }
          input { position: absolute; width: 0; height: 0; margin: 0; opacity: 0 } label { display: block; height: 40px }</style>
        <div id="card" role="button" aria-label="Card">Card</div>
        <div id="list"><div style="height: 400px"></div><input id="far" type="checkbox"><label for="far">Far</label></div>
        <script>{{Record}}</script>
        """;

    /// <summary>A list whose centre is clear, and a bar over its lower part, where a swipe down puts the finger first. Upstream's <c>COVERED_PAGE</c>.</summary>
    public static readonly string CoveredPage = $$"""
        <title>Covered</title>
        <style>body { margin: 0 } #wrap { position: relative } #feed { height: 150px; overflow: auto } #bar { position: absolute; bottom: 0; width: 100%; height: 50px }</style>
        <div id="wrap"><div id="feed" role="list" aria-label="Feed"><div style="height: 2000px">Rows</div></div><div id="bar">Bar</div></div>
        <script>
          globalThis.log = [];
          document.addEventListener('touchstart', () => log.push('touchstart'), { capture: true, passive: true });
        </script>
        """;

    /// <summary>Two buttons that change places while Shift is down. Upstream's <c>SHIFT_PAGE</c>.</summary>
    public static readonly string ShiftPage = $$"""
        <title>Shift</title>
        <style>body { margin: 0; display: flex } body.shift #tap { order: -1 } button { width: 120px; height: 60px }</style>
        <button id="other">Other</button><button id="tap">Tap</button>
        <script>{{Record}}
          addEventListener('keydown', (event) => event.key === 'Shift' && document.body.classList.add('shift'));
          addEventListener('keyup', (event) => event.key === 'Shift' && document.body.classList.remove('shift'));
        </script>
        """;

    /// <summary>Closes its window as soon as a finger touches it, or Shift goes down. Upstream's <c>CLOSING_PAGE</c>.</summary>
    public static readonly string ClosingPage = """
        <title>Closing</title>
        <style>body { margin: 0 } #list { height: 150px; overflow: auto } #drop { width: 120px; height: 60px }</style>
        <button id="close">Close</button>
        <div id="list" role="list" aria-label="Items"><div style="height: 2000px">Rows</div></div>
        <div id="drop" role="region" aria-label="Drop">Drop</div>
        <script>
          document.addEventListener('touchstart', () => window.close(), { passive: true });
          addEventListener('keydown', (event) => event.key === 'Shift' && window.close());
        </script>
        """;

    /// <summary>A box that closes its window on its change, and one that refuses its tap as it closes the window. Upstream's <c>CHECKING_PAGE</c>.</summary>
    public static readonly string CheckingPage = """
        <title>Checking</title>
        <style>body { margin: 0 } input { display: block; width: 40px; height: 40px; margin: 0 }</style>
        <input type="checkbox" aria-label="CloseOnChange" onchange="window.close()">
        <input type="checkbox" aria-label="RefuseAndClose" onclick="event.preventDefault(); window.close()">
        """;

    /// <summary>A drop zone a banner covers. Upstream's <c>COVERED_DROP_PAGE</c>.</summary>
    public static readonly string CoveredDropPage = $$"""
        <title>Covered drop</title>
        <style>body { margin: 0 } #card, #zone { width: 120px; height: 60px } #banner { position: fixed; top: 60px; left: 0; width: 100%; height: 80px }</style>
        <div id="card" role="button" aria-label="Card">Card</div><div id="zone" role="region" aria-label="Zone" style="margin-top: 20px">Zone</div><div id="banner">Banner</div>
        <script>{{Record}}</script>
        """;

    /// <summary>A 300px list in a wrapper that clips it to 100px, below the top of the window. Upstream's <c>CLIPPED_PAGE</c>.</summary>
    public static readonly string ClippedPage = $$"""
        <title>Clipped</title>
        <style>body { margin: 0 } #wrap { margin-top: 100px; height: 100px; overflow: clip } #feed { height: 300px; overflow: auto }</style>
        <div id="wrap"><div id="feed" role="list" aria-label="Feed"><div style="height: 3000px">Rows</div></div></div>
        <script>{{Record}}</script>
        """;

    /// <summary>A button that opens a file chooser. Upstream's <c>CHOOSER_PAGE</c>.</summary>
    public static readonly string ChooserPage = $$"""
        <title>Chooser</title>
        <input id="picker" type="file" style="display: none" onchange="document.title = this.files[0].name">
        <button id="pick" onclick="document.getElementById('picker').click()">Pick</button>
        <script>{{Record}}</script>
        """;

    /// <summary>Asks the app to quit as soon as a finger touches it. Upstream's <c>QUITTING_PAGE</c>.</summary>
    public static readonly string QuittingPage = """
        <title>Quitting</title>
        <style>body { margin: 0 } #quit { width: 200px; height: 100px }</style>
        <button id="quit">Quit</button>
        <script>
          document.addEventListener('touchstart', () => {
            document.title = 'Quit';
            const end = Date.now() + 1000;
            while (Date.now() < end);
          }, { passive: true });
        </script>
        """;

    /// <summary>A list wholly in the window whose lower part a fixed footer covers. Upstream's <c>FOOTER_PAGE</c>.</summary>
    public static readonly string FooterPage = """
        <title>Footer</title>
        <style>body { margin: 0 } #feed { margin-top: 230px; height: 150px; overflow: auto } #footer { position: fixed; bottom: 0; width: 100%; height: 100px }</style>
        <div id="feed" role="list" aria-label="Feed"><div style="height: 2000px">Rows</div></div><div style="height: 1000px"></div><div id="footer">Footer</div>
        """;

    /// <summary>An app whose one hidden window shows <paramref name="page"/>. Upstream's <c>mainOf</c> without the require line <c>LaunchApp.AppWith</c> adds.</summary>
    public static string MainOf(string page) =>
        $$"""
            app.on('window-all-closed', () => undefined);
            app.whenReady().then(() => new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true, autoHideMenuBar: true }).loadURL({{WindowReading.DataUrl(
                page
            )}}));
            """;

    /// <summary>The page is on 127.0.0.1 and its frame on localhost: another site, which Chromium puts in another renderer. Upstream's <c>FRAMED_MAIN</c>.</summary>
    public const string FramedMain = """
        const http = require('node:http');
        app.on('window-all-closed', () => undefined);
        const serve = (html) => http.createServer((_request, response) => { response.writeHead(200, { 'Content-Type': 'text/html' }); response.end(html); });
        const inner = serve('<script>parent.postMessage(navigator.maxTouchPoints, "*")</script>');
        inner.listen(0, '127.0.0.1', () => {
          const outer = serve('<title>Framed</title><script>addEventListener("message", (event) => { globalThis.framePoints = event.data })</script><iframe src="http://localhost:' + inner.address().port + '/"></iframe>');
          outer.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('http://127.0.0.1:' + outer.address().port + '/')));
        });
        """;

    /// <summary>Pages an app serves on 127.0.0.1, one shown per launch. Upstream's <c>SERVED</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> Served = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["/go"] = """
            <title>Go</title><style>body { margin: 0 }</style>
            <button id="go" style="position: fixed; left: 0; top: 0; width: 120px; height: 60px; border: 4px solid">Go</button>
            <script>
              globalThis.points = [];
              document.addEventListener('touchstart', (event) => points.push([event.touches[0].clientX, event.touches[0].clientY]), { capture: true, passive: true });
            </script>
            """,
        ["/sliding"] = """
            <title>Sliding</title><style>body { margin: 0 }
              #strip { position: fixed; left: 0; top: 0; width: 100%; height: 60px }
              #panel { position: fixed; left: 0; top: 0; width: 20px; height: 60px; z-index: 1; transition: transform 450ms linear }
              #panel.open { transform: translateX(450px) }
            </style>
            <div id="strip" role="button" aria-label="Strip">Strip</div><button id="panel" aria-label="Toggle"></button>
            <script>
              globalThis.taps = [];
              for (const type of ['touchstart', 'click']) document.addEventListener(type, (event) => taps.push(type + ':' + event.target.id), { capture: true, passive: true });
            </script>
            """,
        ["/pane-past-centre"] = """
            <title>Pane past centre</title><style>body { margin: 0 }</style><div role="list" style="height: calc(50vh + 40px); overflow: auto"><div style="height: 4000px">Rows</div></div><div style="height: 3000px"></div>
            """,
        ["/lift"] = """
            <title>Lift</title><style>body { margin: 0 }</style>
            <div role="button" aria-label="Card" style="position: fixed; left: 20px; top: 20px; width: 80px; height: 40px">Card</div>
            <div role="region" aria-label="Drop" style="position: fixed; left: 220px; top: 20px; width: 80px; height: 40px">Drop</div>
            <script>
              globalThis.lifts = 0;
              document.addEventListener('touchend', () => { lifts += 1; }, { passive: true });
            </script>
            """,
        ["/lift-alert"] = """
            <title>Lift alert</title><style>body { margin: 0 }</style>
            <div role="button" aria-label="Card" style="position: fixed; left: 20px; top: 20px; width: 80px; height: 40px">Card</div>
            <div role="region" aria-label="Drop" style="position: fixed; left: 220px; top: 20px; width: 80px; height: 40px">Drop</div>
            <script>
              document.addEventListener('touchstart', () => undefined, { passive: false });
              document.addEventListener('touchend', (event) => {
                event.preventDefault();
                setTimeout(() => alert('lifted'), 0);
              }, { passive: false });
            </script>
            """,
        ["/nav"] = "<title>Nav</title><a href=\"/next\">Next</a>",
        ["/disabled-on-scroll"] = """
            <title>Disabled on scroll</title><style>body { margin: 0; height: 3000px }</style>
            <button id="go" style="position: absolute; left: 0; top: 2000px; width: 120px; height: 60px">Go</button>
            <div id="aria-go" role="button" aria-label="AriaGo" style="position: absolute; left: 0; top: 2100px; width: 120px; height: 60px">AriaGo</div>
            <script>
              globalThis.taps = [];
              addEventListener('scroll', () => {
                document.getElementById('go').disabled = true;
                document.getElementById('aria-go').setAttribute('aria-disabled', 'true');
              }, { once: true });
              for (const type of ['touchstart', 'click']) document.addEventListener(type, (event) => taps.push(type + ':' + event.target.id), { capture: true, passive: true });
            </script>
            """,
        ["/next"] = "<title>Next</title><h1>Next</h1>",
        ["/label-disabled-on-scroll"] = """
            <title>Label disabled on scroll</title><style>body { margin: 0; height: 3000px }</style>
            <input id="box" type="checkbox"><label id="lbl" for="box" style="position: absolute; left: 0; top: 2000px; width: 120px; height: 60px">Agree</label>
            <script>
              globalThis.taps = [];
              addEventListener('scroll', () => document.getElementById('box').setAttribute('aria-disabled', 'true'), { once: true });
              document.addEventListener('touchstart', (event) => taps.push('touchstart:' + event.target.id), { capture: true, passive: true });
            </script>
            """,
        ["/label-enabled-after-scroll"] = """
            <title>Label enabled after scroll</title><style>body { margin: 0; height: 3000px }
              input { position: absolute; left: 0; top: 0; width: 0; height: 0; margin: 0; opacity: 0 }</style>
            <input id="box" type="checkbox"><label for="box" style="position: absolute; left: 0; top: 2000px; width: 120px; height: 60px">Agree</label>
            <script>
              globalThis.taps = [];
              addEventListener('scroll', () => {
                const box = document.getElementById('box');
                box.disabled = true;
                setTimeout(() => { box.disabled = false; }, 300);
              }, { once: true });
              document.addEventListener('touchstart', () => taps.push('touchstart:' + (document.getElementById('box').disabled ? 'disabled' : 'enabled')), { capture: true, passive: true });
            </script>
            """,
        ["/flickering-drop"] = """
            <title>Flickering drop</title><style>body { margin: 0 }</style>
            <div role="button" aria-label="Card" style="position: fixed; left: 20px; top: 20px; width: 80px; height: 40px">Card</div>
            <div id="drop" role="region" aria-label="Drop" style="position: fixed; left: 220px; top: 20px; width: 80px; height: 40px">Drop</div>
            <div id="toast" style="position: fixed; left: 200px; top: 0; width: 120px; height: 80px"></div>
            <script>
              globalThis.taps = [];
              setTimeout(() => {
                document.getElementById('toast')?.remove();
                globalThis.taps.push('cleared');
              }, 250);
              document.addEventListener('touchend', (event) => {
                const touch = event.changedTouches[0];
                taps.push('touchend:' + document.elementFromPoint(touch.clientX, touch.clientY)?.id);
              }, { capture: true, passive: true });
            </script>
            """,
        ["/clipped-drop"] = """
            <title>Clipped drop</title><style>body { margin: 0 }</style>
            <div id="card" role="button" aria-label="Card" style="width: 120px; height: 60px">Card</div>
            <div style="height: 100px; overflow: auto"><div style="height: 60px"></div><div id="drop" role="region" aria-label="Drop" style="height: 130px">Drop</div></div>
            <script>
              globalThis.points = [];
              document.addEventListener('touchmove', (event) => points.push([event.touches[0].clientX, event.touches[0].clientY]), { capture: true, passive: true });
            </script>
            """,
        ["/drag-source-moves"] = """
            <title>Drag source moves</title><style>body { margin: 0 }
              #card { position: fixed; left: 0; top: 20px; width: 180px; height: 40px }
              #card.moving { animation: shift 1s linear infinite alternate }
              @keyframes shift { from { transform: translateX(0) } to { transform: translateX(75px) } }
            </style>
            <button id="card">Card</button>
            <div role="region" aria-label="Drop" style="position: fixed; left: 320px; top: 20px; width: 80px; height: 40px">Drop</div>
            <div id="cover" style="position: fixed; left: 300px; top: 0; width: 120px; height: 80px"></div>
            <script>
              globalThis.taps = [];
              document.addEventListener('touchstart', (event) => taps.push('touchstart:' + event.target.id), { capture: true, passive: true });
              setTimeout(() => document.getElementById('card').classList.add('moving'), 300);
              setTimeout(() => document.getElementById('cover').remove(), 700);
            </script>
            """,
        ["/contents"] = """
            <title>Contents</title><style>body { margin: 0 }
              #inner { display: inline-block; width: 120px; height: 60px; animation: slide 3s linear infinite alternate }
              @keyframes slide { from { transform: translateX(0) } to { transform: translateX(200px) } }
            </style>
            <div id="sliding" style="display: contents"><span id="inner">Inner</span></div>
            <div id="wrap" style="display: contents"><div id="feed" style="height: 150px; overflow: auto"><div style="height: 2000px">Rows</div></div></div>
            <script>
              globalThis.taps = [];
              document.addEventListener('touchstart', (event) => taps.push('touchstart:' + event.target.id), { capture: true, passive: true });
            </script>
            """,
        ["/swipe-button"] = """
            <title>Swipe button</title><style>body { margin: 0 }</style>
            <button id="go" style="width: 200px; height: 200px">Go</button>
            <script>
              globalThis.taps = [];
              for (const type of ['touchstart', 'click']) document.addEventListener(type, (event) => taps.push(type + ':' + event.target.id), { capture: true, passive: true });
            </script>
            """,
        ["/drag-source-disabled"] = """
            <title>Drag source disabled</title><style>body { margin: 0 }</style>
            <button id="card" style="position: fixed; left: 20px; top: 20px; width: 80px; height: 40px">Card</button>
            <div role="region" aria-label="Drop" style="position: fixed; left: 220px; top: 20px; width: 80px; height: 40px">Drop</div>
            <div id="cover" style="position: fixed; left: 200px; top: 0; width: 120px; height: 80px"></div>
            <script>
              globalThis.taps = [];
              document.addEventListener('touchstart', (event) => taps.push('touchstart:' + event.target.id), { capture: true, passive: true });
              setTimeout(() => { document.getElementById('card').disabled = true; }, 200);
              setTimeout(() => { document.getElementById('cover').remove(); }, 600);
            </script>
            """,
        ["/draggable"] = """
            <title>Draggable</title><style>body { margin: 0 }</style>
            <div draggable="true" role="button" aria-label="Card" style="width: 80px; height: 40px">Card</div>
            <div role="region" aria-label="Drop" style="width: 80px; height: 40px; margin-top: 40px">Drop</div>
            <script>
              globalThis.seen = [];
              document.querySelector('[role=region]').addEventListener('dragover', (event) => event.preventDefault());
              for (const type of ['dragstart', 'drop', 'touchstart', 'touchend']) document.addEventListener(type, () => seen.push(type), true);
            </script>
            """,
        ["/held-keys"] = """
            <title>Held keys</title><style>body { margin: 0 }</style>
            <button id="go" style="width: 200px; height: 100px">Go</button>
            <script>
              globalThis.seen = [];
              for (const type of ['keydown', 'keyup', 'touchstart', 'touchend', 'pointerdown', 'click']) {
                document.addEventListener(type, (event) => {
                  seen.push(type + (type.startsWith('key') ? ':' + event.key : '') + (event.shiftKey ? '+shift' : '') + (event.altKey ? '+alt' : ''));
                }, true);
              }
            </script>
            """,
        ["/replaced"] = """
            <title>Replaced</title><style>body { margin: 0 } button { width: 200px; height: 100px }</style>
            <button id="go" disabled>Go</button>
            <script>
              globalThis.seen = [];
              document.addEventListener('touchstart', (event) => seen.push('touchstart' + (event.shiftKey ? '+shift' : '')), true);
            </script>
            """,
        ["/sliding-label"] = """
            <title>Sliding label</title><style>body { margin: 0 }
              input { position: absolute; width: 0; height: 0; margin: 0; opacity: 0 }
              label { display: block; width: 170px; height: 60px; animation: slide 3s linear infinite alternate }
              @keyframes slide { from { transform: translateX(0) } to { transform: translateX(200px) } }
            </style>
            <input id="agree" type="checkbox"><label for="agree">Agree</label>
            <script>
              globalThis.seen = [];
              document.addEventListener('touchstart', (event) => seen.push(event.target.tagName), { capture: true, passive: true });
            </script>
            """,
        ["/paragraph"] =
            "<title>Paragraph</title><p style=\"font-size: 20px\">The quick brown fox jumps over the lazy dog.</p>",
        ["/framed"] = """
            <title>Framed</title><style>body { margin: 0 } iframe { display: block; border: 0; width: 300px; height: 200px }</style>
            <script>
              globalThis.frame = [];
              addEventListener('message', (event) => frame.push(event.data));
              document.write('<iframe src="http://localhost:' + location.port + '/inner"></iframe>');
            </script>
            """,
        ["/inner"] = """
            <style>body { margin: 0 } #tap { display: block; width: 120px; height: 40px } #list { height: 150px; overflow: auto }</style>
            <button id="tap">Tap</button><div id="list"><div style="height: 2000px">Rows</div></div>
            <script>
              for (const type of ['touchstart', 'touchend', 'click']) {
                document.addEventListener(type, (event) => parent.postMessage(type + ':' + event.target.closest('[id]')?.id, '*'), { capture: true, passive: true });
              }
              document.getElementById('list').addEventListener('scroll', () => parent.postMessage('scrolled', '*'), { once: true });
              document.addEventListener('mousemove', () => parent.postMessage('ready', '*'), { once: true });
            </script>
            """,
    };

    /// <summary>The app the public-API tests launch, serving <see cref="Served"/> on 127.0.0.1. Upstream's <c>SERVING_MAIN</c> without the require line the helper adds.</summary>
    public static readonly string ServingMain = $$"""
        const http = require('node:http');
        const pages = {{JsonSerializer.Serialize(Served)}};
        app.on('window-all-closed', () => undefined);
        const server = http.createServer((request, response) => {
          const page = pages[new URL(request.url, 'http://127.0.0.1').pathname];
          response.writeHead(page === undefined ? 404 : 200, { 'Content-Type': 'text/html' });
          response.end(page ?? '');
        });
        server.listen(0, '127.0.0.1', () => app.whenReady().then(() => new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true }).loadURL('http://127.0.0.1:' + server.address().port + process.env.E2E_PAGE)));
        """;

    /// <summary>The window root's ref, which a screen swipe acts on. Upstream's <c>{ id: ROOT_ID, revision: '0' }</c>.</summary>
    public static NodeRef Root => new(AppWindows.RootId, "");

    public static OperationContext Call(string? screen = null, int timeoutMs = 10_000) =>
        new(OperationOrigin.Test)
        {
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
            Screen = screen,
        };

    public static LocatorExpression Role(string role, string? name = null) =>
        LocatorExpression.ForRole(role, name, new RoleOptions());

    public static async Task<TouchRunning> LaunchAsync(LaunchApp apps, bool touchscreen, string? main = null)
    {
        var options = new ElectronOptions { Touchscreen = touchscreen };
        var launched = apps.AppWith(main ?? MainOf(Page), options: options);
        await launched.LaunchAsync();
        var resolved = ElectronOptionsResolver.Resolve(options);
        var surface = new ElectronSurface(resolved, launched.App, launched.Windows, launched.Dialogs, new DevTools())
        {
            AttemptForTest = new EngineAttemptContext
            {
                AttemptId = "attempt",
                ArtifactsDir = Path.Combine(launched.Directory, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in these tests"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            },
        };
        var running = new TouchRunning(surface, launched);
        await running.ScreensAsync(1).ConfigureAwait(false);
        running.First = await running.WindowIdAsync(1, 0).ConfigureAwait(false);
        return running;
    }

    /// <summary>Upstream's <c>.then(() =&gt; undefined, (cause) =&gt; cause)</c> with the matched error code.</summary>
    public static async Task<E2EException> RejectsAsync(
        Func<Task> call,
        string? code = null,
        string? message = null,
        string? innerCode = null
    )
    {
        var failure = await LaunchTestHelpers.FailureOfAsync(call).ConfigureAwait(false);
        var error = Assert.IsAssignableFrom<E2EException>(failure);
        if (code is not null)
        {
            Assert.Equal(code, error.Code);
        }

        if (message is not null)
        {
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }

        if (innerCode is not null)
        {
            Assert.Equal(innerCode, Assert.IsAssignableFrom<E2EException>(error.InnerException).Code);
        }

        return error;
    }

    /// <summary>Upstream's <c>expect.poll(read)</c> with a predicate instead of equality.</summary>
    public static async Task<T> PollAsync<T>(
        Func<Task<T>> read,
        Func<T, bool> match,
        TimeSpan? timeout = null,
        string? because = null
    )
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        T last = default!;
        while (true)
        {
            last = await read().ConfigureAwait(false);
            if (match(last) || DateTime.UtcNow >= until)
            {
                break;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        Assert.True(match(last), because ?? $"polled value was {last}");
        return last;
    }

    /// <summary>Upstream's <c>expect.poll(read).toEqual(expected)</c> for strings.</summary>
    public static Task<string[]> PollStringsAsync(
        Func<Task<string[]>> read,
        IReadOnlyList<string> expected,
        TimeSpan? timeout = null
    ) => PollAsync(read, got => got.SequenceEqual(expected), timeout);

    public static T NotNull<T>(T? value)
        where T : class => value ?? throw new InvalidOperationException("expected a value");
}

/// <summary>A launched app and its surface, with the helpers upstream's <c>launch()</c> returns. .NET-only adapter.</summary>
internal sealed class TouchRunning
{
    public TouchRunning(ElectronSurface surface, LaunchApp.Launched launched)
    {
        Surface = surface;
        Launched = launched;
    }

    public ElectronSurface Surface { get; }

    public LaunchApp.Launched Launched { get; }

    /// <summary>The first window's screen id, which <c>heard</c> and <c>touches</c> read and the app can open more windows beside.</summary>
    public string First { get; set; } = "";

    public OperationContext Call(string? screen = null, int timeoutMs = 10_000) =>
        TouchIntegration.Call(screen, timeoutMs);

    /// <summary>The open windows once there are <paramref name="count"/> of them.</summary>
    public async Task<IReadOnlyList<EngineScreen>> ScreensAsync(int count)
    {
        await TouchIntegration
            .PollAsync(
                async () => (await Surface.ScreensAsync(Call()).ConfigureAwait(false)).Count,
                got => got == count,
                TimeSpan.FromSeconds(10)
            )
            .ConfigureAwait(false);
        return await Surface.ScreensAsync(Call()).ConfigureAwait(false);
    }

    /// <summary>The id of the window at <paramref name="index"/> once there are <paramref name="count"/> windows.</summary>
    public async Task<string> WindowIdAsync(int count, int index) =>
        (await ScreensAsync(count).ConfigureAwait(false))[index].Id;

    /// <summary>What the engine adds to the screen <paramref name="screen"/> names.</summary>
    public ElectronScreenMembers Members(string screen) =>
        ElectronScreenMembers.Create(
            Surface,
            TestSteps.Screen(),
            new TestSteps(TimeSpan.FromSeconds(5), screenId: screen)
        );

    public async Task<NodeRef> FindAsync(
        string role,
        string? name = null,
        string? screen = null,
        int timeoutMs = 10_000
    )
    {
        var nodes = await Surface
            .LocateAsync(TouchIntegration.Role(role, name), Call(screen, timeoutMs))
            .ConfigureAwait(false);
        return nodes.Count > 0 ? nodes[0].Ref : throw new InvalidOperationException($"no {role} in the window");
    }

    /// <summary>What the first window's page heard, without the moves.</summary>
    public async Task<string[]> HeardAsync()
    {
        var entries = await EvaluateAsync<string[]>("() => window.log").ConfigureAwait(false);
        return [.. entries.Where(entry => !entry.StartsWith("touchmove", StringComparison.Ordinal))];
    }

    /// <summary>The touch events the first window's page heard, with the point and time of each.</summary>
    public Task<TouchRecord[]> TouchesAsync() => EvaluateAsync<TouchRecord[]>("() => window.touches");

    /// <summary>Evaluates <paramref name="function"/> in the first window's page.</summary>
    public async Task<T> EvaluateAsync<T>(string function, object? arg = null)
    {
        var result = await Members(First).EvaluateAsync(function, arg).ConfigureAwait(false);
        return WindowReading.Json<T>(result)!;
    }

    /// <summary>Evaluates <paramref name="function"/> in the window <paramref name="screen"/> names.</summary>
    public async Task<T> EvaluateOnAsync<T>(string screen, string function, object? arg = null)
    {
        var result = await Members(screen).EvaluateAsync(function, arg).ConfigureAwait(false);
        return WindowReading.Json<T>(result)!;
    }

    /// <summary>The app's main process, through the app members the engine adds.</summary>
    public Task<object?> MainEvaluateAsync(string function, object? arg = null, int timeoutMs = 10_000) =>
        Surface.EvaluateAsync(function, arg, Call(OperationContext.FirstScreen, timeoutMs));

    public Task PerformAsync(NodeRef node, LocatorAction action, string? screen = null, int timeoutMs = 10_000) =>
        Surface.PerformAsync(node, action, Call(screen, timeoutMs));

    public Task PerformAtAsync(Point point, PointerAction action, string? screen = null, int timeoutMs = 10_000) =>
        Surface.PerformAtAsync(point, action, Call(screen, timeoutMs));

    public Task PerformSwipeWindowAsync(
        ScrollDirection direction,
        double distance,
        int durationMs,
        string? screen = null,
        int timeoutMs = 10_000
    ) =>
        Surface.PerformAsync(
            TouchIntegration.Root,
            new LocatorAction.Swipe(direction, distance, TimeSpan.FromMilliseconds(durationMs)),
            Call(screen, timeoutMs)
        );

    public Task ScreenshotFullPageAsync(string? screen = null) =>
        Surface.ScreenshotAsync(Call(screen), new EngineScreenshotOptions(FullPage: true));
}
