// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;

namespace E2E.Tests.WebPlatform;

/// <summary>The pages of upstream's fixture app (tests/helpers/fixture-pages/home.ts) that the web platform tests open.</summary>
internal static class FixtureApp
{
    public const string Home = """
        <!doctype html>
        <html>
        <head><title>Fixture Home</title></head>
        <body>
          <h1>Home</h1>
          <a href="/about">About</a>
          <a href="/about?token=super-secret-token#frag">About with token</a>
          <button id="increment" onclick="document.getElementById('count').textContent = String(Number(document.getElementById('count').textContent) + 1)">Increment</button>
          <output id="count" role="status" aria-label="Counter">0</output>

          <label for="email">Email</label>
          <input id="email" type="email" placeholder="you@example.test" autocomplete="username" />

          <label for="readonly">Readonly</label>
          <input id="readonly" readonly value="read-only value" />

          <div id="class-card" class="card active" data-extra="node-only" constructor="own">Card</div>
          <img id="fixture-image" src="/fixture.png" alt="Fixture" />

          <label for="focus-target">Focus target</label>
          <input id="focus-target" />

          <label for="password">Password</label>
          <input id="password" type="password" autocomplete="current-password" />

          <label for="notifications">Notifications</label>
          <input id="notifications" type="checkbox" />

          <label for="plan">Plan</label>
          <select id="plan">
            <option value="free">Free</option>
            <option value="pro">Pro</option>
            <option value="team">Team</option>
          </select>

          <label for="digest">Digest</label>
          <select id="digest" multiple>
            <option value="daily">Daily</option>
            <option value="weekly">Weekly</option>
            <option value="monthly">Monthly</option>
          </select>

          <button disabled>Disabled action</button>
          <fieldset disabled>
            <legend>Fenced <button>Legend action</button></legend>
            <button>Fenced action</button>
          </fieldset>
          <div hidden>Hidden content</div>
          <svg data-testid="hidden-svg" width="40" height="40" style="visibility:hidden"><rect width="40" height="40"></rect></svg>
          <div data-testid="zero-box" style="width:0;height:0;overflow:hidden"><span>Clipped away</span></div>
          <details><summary>Folded</summary><button>Inside folded details</button></details>
          <div data-testid="empty-contents" style="display:contents"></div>
          <div data-testid="painted-contents" style="display:contents"><span>Laid out by contents</span></div>
          <button aria-expanded="false" id="menu" onclick="this.setAttribute('aria-expanded', this.getAttribute('aria-expanded') === 'true' ? 'false' : 'true')">Menu</button>

          <ul data-testid="items">
            <li data-testid="item">Item Alpha</li>
            <li data-testid="item">Item Beta</li>
            <li data-testid="item">Item Gamma</li>
          </ul>
          <span>Duplicated</span>
          <span>Duplicated</span>

          <input id="prefilled" aria-label="Prefilled" value="hello-value" />
          <textarea id="notes" aria-label="Notes">line1

        line2  </textarea>

          <script>
            setTimeout(() => {
              const late = document.createElement('button');
              late.textContent = 'Late arrival';
              document.body.appendChild(late);
            }, 400);
          </script>
        </body>
        </html>
        """;

    // One value attribute on a password input, the same on a text input, and a text input without one.
    public const string ValueAttributes = """
        <!doctype html>
        <html>
        <head><title>Value attributes</title></head>
        <body>
          <input aria-label="Secret" type="password" value="marker-5e0c" />
          <input aria-label="Plain" type="text" value="marker-5e0c" />
          <input aria-label="Blank" type="text" />
        </body>
        </html>
        """;

    // What toHaveRole reads: roles from markup and from ARIA, and the one the
    // vocabulary spells its own way (ARIA's img is image).
    public const string RoleMatcher = """
        <!doctype html>
        <html>
        <head><title>Role matcher</title></head>
        <body>
          <input aria-label="Name" />
          <input aria-label="Secret" type="password" value="marker-7c1f" />
          <button role="switch" aria-checked="true">Wi-Fi</button>
          <img data-testid="logo" alt="Logo" src="/fixture.png" />
          <h2 data-testid="title">Title</h2>
          <h1 contenteditable="true" data-testid="doc">Untitled</h1>
          <div data-testid="plain">Plain</div>
        </body>
        </html>
        """;

    // What toBeEmpty reads, as Playwright decides it: an input or textarea is
    // empty when its value is, any other element when its trimmed text content
    // is, hidden text included.
    public const string EmptyMatcher = """
        <!doctype html>
        <html>
        <head><title>Empty matcher</title></head>
        <body>
          <input data-testid="blank-input" aria-label="Blank" />
          <textarea data-testid="blank-textarea" aria-label="Notes"></textarea>
          <div data-testid="blank-div">   </div>
          <div data-testid="blank-editor" contenteditable="true">   </div>
          <input data-testid="filled-input" aria-label="Filled" value="x" />
          <input data-testid="space-input" aria-label="Spaces" value="  " />
          <p data-testid="text">Some text</p>
          <div data-testid="hidden-text"><span hidden>Later</span></div>
          <input aria-label="Secret" type="password" value="marker-9d2a" />
          <script>
            // A filled input made in another frame keeps that frame's prototype here.
            const donor = document.createElement('iframe');
            donor.hidden = true;
            document.body.append(donor);
            const adopted = donor.contentDocument.createElement('input');
            adopted.setAttribute('data-testid', 'adopted-input');
            adopted.setAttribute('aria-label', 'Adopted');
            adopted.value = 'filled';
            document.body.append(adopted);
          </script>
          <button data-testid="combobox" role="combobox" aria-expanded="false">Select a fruit</button>
          <ul data-testid="listbox" role="listbox"><li role="option">Apple</li></ul>
          <div data-testid="textbox" role="textbox" contenteditable="true">hello</div>
          <div data-testid="aria-textbox" role="textbox">hello</div>
          <select data-testid="select" aria-label="Colour"><option value="">Choose a colour</option><option value="red">Red</option></select>
          <input data-testid="submit" type="submit" value="Go" />
          <input data-testid="checkbox" type="checkbox" aria-label="Agree" />
        </body>
        </html>
        """;

    // What toBeEditable reads: native readonly, aria-readonly, the disabled
    // state a fieldset gives, an editing host and what is inside it, and a role
    // that cannot be read-only. A native tag reads readonly alone, an ARIA role
    // aria-readonly alone, as Playwright's getReadonly does.
    public const string EditableMatcher = """
        <!doctype html>
        <html>
        <head><title>Editable matcher</title></head>
        <body>
          <input aria-label="Name" />
          <textarea aria-label="Notes" readonly></textarea>
          <div role="textbox" aria-label="Total" aria-readonly="true">42</div>
          <select aria-label="Size"><option>S</option><option>M</option></select>
          <select aria-label="Size locked" readonly><option>S</option></select>
          <select aria-label="Size aria" aria-readonly="true"><option>S</option></select>
          <fieldset disabled><input aria-label="Locked" /></fieldset>
          <div contenteditable="true" data-testid="editor">Draft<p data-testid="editor-line">Line</p></div>
          <input aria-label="Secret" type="password" readonly value="marker-3b9d" />
          <input aria-label="Aria on input" aria-readonly="true" />
          <div role="textbox" aria-label="Upper case" aria-readonly="TRUE">7</div>
          <input type="radio" aria-label="Pick" readonly />
          <div role="textbox" aria-label="Attribute on div" readonly>8</div>
          <div contenteditable="true" role="textbox" aria-label="Locked editor" aria-readonly="true">Fixed</div>
          <div contenteditable="true" data-testid="plain-host" aria-readonly="true">Open</div>
          <table role="grid"><tr><td contenteditable="true" data-testid="grid-cell" aria-readonly="true">5</td></tr></table>
          <button>Save</button>
        </body>
        </html>
        """;

    private const string About = """
        <!doctype html>
        <html>
        <head><title>About page</title></head>
        <body>
          <h1>About</h1>
          <a href="/">Home</a>
        </body>
        </html>
        """;

    // Class assertions: a node that arrives late, duplicates, and the two shapes of an empty class.
    private const string Classes = """
        <!doctype html>
        <html>
        <head><title>Classes</title></head>
        <body>
          <h1>Classes</h1>
          <span class="dup">Duplicated</span>
          <span class="dup">Duplicated</span>
          <div id="blank-card" class="">Blank</div>
          <ul data-testid="items"><li>Item</li></ul>
          <script>
            setTimeout(() => {
              const card = document.createElement('div');
              card.id = 'late-card';
              card.className = 'card late';
              card.textContent = 'Late card';
              document.body.appendChild(card);
            }, 600);
          </script>
        </body>
        </html>
        """;

    // Document boundaries (upstream's fixture-pages/frames.ts): a frame, a frame inside a frame, and the frame's own document.
    private const string FrameUpload = """
        <!doctype html>
        <iframe name="attachments" srcdoc="
          <input type=file aria-label=Attach onchange='this.nextElementSibling.textContent = this.files[0].name'>
          <output></output>
        "></iframe>
        """;

    private const string FrameLogin = """
        <!doctype html>
        <iframe name="login" srcdoc="
          <input aria-label=Username oninput='this.nextElementSibling.hidden = !this.value'>
          <output hidden>Username entered</output>
          <input type=password aria-label=Password oninput='this.nextElementSibling.hidden = !this.value'>
          <output hidden>Password entered</output>
        "></iframe>
        """;

    private const string Frame = """
        <!doctype html>
        <html>
        <head><title>Frame host</title></head>
        <body>
          <h1>Frame host</h1>
          <iframe id="child" src="/child" title="child"></iframe>
        </body>
        </html>
        """;

    private const string FrameNested = """
        <!doctype html>
        <html>
        <head><title>Nested frame host</title></head>
        <body>
          <h1>Nested frame host</h1>
          <iframe id="outer" name="checkout" src="/frame" title="outer"></iframe>
        </body>
        </html>
        """;

    private const string Child = """
        <!doctype html>
        <html>
        <head><title>Child frame</title></head>
        <body>
          <button onclick="this.textContent = 'Frame clicked'">Frame button</button>
        </body>
        </html>
        """;

    // The flags as a script the document waits for: a route on it is invoked before the page's load event, so before the navigation returns.
    private const string ScriptFlags = """
        <!doctype html>
        <html>
        <head><title>Flags</title><script src="/api/flags.js"></script></head>
        <body>
          <h1>Flags</h1>
        </body>
        </html>
        """;

    // The flags the page reads from /api/flags.
    private const string Flags = """
        <!doctype html>
        <html>
        <head><title>Flags</title></head>
        <body>
          <h1>Flags</h1>
          <output id="flags" aria-label="Flags">loading</output>
          <script>
            fetch('/api/flags')
              .then((response) => response.json())
              .then((flags) => {
                document.getElementById('flags').textContent = flags.betaBoard ? 'beta on' : 'beta off';
              })
              .catch(() => {
                document.getElementById('flags').textContent = 'error';
              });
          </script>
        </body>
        </html>
        """;

    // Rich-text editors: a bare contenteditable host named through aria-labelledby, and one that also carries the explicit role.
    private const string Editor = """
        <!doctype html>
        <html>
        <head><title>Editor</title></head>
        <body>
          <h1>Editor</h1>
          <span id="notes-label">Notes</span>
          <div id="notes" contenteditable aria-labelledby="notes-label" data-testid="notes"><p><br></p></div>
          <span id="message-label">Message</span>
          <div id="message" contenteditable role="textbox" aria-labelledby="message-label" data-testid="message"><p><br></p></div>
        </body>
        </html>
        """;

    // A link the browser downloads from /report.csv, and a button that asks a native confirm.
    private const string Downloads = """
        <!doctype html><html><head><title>Downloads</title></head><body><h1>Downloads</h1><a href="/report.csv" download>Download report</a></body></html>
        """;

    // A page whose containers carry no role, test id, or text of their own: the observation lists only the link and the heading.
    private const string Wrappers = """
        <!doctype html><html><head><title>Wrappers</title></head><body>
          <div id="outer"><section class="card"><div class="inner"><a href="/about">Open about</a></div></section></div>
          <main id="empty"></main>
          <button id="menu"><i class="glyph"></i>Menu</button>
          <span id="shadow-menu" role="button" tabindex="0"></span>
          <script>document.getElementById('shadow-menu').attachShadow({ mode: 'open' }).innerHTML = '<i class="in-shadow"></i>Shadow menu';</script>
          <div id="pad" style="width:80px;height:40px" onclick="document.title = 'Pad clicked'"></div>
          <iframe id="box" title="box" srcdoc="&lt;div id=&quot;in-frame&quot;&gt;&lt;p&gt;&lt;a href=&quot;#&quot;&gt;Inside link&lt;/a&gt;&lt;/p&gt;&lt;/div&gt;"></iframe>
        </body></html>
        """;

    // More listed nodes than the observation holds, then an element no node lists: a selector must still reach it past the cut.
    private const string Crowded = """
        <!doctype html><html><head><title>Crowded</title></head><body>
          <script>document.write('<button>b</button>'.repeat(3100));</script>
          <div class="tail-wrap"><i class="tail"></i></div>
        </body></html>
        """;

    // An export that carries what the form was filled with: the link downloads a CSV echoing the key field, the way an app's export
    // includes its data.
    private const string Exports = """
        <!doctype html><html><head><title>Exports</title></head><body>
          <h1>Exports</h1>
          <label for="export-key">Export key</label>
          <input id="export-key" type="password" autocomplete="off" />
          <a id="export" href="/echo.csv" download>Download export</a>
          <script>
            document.getElementById('export').addEventListener('click', () => {
              const key = document.getElementById('export-key').value;
              document.getElementById('export').href = '/echo.csv?value=' + encodeURIComponent(key);
            });
          </script>
        </body></html>
        """;

    private const string Dialog = """
        <!doctype html>
        <html>
        <head><title>Dialog page</title></head>
        <body>
          <h1>Dialog</h1>
          <button onclick="document.getElementById('answer').textContent = confirm('Proceed?') ? 'accepted' : 'dismissed'">Ask</button>
          <output id="answer" role="status" aria-label="Answer"></output>
        </body>
        </html>
        """;

    public static Task<TinySite> StartAsync()
    {
        return TinySite.StartAsync(context =>
            context.Request.Url!.AbsolutePath switch
            {
                "/downloads" => TinySite.RespondAsync(context, Downloads),
                "/wrappers" => TinySite.RespondAsync(context, Wrappers),
                "/crowded" => TinySite.RespondAsync(context, Crowded),
                "/exports" => TinySite.RespondAsync(context, Exports),
                "/echo.csv" => RespondEchoCsvAsync(context),
                "/dialog" => TinySite.RespondAsync(context, Dialog),
                "/report.csv" => RespondCsvAsync(context),
                "/" => TinySite.RespondAsync(context, Home),
                "/about" => TinySite.RespondAsync(context, About),
                "/classes" => TinySite.RespondAsync(context, Classes),
                "/frame-upload" => TinySite.RespondAsync(context, FrameUpload),
                "/frame-login" => TinySite.RespondAsync(context, FrameLogin),
                "/frame" => TinySite.RespondAsync(context, Frame),
                "/frame-nested" => TinySite.RespondAsync(context, FrameNested),
                "/child" => TinySite.RespondAsync(context, Child),
                "/script-flags" => TinySite.RespondAsync(context, ScriptFlags),
                "/flags" => TinySite.RespondAsync(context, Flags),
                "/api/flags" => RespondJsonAsync(context, """{"betaBoard":false}"""),
                "/editor" => TinySite.RespondAsync(context, Editor),
                "/value-attributes" => TinySite.RespondAsync(context, ValueAttributes),
                "/role-matcher" => TinySite.RespondAsync(context, RoleMatcher),
                "/empty-matcher" => TinySite.RespondAsync(context, EmptyMatcher),
                "/editable-matcher" => TinySite.RespondAsync(context, EditableMatcher),
                _ => NotFoundAsync(context),
            }
        );
    }

    private static async Task RespondCsvAsync(HttpListenerContext context)
    {
        var body = System.Text.Encoding.UTF8.GetBytes("id,total\n1,42\n");
        context.Response.ContentType = "text/csv";
        context.Response.AddHeader("Content-Disposition", "attachment; filename=\"report.csv\"");
        context.Response.ContentLength64 = body.Length;
        await context.Response.OutputStream.WriteAsync(body);
        context.Response.Close();
    }

    private static async Task RespondEchoCsvAsync(HttpListenerContext context)
    {
        var value = System.Web.HttpUtility.ParseQueryString(context.Request.Url!.Query)["value"] ?? "";
        var body = System.Text.Encoding.UTF8.GetBytes($"id,key\n1,{value}\n");
        context.Response.ContentType = "text/csv";
        context.Response.AddHeader("Content-Disposition", "attachment; filename=\"export.csv\"");
        context.Response.ContentLength64 = body.Length;
        await context.Response.OutputStream.WriteAsync(body);
        context.Response.Close();
    }

    private static async Task RespondJsonAsync(HttpListenerContext context, string json)
    {
        var body = System.Text.Encoding.UTF8.GetBytes(json);
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = body.Length;
        await context.Response.OutputStream.WriteAsync(body);
        context.Response.Close();
    }

    private static Task NotFoundAsync(HttpListenerContext context)
    {
        context.Response.StatusCode = 404;
        context.Response.Close();
        return Task.CompletedTask;
    }
}
