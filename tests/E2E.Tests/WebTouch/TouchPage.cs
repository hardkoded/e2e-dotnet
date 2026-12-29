// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;

namespace E2E.Tests.WebTouch;

/// <summary>
/// The pages and sessions of upstream <c>packages/web/tests/integration/touch.test.ts</c>: its <c>LISTEN</c> page,
/// <c>ROUTES</c>, TinySite server with the slow and cross-origin routes, and the session helpers the ported tests share.
/// </summary>
internal static class TouchPage
{
    /// <summary>The touch listeners every test route carries (upstream's <c>LISTEN</c>).</summary>
    public const string Listen = """
        <script>
          window.events = [];
          window.touchPoints = [];
          window.touchTimes = [];
          window.clickDetails = [];
          window.mousePoints = [];
          window.strokes = [];
          // Chromium throttles the touchmoves it sends a page during a scroll, so the lift is where the finger ended.
          document.addEventListener('touchstart', (event) => {
            window.strokes.push([event.changedTouches[0].clientY, event.changedTouches[0].clientY]);
          }, { capture: true, passive: true });
          document.addEventListener('touchend', (event) => {
            window.strokes.at(-1)[1] = event.changedTouches[0].clientY;
          }, { capture: true, passive: true });
          document.addEventListener('mousemove', (event) => {
            window.mousePoints.push([Math.round(event.clientX), Math.round(event.clientY)]);
          });
          for (const type of ['touchstart', 'touchmove', 'touchend', 'touchcancel', 'click', 'dblclick']) {
            document.addEventListener(type, (event) => {
              window.events.push(event.shiftKey ? type + '+shift' : type);
              if (type === 'click') window.clickDetails.push(event.detail);
              if (type === 'touchstart' && event.touches[0]) {
                window.touchPoints.push([Math.round(event.touches[0].clientX), Math.round(event.touches[0].clientY)]);
              }
              if (type === 'touchstart' || type === 'touchend') window.touchTimes.push([type, performance.now()]);
            });
          }
        </script>
        """;
    public const string ListTop = """document.querySelector('[role="list"]').scrollTop""";

    public const string FrameListTop =
        """document.querySelector("iframe").contentDocument.querySelector('[role="list"]').scrollTop""";

    private const string WrappedContent =
        """<div role="list" style="height:150px;overflow:auto"><div style="height:2000px">Rows</div></div><div role="button" aria-label="Card" style="width:80px;height:40px">Card</div><div role="region" aria-label="Drop" style="width:80px;height:40px;margin-left:150px">Drop</div>""";

    private static string Wrapped(string open, string close) =>
        "<!doctype html><style>body{margin:0}</style>" + open + WrappedContent + close + Listen;

    private static string FramedList(string before, string frameStyle) =>
        """<!doctype html><style>body{margin:0}</style>"""
        + before
        + """<iframe style="display:block;border:0;width:300px;height:300px;"""
        + frameStyle
        + "\" srcdoc=\"<style>body{margin:0}</style><div role='list' style='height:300px;overflow:auto'><div style='height:3000px'>Rows</div></div>\"></iframe>";

    private static readonly string FullFrame =
        """<!doctype html><style>html,body,iframe{margin:0;width:100%;height:100%;border:0;display:block}</style><iframe srcdoc="<style>body{margin:0;height:5000px}</style>"""
        + Listen.Replace("\"", "&quot;", StringComparison.Ordinal)
        + "\"></iframe>";

    /// <summary>The routes upstream's <c>web({ touchscreen })</c> describe serves; <c>/slow</c> and <c>/list-below-fold</c> are in <see cref="HandleAsync"/>.</summary>
    private static readonly IReadOnlyDictionary<string, string> Routes = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        ["/"] =
            """<!doctype html><style>body{margin:0}</style><button style="border:0;width:200px;height:100px">Go</button>"""
            + Listen,
        ["/tall"] =
            """<!doctype html><style>body{margin:0}</style><button style="border:0;width:200px;height:3000px">Tall</button>"""
            + Listen,
        ["/tiny"] =
            """<!doctype html><style>body{margin:0}</style><button style="border:0;width:200px;height:10px">Tiny</button>"""
            + Listen,
        ["/labelled"] =
            """<!doctype html><label><input type="checkbox" style="position:absolute;opacity:0;width:0;height:0;margin:0">Accept</label>"""
            + Listen,
        ["/list"] =
            """<!doctype html><div role="list" style="height:200px;overflow:auto;margin-top:300px"><button>Row</button><div style="height:2000px"></div></div><div style="height:3000px"></div>"""
            + Listen,
        // A list taller than the 720 px viewport, so a drag of its share of the list runs into the viewport's edge.
        ["/tall-list"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" style="height:1400px;overflow:auto"><div style="height:6000px">Rows</div></div>""",
        // A pane that covers the viewport's centre and ends 40 px below it, above a page that scrolls.
        ["/pane-past-centre"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" style="height:calc(50vh + 40px);overflow:auto"><div style="height:4000px">Rows</div></div><div style="height:3000px"></div>""",
        ["/blocked-list"] =
            """<!doctype html><div role="list" style="height:200px;overflow:auto;margin-top:50px"><div style="height:2000px">Row</div></div><div role="dialog" style="position:fixed;inset:0;background:rgba(0,0,0,0.5)">Modal</div>"""
            + Listen,
        ["/blocked-swipe-start"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" style="height:200px;overflow:auto"><div style="height:2000px">Row</div></div><div style="position:fixed;left:0;right:0;top:140px;height:80px;background:rgba(0,0,0,0.5)">Bar</div>"""
            + Listen,
        ["/aria-disabled"] =
            """<!doctype html><button aria-disabled="true" style="width:120px;height:60px">Direct</button>"""
            + Listen
            + """<script> document.addEventListener('keydown', (e) => { if (e.key === 'Shift') document.querySelector('button').ariaDisabled = 'false'; }); </script>""",
        ["/swipe-navigates"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" ontouchstart="location.href = '/swiped'" style="height:200px;overflow:auto"><div style="height:2000px">Rows</div></div>""",
        ["/frame-swipe-navigates"] =
            """<!doctype html><style>body{margin:0}</style><iframe src="/swipe-navigates" style="border:0;width:300px;height:400px"></iframe>""",
        ["/swiped"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><script>window.touches = 0; document.addEventListener('touchstart', () => { window.touches += 1; }, { passive: true })</script>""",
        ["/swipe-leaves"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" ontouchend="setTimeout(() => { location.href = '/' }, 5)" style="height:200px;overflow:auto"><div style="height:2000px">Rows</div></div>""",
        ["/iframe-child"] =
            """<!doctype html><style>body{margin:0}</style><button style="position:fixed;left:100px;top:60px;width:60px;height:30px">Inside</button>"""
            + Listen,
        ["/iframe-blocked"] =
            """<!doctype html><style>body{margin:0}</style><iframe src="/iframe-child" style="border:0;width:200px;height:120px"></iframe><div style="position:fixed;inset:0;background:rgba(0,0,0,0.5)">Overlay</div>""",
        ["/frame-sliding"] =
            """<!doctype html><style>body{margin:0}@keyframes slide{from{transform:translateX(0)}to{transform:translateX(400px)}}iframe{display:block;border:0;width:120px;height:60px;animation:slide 2s linear infinite}</style><script>window.heard = []</script><iframe srcdoc="<style>body{margin:0}</style><button style='width:120px;height:60px;border:0' onclick='parent.heard.push(1)'>Inside</button>"></iframe>""",
        ["/frame-slid"] =
            """<!doctype html><style>body{margin:0}@keyframes slide{from{transform:translateX(0)}to{transform:translateX(400px)}}iframe{display:block;border:0;width:120px;height:60px;animation:slide 700ms linear forwards}</style><script>window.heard = []</script><iframe srcdoc="<style>body{margin:0}</style><button style='width:120px;height:60px;border:0' onclick='parent.heard.push(1)'>Inside</button>"></iframe>""",
        ["/rerender"] =
            """<!doctype html><div id="host"><button aria-label="Like" style="width:120px;height:60px">Like</button></div><script> window.clicks = 0; document.getElementById('host').addEventListener('click', () => { window.clicks += 1; document.getElementById('host').innerHTML = '<button aria-label="Like" style="width:120px;height:60px">Liked ' + window.clicks + '</button>'; }); </script>""",
        ["/removes-on-press"] = """
            <!doctype html><input id="address" aria-label="Address" value="12 m"><ul id="list" role="listbox" style="position:absolute;margin:0;padding:0;list-style:none;width:300px;background:#fff"><li role="option" style="padding:12px">12 Market Street</li><li role="option" style="padding:12px">120 Market Street</li></ul><p>Delivery time</p><p id="out">open</p>
                <div id="backdrop" data-testid="backdrop" style="position:fixed;inset:0;background:#0006"></div><script>
                for (const option of document.querySelectorAll('[role=option]')) option.onpointerdown = () => { document.querySelector('#address').value = option.textContent; document.querySelector('#list').remove(); };
                document.querySelector('#backdrop').onpointerup = () => { document.querySelector('#backdrop').remove(); document.querySelector('#out').textContent = 'closed'; };
              </script>
            """,
        ["/moving"] =
            """<!doctype html><style>body{margin:0}</style><button id="b" style="position:fixed;left:0;top:0;width:80px;height:40px">Move</button>"""
            + Listen
            + """<script> document.getElementById('b').addEventListener('touchstart', () => { document.getElementById('b').style.left = '300px'; }); </script>""",
        ["/drag"] =
            """<!doctype html><style>body{margin:0}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px">Drop</div> <script> window.drag = []; window.dragTimes = []; for (const type of ['touchstart', 'touchmove', 'touchend', 'touchcancel']) { document.addEventListener(type, (event) => { const touch = event.changedTouches[0]; window.drag.push([type, Math.round(touch.clientX), Math.round(touch.clientY)]); window.dragTimes.push([type, performance.now()]); }); } </script>""",
        // A card and a drop region, and a passive touchend listener that counts lifts.
        ["/lift"] =
            """<!doctype html><style>body{margin:0}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px">Drop</div> <script> window.lifts = 0; document.addEventListener('touchend', () => { window.lifts += 1; }, { passive: true }); </script>""",
        // A card and a drop region, where a lift opens an alert in a task the touchend listener queues. The listener cancels
        // the touch, so Chromium answers the lift once the listener returns, before the alert opens.
        ["/lift-alert"] =
            """<!doctype html><style>body{margin:0}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px">Drop</div> <div role="list" style="margin-top:80px;height:200px;overflow:auto"><div style="height:2000px">Rows</div></div> <script> document.addEventListener('touchstart', () => undefined, { passive: false }); document.addEventListener('touchend', (event) => { event.preventDefault(); setTimeout(() => alert('lifted'), 0); }, { passive: false }); </script>""",
        // A scrollable page whose bottom half holds a nested scroller; a viewport swipe must still scroll the page measured at centre.
        ["/viewport-nested-bottom"] =
            """<!doctype html><style>body{margin:0}</style> <div style="height:2400px">Page</div> <div id="nested" role="list" style="position:fixed;left:0;right:0;bottom:0;height:280px;overflow:auto;background:#eee"><div style="height:2000px">Nested</div></div>""",
        // Below the viewport's centre, where a viewport swipe down would start: a band whose `touch-action` pans only up, one
        // that pans nowhere, and a frame.
        ["/pan-up-bottom"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><div style="position:fixed;left:0;right:0;bottom:0;height:280px;touch-action:pan-up">Band</div>"""
            + Listen,
        ["/no-pan-bottom"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><div style="position:fixed;left:0;right:0;bottom:0;height:280px;touch-action:none">Band</div>"""
            + Listen,
        ["/frame-bottom"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><iframe srcdoc="Frame" style="position:fixed;left:0;bottom:0;width:100%;height:280px;border:0"></iframe>"""
            + Listen,
        // A page that shows a pane that scrolls across the viewport's centre once it scrolls, as a sticky player does.
        ["/pane-on-scroll"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><div id="pane" role="list" style="display:none;position:fixed;left:0;right:0;top:300px;height:120px;overflow:auto"><div style="height:2000px">Pane</div></div>"""
            + Listen
            + """<script> addEventListener('scroll', () => { document.getElementById('pane').style.display = 'block'; }); </script>""",
        // A full-viewport scrollable iframe: a multi-drag viewport swipe must keep sending drags inside the frame.
        ["/full-frame"] = FullFrame,
        // A list in a drawer that closes, or a list that leaves the page, once the list scrolls, above a page that scrolls.
        ["/drawer-closes"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><div id="drawer" style="position:fixed;left:0;top:0;width:300px;height:400px"><div role="list" style="height:400px;overflow:auto"><div style="height:3000px">Rows</div></div></div>"""
            + Listen
            + """<script> document.querySelector('[role=list]').addEventListener('scroll', () => { document.getElementById('drawer').style.transform = 'translateX(-300px)'; }); </script>""",
        ["/list-leaves"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><div role="list" style="position:fixed;left:0;top:0;width:300px;height:400px;overflow:auto"><div style="height:3000px">Rows</div></div>"""
            + Listen
            + """<script> document.querySelector('[role=list]').addEventListener('scroll', (event) => event.target.remove()); </script>""",
        // A card and a drop region that a cover hides once a finger touches the card.
        ["/cover-on-touch"] =
            """<!doctype html><style>body{margin:0}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px" ontouchstart="document.getElementById('cover').style.display = 'block'">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px">Drop</div> <div id="cover" style="display:none;position:fixed;left:200px;top:0;width:120px;height:120px">Cover</div>"""
            + Listen,
        ["/blocked-drag"] =
            """<!doctype html><style>body{margin:0}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px">Drop</div> <div role="dialog" style="position:fixed;left:200px;top:0;width:120px;height:120px;background:rgba(0,0,0,0.5)">Cover</div>"""
            + Listen,
        ["/wrapped-inline"] = Wrapped("""<span style="overflow:hidden">""", "</span>"),
        ["/wrapped-contents"] = Wrapped("""<div style="display:contents;overflow:hidden">""", "</div>"),
        ["/wrapped-svg"] = Wrapped(
            """<svg width="400" height="400" style="overflow:hidden"><foreignObject width="400" height="400"><div xmlns="http://www.w3.org/1999/xhtml">""",
            "</div></foreignObject></svg>"
        ),
        ["/wrapped-scaled"] = Wrapped(
            """<div style="transform:scale(2);transform-origin:0 0;overflow:clip;width:300px;height:300px">""",
            "</div>"
        ),
        ["/wrapped-zoomed"] = Wrapped("""<div style="zoom:1.25;overflow:clip;width:300px;height:300px">""", "</div>"),
        ["/draggable"] =
            """<!doctype html><style>body{margin:0}</style><div draggable="true" role="button" aria-label="Card" style="width:80px;height:40px">Card</div><div role="region" aria-label="Drop" style="width:80px;height:40px;margin-top:40px">Drop</div><script> window.seen = []; const drop = document.querySelector('[role=region]'); drop.addEventListener('dragover', (event) => event.preventDefault()); for (const type of ['dragstart', 'drop', 'touchstart', 'touchend']) document.addEventListener(type, () => window.seen.push(type), true); </script>""",
        ["/agent"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><button style="width:200px;height:100px">Go</button><script> window.heard = []; for (const type of ['pointerdown', 'touchstart', 'wheel']) { document.addEventListener(type, (event) => window.heard.push(event instanceof PointerEvent ? type + ':' + event.pointerType : type), { capture: true, passive: true }); } </script>""",
        ["/paragraph"] =
            """<!doctype html><p style="font-size:20px">The quick brown fox jumps over the lazy dog.</p>""",
        ["/clipped-list"] =
            """<!doctype html><style>body{margin:0}</style><div style="margin-top:300px;height:200px;overflow:clip"><div role="list" style="height:600px;overflow:auto"><div style="height:3000px">Rows</div></div></div><div style="height:2000px"></div>"""
            + Listen,
        ["/iframe-list"] =
            """<!doctype html><style>body{margin:0}</style><div style="height:200px"></div><iframe style="border:0;width:300px;height:400px" srcdoc="<style>body{margin:0}</style><div role='list' style='height:400px;overflow:auto'><div style='height:3000px'>Rows</div></div>"></iframe><div style="height:2000px"></div>""",
        ["/mirrored-list"] = FramedList("", "transform:scaleX(-1)"),
        ["/remount"] =
            """<!doctype html><div id="host"><button style="width:120px;height:60px">Pay</button></div><script> window.paid = []; const host = document.getElementById('host'); host.addEventListener('click', (event) => window.paid.push(event.target.className)); host.addEventListener('touchstart', () => { host.innerHTML = '<button class="pressed" style="width:120px;height:60px">Pay</button>'; }); </script>""",
        // A fixed bar over the top 500 px of the viewport, which covers where a swipe on the list starts once the frame is
        // scrolled to the viewport's centre.
        ["/covered-frame-list"] = FramedList(
            """<style>body{height:3000px}</style><div style="position:fixed;left:0;right:0;top:0;height:500px;background:rgba(0,0,0,0.5)">Bar</div><div style="height:1500px"></div>""",
            ""
        ),
        ["/upload"] =
            """<!doctype html><button id="pick">Upload</button><input id="file" type="file" style="display:none">"""
            + Listen
            + """<script> window.uploaded = ''; document.getElementById('pick').addEventListener('click', () => document.getElementById('file').click()); document.getElementById('file').addEventListener('change', (e) => { window.uploaded = e.target.files[0]?.name ?? ''; }); </script>""",
        ["/nav"] = """<a href="/slow">Next</a>""",
        ["/slow"] = "<h1>Next</h1>",
        ["/short-swipe"] =
            """<!doctype html><style>body{margin:0;height:2000px}</style><button style="margin-top:100px;width:120px;height:24px">Short</button><script> window.clicks = 0; document.querySelector('button').addEventListener('click', () => { window.clicks += 1; }); </script>""",
        ["/popup-opener"] = """<!doctype html><button onclick="window.open('/popup-close', '_blank')">Open</button>""",
        ["/popup-close"] =
            """<!doctype html><style>body{margin:0}</style><button onclick="window.close()">CloseClick</button><button onpointerdown="window.close()">CloseDown</button><div role="region" aria-label="Drop" style="width:120px;height:60px">Drop</div><div role="list" ontouchstart="window.close()" style="height:200px;overflow:auto"><div style="height:2000px">Rows</div></div>""",
        ["/shift-moves"] =
            """<!doctype html><style>body{margin:0}</style><button id="other" style="position:fixed;left:20px;top:20px;width:120px;height:60px">Other</button><button id="go" style="position:fixed;left:20px;top:20px;width:120px;height:60px">Go</button><script> window.hits = []; document.addEventListener('keydown', (e) => { if (e.key === 'Shift') document.getElementById('go').style.left = '220px'; }); for (const id of ['go', 'other']) { document.getElementById(id).addEventListener('click', (e) => { window.hits.push(id + (e.ctrlKey ? '+ctrl' : '') + (e.shiftKey ? '+shift' : '')); }); } </script>""",
        ["/held-keys"] =
            """<!doctype html><style>body{margin:0}</style><button style="border:0;width:200px;height:100px">Go</button><script> window.seen = []; for (const type of ['keydown', 'keyup', 'touchstart', 'touchend', 'pointerdown', 'click']) { document.addEventListener(type, (event) => { window.seen.push(type + (type.startsWith('key') ? ':' + event.key : '') + (event.shiftKey ? '+shift' : '') + (event.altKey ? '+alt' : '')); }, true); } </script>""",
        // Once armed, a pointer that enters Go moves it away, so a click that presses Go without moving there first misses the move.
        ["/hover-moves"] =
            """<!doctype html><style>body{margin:0}button{position:fixed;top:0;width:120px;height:60px;border:0}</style><button id="go" style="left:0">Go</button><button id="other" style="left:300px">Other</button><script> window.hits = []; const go = document.getElementById('go'); go.addEventListener('mouseenter', () => { if (window.armed) go.style.left = '600px'; }); for (const id of ['go', 'other']) document.getElementById(id).addEventListener('click', () => window.hits.push(id)); </script>""",
        ["/cover-source"] =
            """<!doctype html><style>body{margin:0}@keyframes slide{from{left:600px}to{left:220px}}</style> <div role="button" aria-label="Card" style="position:fixed;left:20px;top:20px;width:80px;height:40px">Card</div> <div role="region" aria-label="Drop" style="position:fixed;left:220px;top:20px;width:80px;height:40px;animation:slide 1400ms linear">Drop</div> <div id="cover" style="position:fixed;left:0;top:0;width:150px;height:100px;display:none">Cover</div> <script> window.touched = []; document.addEventListener('touchstart', (event) => window.touched.push(event.target.id || event.target.textContent), true); setTimeout(() => { document.getElementById('cover').style.display = 'block'; }, 1_000); </script>""",
        ["/scroll-passive"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><p>Passive</p><script> for (const type of ['touchstart', 'touchmove']) document.addEventListener(type, () => {}, { passive: true }); </script>""",
        ["/scroll-blocking"] =
            """<!doctype html><style>body{margin:0;height:5000px}</style><p>Blocking</p><script> for (const type of ['touchstart', 'touchmove']) document.addEventListener(type, () => {}, { passive: false }); </script>""",
        ["/footer-list"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><div style="height:400px"></div><div role="list" style="height:300px;overflow:auto"><div style="height:3000px">Rows</div></div><footer style="position:fixed;left:0;right:0;bottom:0;height:140px;background:rgba(0,0,0,0.5)">Footer</footer>""",
        ["/peeking-list"] =
            """<!doctype html><style>body{margin:0;height:3000px}</style><div style="height:710px"></div><div role="list" style="height:200px;overflow:auto"><div style="height:3000px">Rows</div></div><script> document.querySelector('[role=list]').scrollTop = 500; </script>""",
        ["/frame-drawer"] =
            """<!doctype html><style>body{margin:0}iframe{position:fixed;left:0;top:0;width:300px;height:400px;border:0;transform:translateX(300px);transition:transform 450ms linear}iframe.open{transform:none}</style><iframe srcdoc="<style>body{margin:0}</style><div role='list' ontouchstart='parent.frameAt = parent.document.querySelector(&quot;iframe&quot;).getBoundingClientRect().x' style='height:400px;overflow:auto'><div style='height:3000px'>Rows</div></div>"></iframe>""",
        // The page holds the touch until after the touch was cancelled, short of the step's deadline.
        ["/briefly-blocking-touch"] =
            """<!doctype html><style>body{margin:0}button{display:block;width:200px;height:100px;border:0}</style><script>window.heard = []</script><button ontouchstart="if (!window.blocked) { window.blocked = true; const end = Date.now() + 450; while (Date.now() < end); }" ontouchmove="heard.push('moved')">Block</button><button onclick="heard.push('Other')">Other</button>""",
        ["/blocking-touch"] =
            """<!doctype html><style>body{margin:0}button{display:block;width:200px;height:100px;border:0}</style><script>window.heard = []</script><button ontouchstart="if (!window.blocked) { window.blocked = true; const end = Date.now() + 1500; while (Date.now() < end); }">Block</button><button onclick="heard.push('Other')" ontouchcancel="heard.push('cancelled')">Other</button>""",
        ["/list-at-edge"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" ontouchstart="window.touched = true" style="position:fixed;left:0;top:100%;width:200px;height:200px;overflow:auto"><div style="height:2000px">Rows</div></div>""",
        ["/hidden-list-below"] =
            """<!doctype html><style>body{margin:0}</style><div style="height:2000px"></div><div role="list" aria-label="Hidden" style="visibility:hidden;height:200px;overflow:auto"><div style="height:2000px">Rows</div></div>""",
        ["/empty-list-below"] =
            """<!doctype html><style>body{margin:0}</style><div style="height:2000px"></div><div role="list" aria-label="Empty" style="height:0;overflow:hidden"><div style="height:2000px">Rows</div></div>""",
        ["/drawer"] =
            """<!doctype html><style>body{margin:0}#drawer{position:fixed;left:0;top:0;width:300px;height:400px;transform:translateX(-300px);transition:transform 450ms linear}#drawer.open{transform:none}</style><div id="drawer"><div role="list" style="height:400px;overflow:auto"><div style="height:3000px">Rows</div></div></div>""",
        ["/inner-list"] =
            """<!doctype html><style>body{margin:0}</style><div role="list" style="height:400px;overflow:auto"><div style="height:3000px">Rows</div></div><script> const list = document.querySelector('[role=list]'); list.addEventListener('scroll', () => parent.postMessage(list.scrollTop, '*')); </script>""",
    };

    public static async Task<TouchSite> StartSiteAsync() =>
        new(await TinySite.StartAsync(HandleAsync, extraHosts: ["localhost"]));

    private static async Task HandleAsync(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath;
        // A slow page, so a tap that returned before its navigation ended would read the old one.
        if (path == "/slow")
        {
            await Task.Delay(400);
        }

        if (path == "/list-below-fold")
        {
            var port = context.Request.Url.Port;
            var html = $$"""
                <!doctype html><style>body{margin:0}</style><div style="height:1500px"></div><iframe src="http://localhost:{{port}}/inner-list" style="border:0;width:300px;height:400px"></iframe><div style="height:1500px"></div><script>window.listTop = 0; addEventListener('message', (event) => { window.listTop = event.data; });</script>
                """;
            await TinySite.RespondAsync(context, html);
            return;
        }

        if (!Routes.TryGetValue(path, out var page))
        {
            context.Response.StatusCode = 404;
            context.Response.Close();
            return;
        }

        await TinySite.RespondAsync(context, page);
    }

    /// <summary>The list page of upstream's <c>a touch swipe split into drags</c>: whose <c>blocked</c>th touch holds the page for <c>ms</c>.</summary>
    public static string ListPage(int blocked, int ms) =>
        $$"""
            <div role="list" aria-label="Rows" style="height:200px;overflow:auto"><div style="height:2000px">Rows</div></div><script>
                  window.touches = [];
                  const rows = document.querySelector('[role=list]');
                  rows.addEventListener('touchstart', () => {
                    window.touches.push('touchstart');
                    if (window.touches.filter((type) => type === 'touchstart').length === {{blocked}}) {
                      const end = Date.now() + {{ms}};
                      while (Date.now() < end);
                    }
                  }, { passive: false });
                  for (const type of ['touchend', 'touchcancel']) rows.addEventListener(type, () => window.touches.push(type));
                </script>
            """;

    public static Task<E2ESession> StartSessionAsync(
        TouchSite site,
        string title,
        bool touchscreen = true,
        TimeSpan? actionTimeout = null,
        TimeSpan? testTimeout = null,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    )
    {
        // The port configures the default agent on the session itself; named agents go in Agents.
        IStepExecutor? defaultExecutor = null;
        IReadOnlyDictionary<string, AgentOptions>? named = null;
        if (agents is not null)
        {
            defaultExecutor = agents.TryGetValue("default", out var configured) ? configured.Executor : null;
            var rest = agents
                .Where(pair => pair.Key != "default")
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            named = rest.Count > 0 ? rest : null;
        }

        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, Touchscreen = touchscreen })
                ),
                HookApp = HookApps.At(site.Url),
                Model =
                    named is null && defaultExecutor is null
                        ? new ScriptedModel(_ => throw new InvalidOperationException("no model call expected"))
                        : null,
                AgentExecutor = defaultExecutor,
                Agents = named,
                BaseUrl = site.Url,
                TestTitle = title,
                // Upstream's <c>launch</c> gives an action 30 s when no timeout is set.
                ActionTimeout = actionTimeout ?? TimeSpan.FromSeconds(30),
                AssertionTimeout = TimeSpan.FromSeconds(5),
                TestTimeout = testTimeout ?? TimeSpan.FromSeconds(90),
                CacheEnabled = false,
                Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            }
        );
    }

    public static async Task WithSessionAsync(
        TouchSite site,
        string title,
        Func<E2ESession, Task> body,
        bool touchscreen = true,
        TimeSpan? actionTimeout = null,
        TimeSpan? testTimeout = null,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    )
    {
        await using var session = await StartSessionAsync(site, title, touchscreen, actionTimeout, testTimeout, agents);
        await body(session);
        session.Complete();
    }

    /// <summary>Upstream's <c>runTouch</c>: opens <paramref name="route"/> in a new session, runs <paramref name="act"/>, and answers <c>window.events</c>.</summary>
    public static async Task<string[]> RunTouchAsync(
        TouchSite site,
        string route,
        Func<E2ESession, Task> act,
        bool touchscreen = true,
        TimeSpan? actionTimeout = null
    )
    {
        string[] events = [];
        await WithSessionAsync(
            site,
            "web touchscreen",
            async session =>
            {
                await session.Screen.NavigateAsync(route);
                await act(session);
                events = Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"));
            },
            touchscreen,
            actionTimeout
        );
        return events;
    }

    /// <summary>Upstream's <c>screen.evaluate</c>: evaluates in the tab a screen names.</summary>
    public static Task<T?> EvalAsync<T>(Screen screen, string expression) =>
        screen.Members<WebScreenMembers>().EvaluateAsync<T>(expression);

    /// <summary>Evaluates <paramref name="expression"/> in <paramref name="screen"/> and ignores the value.</summary>
    public static async Task EvalAsync(Screen screen, string expression) =>
        _ = await screen.Members<WebScreenMembers>().EvaluateAsync<JsonElement?>(expression);

    public static Task<string> UrlAsync(Screen screen) => screen.Members<WebScreenMembers>().UrlAsync();

    public static E2E.FrameScreen FrameLocator(Screen screen, string selector) =>
        screen.Members<WebScreenMembers>().FrameLocator(selector);

    public static Locator CssLocator(Screen screen, string selector) =>
        screen.Members<WebScreenMembers>().Locator(selector);

    /// <summary>Upstream's <c>settled</c>: the scroll offset <paramref name="expression"/> reads once two frames in a row read the same.</summary>
    public static async Task<double> SettledAsync(E2ESession session, string expression)
    {
        var last = await EvalAsync<double>(session.Screen, expression);
        for (var frames = 0; frames < 300; frames++)
        {
            await EvalAsync(
                session.Screen,
                "new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)))"
            );
            var now = await EvalAsync<double>(session.Screen, expression);
            if (now == last)
            {
                return now;
            }

            last = now;
        }

        throw new InvalidOperationException(expression + " never settled");
    }

    /// <summary>Upstream's <c>strokes</c>: how far the finger travelled up the screen in each touch.</summary>
    public static async Task<double[]> StrokesAsync(E2ESession session) =>
        Numbers(await EvalAsync<JsonElement>(session.Screen, "window.strokes.map(([from, to]) => from - to)"));

    /// <summary>Polls <paramref name="read"/> until <paramref name="accept"/> takes what it reads, for up to ten seconds, and returns the last read.</summary>
    public static async Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> accept, TimeSpan? timeout = null)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        var limit = timeout ?? TimeSpan.FromSeconds(10);
        while (true)
        {
            try
            {
                var value = await read();
                if (accept(value) || deadline.Elapsed > limit)
                {
                    return value;
                }
            }
            catch (Exception ex) when (ex is E2EException)
            {
                if (deadline.Elapsed > limit)
                {
                    throw;
                }
            }

            await Task.Delay(25);
        }
    }

    public static async Task AssertActionFailedAsync(Func<Task> action, string? contains = null, string? matches = null)
    {
        var error = await Assert.ThrowsAsync<TestException>(action);
        Assert.Equal("ACTION_FAILED", error.Code);
        if (contains is not null)
        {
            Assert.Contains(contains, error.Message, StringComparison.Ordinal);
        }

        if (matches is not null)
        {
            Assert.Matches(matches, error.Message);
        }
    }

    public static string[] Texts(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ? [.. array.EnumerateArray().Select(item => item.GetString() ?? "")]
            : [];

    public static double[] Numbers(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ? [.. array.EnumerateArray().Select(item => item.GetDouble())]
            : [];

    public static int[] Ints(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ? [.. array.EnumerateArray().Select(item => (int)Math.Round(item.GetDouble()))]
            : [];

    public static int[][] Points(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ?
            [
                .. array
                    .EnumerateArray()
                    .Select(row => row.EnumerateArray().Select(cell => (int)Math.Round(cell.GetDouble())).ToArray()),
            ]
            : [];

    public static (string Type, double X, double Y)[] TouchLog(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ?
            [
                .. array
                    .EnumerateArray()
                    .Select(row => (row[0].GetString() ?? "", row[1].GetDouble(), row[2].GetDouble())),
            ]
            : [];

    public static (string Type, double At)[] TimedLog(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } array
            ? [.. array.EnumerateArray().Select(row => (row[0].GetString() ?? "", row[1].GetDouble()))]
            : [];

    public static double NumberAt(JsonElement? value, int index) => value!.Value[index].GetDouble();

    public static bool FlagAt(JsonElement? value, string name) => value!.Value.GetProperty(name).GetBoolean();

    /// <summary>The first node of an observed tree with <paramref name="name"/> (upstream's <c>named</c>).</summary>
    public static SemanticNode? Named(IEnumerable<SemanticNode> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name == name)
            {
                return node;
            }

            if (node.Children is { } children && Named(children, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Evaluates <paramref name="expression"/> through an engine session (upstream's <c>testPage.evaluate</c>).</summary>
    public static async Task<T?> EngineEvalAsync<T>(IEngineSession session, string expression)
    {
        var result = await ((IBrowserSession)session).EvaluateAsync(
            expression,
            null,
            hasArg: false,
            CancellationToken.None
        );
        return result is { } element && element.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            ? element.Deserialize<T>()
            : default;
    }
}

/// <summary>The TinySite server of the touch tests, with the routes of <see cref="TouchPage"/>.</summary>
internal sealed class TouchSite(TinySite site) : IDisposable
{
    public string Url => site.Url;

    /// <summary>The site URL without a trailing slash, as upstream's <c>url</c> variable.</summary>
    public string Origin => site.Url.TrimEnd('/');

    public void Dispose() => site.Dispose();
}
