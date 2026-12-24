// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;

namespace E2E.Tests;

/// <summary>The pages of upstream's <c>tests/helpers/fixture-app.ts</c> that the CDP, media, clock, and scroll tests use.</summary>
internal static class FixtureApp
{
    private const string Home = """
        <!doctype html>
        <html>
        <head><title>Fixture Home</title></head>
        <body>
        <h1>Home</h1>
        <input id="readonly" readonly>
        <div id="class-card" class="card active" data-extra="node-only">Card</div>
        </body>
        </html>
        """;

    private const string Values = """
        <!doctype html>
        <html>
        <head><title>Fixture Values</title></head>
        <body>
        <h1>Values</h1>
        <label>First <input name="first" value="shared"></label>
        <label>Second <input name="second" value="shared"></label>
        <label>Third <textarea name="third">shared</textarea></label>
        <label>Other <input name="other" value="different"></label>
        </body>
        </html>
        """;

    private const string Login = """
        <!doctype html>
        <html>
        <head><title>Fixture Login</title></head>
        <body style="margin:0;background:#fff">
        <h1>Login</h1>
        <label>User <input name="user" value="ada" style="width:200px;height:40px;background:#fff;border:1px solid #fff"></label>
        <label>Password <input type="password" name="password" style="width:200px;height:40px;background:#fff;border:1px solid #fff"></label>
        </body>
        </html>
        """;

    private const string Form = """
        <!doctype html>
        <html>
        <head><title>Fixture Form</title></head>
        <body>
        <h1>Form</h1>
        <label>First <input name="first" value="alpha"></label>
        <label>Second <input name="second" value="beta"></label>
        <label>Third <input name="third" value="alpha"></label>
        </body>
        </html>
        """;

    // Styled by the media features the browser reports, and recording what a script in the head read before
    // first paint, so a test can tell an emulation the page loaded with from one applied after.
    private const string Media = """
        <!doctype html>
        <html>
        <head>
        <title>Fixture Media</title>
        <style>
          p { color: rgb(0, 0, 0); transition-property: opacity; transition-duration: 0.3s; }
          @media (prefers-color-scheme: dark) { p { color: rgb(255, 255, 255); } }
          @media (prefers-reduced-motion: reduce) { p { transition-duration: 0s; } }
        </style>
        <script>
          window.atLoad = { dark: matchMedia('(prefers-color-scheme: dark)').matches, reduce: matchMedia('(prefers-reduced-motion: reduce)').matches };
        </script>
        </head>
        <body><p>media</p></body>
        </html>
        """;

    // Time as the page reads it: the instant it loaded, a timer due a second after load, and an element far below the fold for
    // scrolling and viewport reads under a paused clock.
    private const string Clock = """
        <!doctype html>
        <html>
        <head><title>Fixture Clock</title></head>
        <body style="margin:0">
        <output id="loaded"></output>
        <output id="timer">waiting</output>
        <div style="height:3000px"></div>
        <p id="footer">Footer</p>
        <script>
        document.getElementById('loaded').textContent = new Date().toISOString();
        setTimeout(() => { document.getElementById('timer').textContent = 'fired'; }, 1000);
        </script>
        </body>
        </html>
        """;

    // One unhandled rejection and one error thrown from a timer, as upstream's PAGE_ERRORS.
    private const string PageErrors = """
        <!doctype html>
        <html>
        <head><title>Fixture Page Errors</title></head>
        <body><script>
          Promise.reject(new Error('rejected'));
          setTimeout(() => { throw new TypeError('thrown'); });
        </script></body>
        </html>
        """;

    // A page a service worker caches at install and serves when the network fails, as upstream's PWA.
    private const string Pwa = """
        <!doctype html>
        <html>
        <head><title>Fixture PWA</title></head>
        <body>
        <h1>PWA</h1>
        <script>
          window.controlled = navigator.serviceWorker.register('/pwa-sw.js')
            .then(() => navigator.serviceWorker.ready)
            .then(() => navigator.serviceWorker.controller ?? new Promise((resolve) => {
              navigator.serviceWorker.addEventListener('controllerchange', resolve, { once: true });
            }))
            .then(() => true);
        </script>
        </body>
        </html>
        """;

    // Network first: the cached page answers only when the worker's own fetch fails, as upstream's PWA_WORKER.
    private const string PwaWorker = """
        self.addEventListener('install', (event) => {
          event.waitUntil(caches.open('pwa').then((cache) => cache.add('/pwa')).then(() => self.skipWaiting()));
        });
        self.addEventListener('activate', (event) => { event.waitUntil(self.clients.claim()); });
        self.addEventListener('fetch', (event) => {
          event.respondWith(fetch(event.request).catch(() =>
            caches.match(event.request).then((cached) => cached ?? Response.error())));
        });
        """;

    private const int ScrollRows = 300;

    private const int ScrollRowHeight = 60;

    /// <summary>
    /// Upstream's <c>SCROLL_PAGES['/smooth-scroll']</c> (<c>fixture-pages/scroll.ts</c>): a windowed list whose scrolling animates after
    /// the wheel event, as a smooth-scroll library does. <c>?smooth=js</c> eases the document to the wheel's target over <c>?ms=</c> (450
    /// by default) with <c>requestAnimationFrame</c>, the way Lenis-style libraries do; <c>?smooth=css</c> hands the target to
    /// <c>scrollTo</c> under <c>scroll-behavior: smooth</c>. Without either the wheel scrolls natively. Rows draw their text only once
    /// scrolled into view, as a windowed list does, so a row far down is not in the tree until the page reaches it.
    /// </summary>
    private static string SmoothScroll(Uri url)
    {
        var query = HttpUtility.ParseQueryString(url.Query);
        var smooth = query["smooth"] ?? "none";
        var duration = double.Parse(query["ms"] ?? "450", CultureInfo.InvariantCulture);
        var rows = string.Concat(Enumerable.Range(0, ScrollRows).Select(at => $"<li data-row=\"Row {at}\"></li>"));
        return $$"""
            <!doctype html>
            <html>
            <head><title>Smooth scroll</title>
            <style>
              html { {{(smooth == "css" ? "scroll-behavior: smooth;" : "")}} }
              body { margin: 0; }
              ul { margin: 0; padding: 0; list-style: none; }
              li { height: {{ScrollRowHeight}}px; box-sizing: border-box; border-bottom: 1px solid #ddd; }
            </style>
            </head>
            <body>
            <h1>Smooth scroll</h1>
            <ul aria-label="Rows">{{rows}}</ul>
            <script>
              const observer = new IntersectionObserver((entries) => {
                for (const entry of entries) {
                  if (!entry.isIntersecting) continue;
                  entry.target.textContent = entry.target.dataset.row;
                  observer.unobserve(entry.target);
                }
              });
              for (const row of document.querySelectorAll('li')) observer.observe(row);
              const mode = {{JsonSerializer.Serialize(smooth)}};
              if (mode !== 'none') {
                let target = 0;
                let frame = 0;
                const limit = () => document.documentElement.scrollHeight - innerHeight;
                addEventListener('wheel', (event) => {
                  event.preventDefault();
                  target = Math.min(limit(), Math.max(0, target + event.deltaY));
                  if (mode === 'css') {
                    scrollTo({ top: target });
                    return;
                  }
                  const from = scrollY;
                  const started = performance.now();
                  cancelAnimationFrame(frame);
                  const step = (now) => {
                    const done = Math.min(1, (now - started) / {{duration.ToString(CultureInfo.InvariantCulture)}});
                    scrollTo(0, from + (target - from) * (1 - (1 - done) ** 3));
                    if (done < 1) frame = requestAnimationFrame(step);
                  };
                  frame = requestAnimationFrame(step);
                }, { passive: false });
              }
            </script>
            </body>
            </html>
            """;
    }

    /// <summary>Starts the fixture app: <c>/</c>, <c>/login</c>, <c>/form</c>, <c>/values</c>, <c>/page-errors</c>, <c>/media</c>, <c>/clock</c>, <c>/smooth-scroll</c>, <c>/pwa</c>, <c>/events</c>, and <c>/fresh</c>. A path in <paramref name="redirects"/> answers <c>302</c> to its value.</summary>
    public static Task<TinySite> StartAsync(IDictionary<string, string>? redirects = null)
    {
        return TinySite.StartAsync(async context =>
        {
            var url = context.Request.Url!;
            if (redirects is not null && redirects.TryGetValue(url.AbsolutePath, out var redirect))
            {
                context.Response.StatusCode = 302;
                context.Response.AddHeader("Location", redirect);
                context.Response.Close();
                return;
            }

            switch (url.AbsolutePath)
            {
                case "/":
                    await TinySite.RespondAsync(context, Home);
                    return;
                case "/values":
                    await TinySite.RespondAsync(context, Values);
                    return;
                case "/form":
                    await TinySite.RespondAsync(context, Form);
                    return;
                case "/page-errors":
                    await TinySite.RespondAsync(context, PageErrors);
                    return;
                case "/media":
                    await TinySite.RespondAsync(context, Media);
                    return;
                case "/clock":
                    await TinySite.RespondAsync(context, Clock);
                    return;
                case "/slow":
                    await Task.Delay(1_000);
                    await TinySite.RespondAsync(context, "<!doctype html><title>Slow</title><h1>Slow</h1>");
                    return;
                case "/smooth-scroll":
                    await TinySite.RespondAsync(context, SmoothScroll(url));
                    return;
                case "/pwa":
                    await TinySite.RespondAsync(context, Pwa);
                    return;
                case "/pwa-sw.js":
                    await RespondTextAsync(context, PwaWorker, "text/javascript; charset=utf-8");
                    return;
                case "/events":
                    await RespondEventsAsync(context);
                    return;
                case "/fresh":
                    context.Response.Headers["Cache-Control"] = "max-age=3600";
                    await RespondTextAsync(context, "fresh", "text/plain; charset=utf-8");
                    return;
                default:
                    await TinySite.RespondAsync(context, Login);
                    return;
            }
        });
    }

    private static async Task RespondTextAsync(HttpListenerContext context, string text, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        context.Response.ContentType = contentType;
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
    }

    // An event stream that sends a tick every 50 ms until the client leaves, as upstream's /events.
    [E2E.SlopwatchSuppress(
        "SW003",
        "The event-stream client closed or the site stopped; the fixture has nothing to report"
    )]
    private static async Task RespondEventsAsync(HttpListenerContext context)
    {
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.SendChunked = true;
        var chunk = Encoding.UTF8.GetBytes("data: tick\n\n");
        try
        {
            while (true)
            {
                await context.Response.OutputStream.WriteAsync(chunk);
                await context.Response.OutputStream.FlushAsync();
                await Task.Delay(50);
            }
        }
        catch (Exception)
        {
            // The client closed the stream or the site stopped.
        }
    }
}
