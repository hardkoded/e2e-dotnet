// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.Tests.Lifecycle;

/// <summary>The pages of upstream's fixture app (<c>tests/helpers/fixture-app.ts</c>) the lifecycle tests open.</summary>
internal static class FixtureApp
{
    public const string Home = """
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

    public const string Form = """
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

    // Shows the token held in local storage, and stores the one a ?set query names (upstream's engine fixture app, /state).
    public const string State = """
        <!doctype html>
        <html>
        <head><title>Fixture State</title></head>
        <body>
        <h1 id="token">none</h1>
        <script>
          const params = new URLSearchParams(location.search);
          if (params.has('set')) localStorage.setItem('token', params.get('set'));
          document.getElementById('token').textContent = localStorage.getItem('token') ?? 'none';
        </script>
        </body>
        </html>
        """;

    // Three controls share one value; the last shares it as a textarea.
    public const string Values = """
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

    public const string Contents = """
        <!doctype html>
        <html>
        <head><title>Fixture Contents</title></head>
        <body>
        <h1>Checkout</h1>
        <form id="checkout" style="display:contents">
          <label>Email <input name="email"></label>
          <label>First name <input name="first"></label>
        </form>
        </body>
        </html>
        """;

    // Every node of interest twice: a hidden copy first, then the copy a person sees.
    public const string Twins = """
        <!doctype html>
        <html>
        <head><title>Fixture Twins</title></head>
        <body>
        <h1>Twins</h1>
        <section id="stale" style="display:none">
          <p>No memories yet</p>
          <input aria-label="Memory search" placeholder="Search memory..." value="alpha">
          <span data-testid="memory-empty">empty</span>
          <button>Save</button>
        </section>
        <section id="live">
          <p>No memories yet</p>
          <input aria-label="Memory search" placeholder="Search memory..." value="alpha">
          <span data-testid="memory-empty">empty</span>
          <button>Save</button>
        </section>
        <p style="visibility:hidden">Decorative twin</p>
        <p aria-hidden="true">Decorative spinner</p>
        <div id="contents-twin" style="display:contents;visibility:hidden">Contents twin</div>
        <label for="required-name">Display name<span aria-hidden="true">*</span></label>
        <input id="required-name">
        <label for="infix-name">Team <span aria-hidden="true">&bull;</span> name</label>
        <input id="infix-name">
        <label for="mixed-name">Mixed<span style="display:none">secret</span><span aria-hidden="true">*</span></label>
        <input id="mixed-name">
        <label for="overridden">Visible label</label>
        <input id="overridden" aria-label="Override">
        <label for="two-labels">First label</label>
        <label for="two-labels">Second label</label>
        <input id="two-labels">
        <label for="labeled-button">Run the check</label>
        <button id="labeled-button">Go</button>
        <label for="score">Score</label>
        <meter id="score" value="0.5"></meter>
        <button id="insert-field" onclick="const l=document.createElement('label');l.textContent='Inserted';const i=document.createElement('input');i.id='inserted';l.htmlFor='inserted';document.body.prepend(i);document.body.prepend(l);">Insert a field</button>
        <p>Decorative twin</p>
        <p id="contents-shown">Contents twin</p>
        <div data-testid="memory-panel" style="visibility:hidden"><span style="visibility:visible">Open</span></div>
        <div data-testid="memory-panel"><span>Open</span></div>
        </body>
        </html>
        """;

    // A heading with a level, a toggle button that reports aria-pressed, a context menu target, and a pad that logs the pointer events it gets.
    public const string Pointer = """
        <!doctype html>
        <html>
        <head><title>Fixture Pointer</title></head>
        <body style="margin:0">
        <h2>Pointer</h2>
        <button id="toggle" aria-pressed="false" onclick="this.setAttribute('aria-pressed', this.getAttribute('aria-pressed') === 'true' ? 'false' : 'true')">Mute</button>
        <div id="menu-target" data-testid="menu-target" oncontextmenu="event.preventDefault(); this.textContent = 'context menu'">Right click me</div>
        <div id="pad" style="position:absolute;left:100px;top:300px;width:400px;height:300px;background:#eee"></div>
        <pre id="log" data-testid="log"></pre>
        <script>
          const log = document.getElementById('log');
          const pad = document.getElementById('pad');
          for (const type of ['click', 'dblclick', 'contextmenu', 'mousedown', 'mouseup', 'wheel']) {
            pad.addEventListener(type, (event) => {
              if (type === 'contextmenu') event.preventDefault();
              log.textContent += type + ':' + event.clientX + ',' + event.clientY + (type === 'wheel' ? ':' + event.deltaY : '') + String.fromCharCode(10);
            });
          }
        </script>
        </body>
        </html>
        """;

    // A user field in the light DOM and a password field inside a closed root, both white on white.
    public const string ClosedLogin = """
        <!doctype html>
        <html>
        <head><title>Fixture Closed Login</title></head>
        <body style="margin:0;background:#fff">
        <h1>Login</h1>
        <label>User <input name="user" value="ada" style="width:200px;height:40px;background:#fff;border:1px solid #fff"></label>
        <x-auth></x-auth>
        <script>
          const root = document.querySelector('x-auth').attachShadow({ mode: 'closed' });
          root.innerHTML = '<label>Password <input type="password" name="password" style="width:200px;height:40px;background:#fff;border:1px solid #fff"></label>';
        </script>
        </body>
        </html>
        """;

    // A user field and a password field, both white on white.
    public const string Login = """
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

    private static readonly Dictionary<string, string> Pages = new(StringComparer.Ordinal)
    {
        ["/"] = Home,
        ["/pointer"] = Pointer,
        ["/form"] = Form,
        ["/values"] = Values,
        ["/contents"] = Contents,
        ["/closed-login"] = ClosedLogin,
        ["/twins"] = Twins,
        ["/state"] = State,
        ["/login"] = Login,
    };

    /// <summary>Starts the app. <c>/slow</c> answers with the home page after five seconds, long enough to cancel first.</summary>
    public static Task<TinySite> StartAsync()
    {
        return TinySite.StartAsync(async context =>
        {
            var path = context.Request.Url!.AbsolutePath;
            if (path == "/slow")
            {
                await Task.Delay(TimeSpan.FromSeconds(5));
            }

            // A web font that arrives after `?ms=` milliseconds, one second without it.
            if (path == "/late-font")
            {
                var ms = int.TryParse(context.Request.QueryString["ms"], CultureInfo.InvariantCulture, out var given)
                    ? given
                    : 1_000;
                await Task.Delay(ms);
                context.Response.ContentType = "font/ttf";
                context.Response.Headers["cache-control"] = "no-store";
                context.Response.Close();
                return;
            }

            await TinySite.RespondAsync(context, Pages.GetValueOrDefault(path, Home));
        });
    }
}
