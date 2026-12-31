// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;

namespace E2E.Tests;

[Collection(BrowserCollection.Name)]
public sealed class WebEngineTests
{
    private const string BillingPage = """
        <!DOCTYPE html>
        <html><body>
        <h1>Billing</h1>
        <button type="button">Upgrade to Pro</button>
        <p id="invoice" hidden>Prorated amount: $12</p>
        <div role="status" hidden>Pro</div>
        <script>
          document.querySelector("button").addEventListener("click", () => {
            document.getElementById("invoice").hidden = false;
            document.querySelector("[role=status]").hidden = false;
          });
        </script>
        </body></html>
        """;

    private const string ProjectsPage = """
        <!DOCTYPE html>
        <html><body>
        <ul>
          <li>Alpha <button type="button" onclick="removed('Alpha')">Delete</button></li>
          <li>Beta <button type="button" onclick="removed('Beta')">Delete</button></li>
        </ul>
        <div role="status"></div>
        <script>
          function removed(name) { document.querySelector("[role=status]").textContent = "Deleted " + name; }
        </script>
        </body></html>
        """;

    private const string SelectionPage = """
        <!DOCTYPE html>
        <html><body>
        <button type="button">Row</button>
        <div role="status"></div>
        <script>
          document.querySelector("button").addEventListener("click", (event) => {
            document.querySelector("[role=status]").textContent = "Clicked" + (event.shiftKey ? " with Shift" : "") + (event.altKey ? " with Alt" : "");
          });
        </script>
        </body></html>
        """;

    /// <summary>.NET-only: the web engine adapter holds the keys a tap names. Upstream's <c>agent-tap-modifiers.test.ts</c> has no browser.</summary>
    [Fact]
    public async Task Chromium_holds_the_modifiers_of_a_tap_the_agent_sends()
    {
        using var site = await TinySite.StartAsync(SelectionPage);
        var model = new ScriptedModel(request =>
            request.Messages.Any(message => message.Role == "tool")
                ? ModelResponses.Done("passed", "clicked")
                : ModelResponses.Call(
                    "tap",
                    new
                    {
                        role = "button",
                        name = "Row",
                        modifiers = new[] { "Shift", "Alt" },
                    }
                )
        );
        var session = await StartAsync(site, model, cache: null);
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("select the row with Shift and Alt held");
            await Expect.That(session.Screen.GetByRole("status")).ToContainTextAsync("Clicked with Shift with Alt");
        });
    }

    [Fact]
    public async Task Chromium_acts_on_the_element_a_ref_names_when_two_share_a_role_and_name()
    {
        using var site = await TinySite.StartAsync(ProjectsPage);
        var model = new ScriptedModel(request =>
        {
            var text = string.Join('\n', request.Messages.Select(message => message.Content));
            if (text.Contains("Tapped", StringComparison.Ordinal))
            {
                return ModelResponses.Done("passed", "deleted");
            }

            var target = Regex.Matches(text, @"#(e\d+) button ""Delete""")[^1].Groups[1].Value;
            return ModelResponses.Call("tap", new { target = target });
        });
        var session = await StartAsync(site, model, cache: null);
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("delete the Beta project");
            await Expect.That(session.Screen.GetByRole("status")).ToContainTextAsync("Deleted Beta");
            await session.Screen.GetByRole("button", "Delete").First().TapAsync();
            await Expect.That(session.Screen.GetByRole("status")).ToContainTextAsync("Deleted Alpha");
        });
    }

    [Fact]
    public async Task Chromium_replays_a_recorded_act_without_the_model()
    {
        using var site = await TinySite.StartAsync(BillingPage);
        var directory = Path.Combine(Path.GetTempPath(), "e2e-web", Guid.NewGuid().ToString("n"));
        for (var run = 0; run < 2; run++)
        {
            var calls = 0;
            var session = await StartAsync(site, UpgradeModel(() => calls++), new FileStepCache(directory));
            await RunAsync(session, async () =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
                await Expect.That(session.Screen.GetByRole("status")).ToContainTextAsync("Pro");
            });
            Assert.Equal(run, session.Replayed);
            Assert.Equal(run == 0, calls > 0);
        }
    }

    [Fact]
    public async Task Chromium_reads_text_and_names_as_written_when_css_transforms_the_case()
    {
        const string page = """
            <!DOCTYPE html>
            <html><body style="text-transform: uppercase">
            <p data-testid="label">Net worth</p>
            <button type="button" data-testid="save">Save draft</button>
            </body></html>
            """;
        using var site = await TinySite.StartAsync(page);
        var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url },
            CancellationToken.None
        );

        await using (session)
        {
            await session.OpenAsync(site.Url, CancellationToken.None);
            var observation = await session.ObserveAsync(CancellationToken.None);
            var nodes = Flatten(observation.Roots)
                .Where(node => node.TestId is not null)
                .ToDictionary(node => node.TestId!);

            Assert.Equal("Net worth", nodes["label"].Text);
            Assert.Equal("Save draft", nodes["save"].Name);
        }
    }

    /// <summary>.NET-only: the web engine reports the viewport a capture was taken in, which a recorded scroll measures its list against.</summary>
    [Fact]
    public async Task Chromium_observation_reports_the_viewport_it_was_taken_in()
    {
        using var site = await TinySite.StartAsync(BillingPage);
        var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url },
            CancellationToken.None
        );

        await using (session)
        {
            await session.OpenAsync(site.Url, CancellationToken.None);
            var observation = await session.ObserveAsync(CancellationToken.None);

            Assert.Equal(
                new TraceViewport(WebViewport.Default.Width, WebViewport.Default.Height),
                observation.Viewport
            );
        }
    }

    private static IEnumerable<SemanticNode> Flatten(IEnumerable<SemanticNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children ?? []))
            {
                yield return child;
            }
        }
    }

    [Fact]
    public async Task Chromium_browser_fixture_navigates_reads_and_drives_input()
    {
        using var site = await TinySite.StartAsync(InputPage);
        var session = await StartAsync(site, UpgradeModel(() => { }), cache: null);
        await RunAsync(session, async () =>
        {
            var browser = session.Web();
            Assert.Equal("web", session.Context.Platform);
            await session.Screen.NavigateAsync("/first");
            await session.Screen.NavigateAsync("/second");
            Assert.Equal(site.Url + "second", await browser.UrlAsync());
            Assert.Equal("Input page", await browser.TitleAsync());

            await browser.BackAsync();
            await browser.WaitForURLAsync("/first");
            await browser.ForwardAsync();
            await browser.WaitForURLAsync(new Regex("/second$"));
            await session.Screen.BackAsync();
            await browser.WaitForURLAsync("/first");
            var missed = await Assert.ThrowsAsync<TestException>(() =>
                browser.WaitForURLAsync("/never", TimeSpan.FromMilliseconds(200))
            );
            Assert.Equal("ASSERTION_FAILED", missed.Code);

            await browser.EvaluateAsync<object>("() => { window.marker = 1; return null; }");
            await browser.ReloadAsync();
            Assert.Equal(0, await browser.EvaluateAsync<int>("() => window.marker ?? 0"));
            Assert.Equal(42, await browser.EvaluateAsync<int>("x => x * 2", 21));
            var thrown = await Assert.ThrowsAsync<TestException>(() =>
                browser.EvaluateAsync<int>("() => { throw new Error('boom'); }")
            );
            Assert.Equal("EVALUATE_FAILED", thrown.Code);

            await browser.SetViewportAsync(800, 600);
            Assert.Equal(800, await browser.EvaluateAsync<int>("() => window.innerWidth"));

            await browser.Mouse.MoveAsync(20, 20);
            await browser.Mouse.DownAsync();
            await browser.Mouse.UpAsync();
            await browser.Keyboard.TypeAsync("hello");
            await browser.Keyboard.PressAsync("!");
            Assert.Equal("hello!", await browser.EvaluateAsync<string>("() => document.querySelector('input').value"));
        });
    }

    [Fact]
    public async Task Chromium_restart_keeps_cookies_and_storage_clear_drops_them()
    {
        using var site = await TinySite.StartAsync(InputPage);
        var session = await StartAsync(site, UpgradeModel(() => { }), cache: null);
        await RunAsync(session, async () =>
        {
            var browser = session.Web();
            Assert.Equal(site.Url.TrimEnd('/'), session.App.BaseUrl);
            await session.Screen.NavigateAsync("/");
            await browser.SetCookiesAsync([
                new BrowserCookie
                {
                    Name = "plan",
                    Value = "pro",
                    Url = site.Url,
                },
            ]);
            var denied = await Assert.ThrowsAsync<TestException>(() =>
                browser.SetCookiesAsync([new BrowserCookie { Name = "x", Value = "y" }])
            );
            Assert.Equal("INVALID_ARGUMENT", denied.Code);
            await browser.SetViewportAsync(700, 500);

            await session.App.RestartAsync();
            Assert.Equal(site.Url, await browser.UrlAsync());
            Assert.Contains(await browser.CookiesAsync(), cookie => cookie.Name == "plan" && cookie.Value == "pro");
            Assert.Equal(700, await browser.EvaluateAsync<int>("() => window.innerWidth"));

            await session.Context.Storage.ClearAsync();

            await session.App.OpenAsync();
            Assert.Equal(site.Url, await browser.UrlAsync());
            Assert.Empty(await browser.CookiesAsync());
            await Expect.That(session.Screen.GetByRole("textbox")).ToBeVisibleAsync();
        });
    }

    private const string InputPage = """
        <!DOCTYPE html>
        <html><head><title>Input page</title></head><body style="margin:0">
        <input style="position:absolute;left:0;top:0;width:200px;height:40px">
        </body></html>
        """;

    [Fact]
    public async Task Chromium_runs_the_extra_locator_actions()
    {
        const string page = """
            <!DOCTYPE html>
            <html><body>
            <button type="button" ondblclick="log('double')" onclick="log('click')">Like</button>
            <input aria-label="Search" onkeydown="log('key ' + event.key)">
            <input aria-label="Password" type="password" oninput="log('pw ' + this.value.length)">
            <select aria-label="Plan" onchange="log('plan ' + this.value)">
              <option value="free">Free</option>
              <option value="pro">Pro</option>
            </select>
            <div style="height: 3000px"></div>
            <button type="button" onfocus="log('focus')">Far</button>
            <div role="status"></div>
            <script>
              function log(entry) { document.querySelector("[role=status]").textContent += entry + ";"; }
            </script>
            </body></html>
            """;
        using var site = await TinySite.StartAsync(page);
        var session = await StartAsync(site, UpgradeModel(() => { }), cache: null);
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var screen = session.Screen;
            await screen.GetByRole("button", "Like").ClickAsync();
            await screen.GetByRole("button", "Like").DoubleTapAsync();
            await screen.GetByRole("textbox", "Search").PressSequentiallyAsync("ab");
            await screen.GetByRole("textbox", "Password").FillAsync(Secret.Create("password", "hunter2"));
            await screen.GetByRole("combobox", "Plan").SelectOptionAsync("pro");
            await screen.GetByRole("button", "Far").ScrollIntoViewAsync();
            await screen.GetByRole("button", "Far").FocusAsync();
            await Expect
                .That(screen.GetByRole("status"))
                .ToContainTextAsync("click;click;click;double;key a;key b;pw 7;plan pro;focus;");
            Assert.Equal("ab", await screen.GetByRole("textbox", "Search").InputValueAsync());
        });
    }

    [Fact]
    public async Task Chromium_reads_attributes_boxes_and_waits_for_states()
    {
        using var site = await TinySite.StartAsync(BillingPage);
        var session = await StartAsync(site, UpgradeModel(() => { }), cache: null);
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            var upgrade = session.Screen.GetByRole("button", "Upgrade to Pro");
            Assert.Equal("button", await upgrade.GetAttributeAsync("type"));
            var box = await upgrade.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.True(box.Width > 0 && box.Height > 0);

            var status = session.Screen.GetByRole("status");
            Assert.True(await status.IsHiddenAsync());
            await status.WaitForAsync(new LocatorWaitForOptions { State = WaitForState.Attached });
            await upgrade.TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(2) });
            await status.WaitForAsync();
            Assert.True(await status.IsVisibleAsync());
        });
    }

    [Fact]
    public async Task Chromium_reports_role_states_image_alias_and_hidden_ancestors()
    {
        const string page = """
            <!DOCTYPE html>
            <html><body>
            <div role="tablist"><div role="tab" aria-selected="true">One</div><div role="tab" aria-selected="false">Two</div></div>
            <button type="button" aria-expanded="true">Menu</button>
            <button type="button" aria-pressed="true">Bold</button>
            <div role="img" aria-label="Logo" style="width: 20px; height: 20px"></div>
            <div style="display: none"><p>Saved</p></div>
            <p>Saved</p>
            </body></html>
            """;
        using var site = await TinySite.StartAsync(page);
        var session = await StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "none")),
            cache: null
        );
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await Expect
                .That(session.Screen.GetByRole("tab", new RoleOptions { Selected = true }))
                .ToHaveTextAsync("One");
            await Expect
                .That(session.Screen.GetByRole("button", new RoleOptions { Expanded = true }))
                .ToHaveTextAsync("Menu");
            await Expect
                .That(session.Screen.GetByRole("button", new RoleOptions { Pressed = true }))
                .ToHaveTextAsync("Bold");
            await Expect.That(session.Screen.GetByRole("img", "Logo")).ToBeVisibleAsync();
            await Expect.That(session.Screen.GetByText("Saved")).ToHaveCountAsync(2);
            await Expect
                .That(session.Screen.GetByText("Saved", new TextMatchOptions { Visible = true }))
                .ToBeVisibleAsync();
        });
    }

    private static ScriptedModel UpgradeModel(Action onCall)
    {
        return new ScriptedModel(request =>
        {
            onCall();
            var text = string.Join('\n', request.Messages.Select(message => message.Content));
            if (text.Contains("Tapped", StringComparison.Ordinal))
            {
                return request.System.Contains("Return verify", StringComparison.Ordinal)
                    ? ModelResponses.Call(
                        VerdictTool.Name,
                        new
                        {
                            status = "passed",
                            summary = "upgraded",
                            verify = new object[]
                            {
                                new
                                {
                                    role = "status",
                                    name = "Pro",
                                    check = "visible",
                                },
                            },
                        }
                    )
                    : ModelResponses.Done("passed", "upgraded");
            }

            return ModelResponses.Tap("button", "Upgrade to Pro");
        });
    }

    [Fact]
    public async Task Chromium_reports_selected_expanded_focused_and_attributes()
    {
        using var site = await TinySite.StartAsync(
            """
            <!DOCTYPE html>
            <html><body>
            <div role="tab" aria-selected="true">Overview</div>
            <button type="button" aria-expanded="true">Menu</button>
            <a href="/docs" target="_blank">Docs</a>
            <input aria-label="Email" autofocus>
            <script>document.querySelector("input").focus();</script>
            </body></html>
            """
        );
        var session = await StartAsync(
            site,
            new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
            cache: null
        );
        await RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await Expect.That(session.Screen.GetByRole("tab", "Overview")).ToBeSelectedAsync();
            await Expect.That(session.Screen.GetByRole("button", "Menu")).ToBeExpandedAsync();
            await Expect.That(session.Screen.GetByLabel("Email")).ToBeFocusedAsync();
            await Expect.That(session.Screen.GetByRole("link", "Docs")).ToHaveAttributeAsync("target", "_blank");
        });
    }

    internal static async Task<E2ESession> StartAsync(TinySite site, ScriptedModel model, FileStepCache? cache)
    {
        return await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                Model = model,
                BaseUrl = site.Url,
                HookApp = HookApps.At(site.Url),
                Cache = cache,
                CacheEnabled = cache is not null,
                TestTitle = "web > step",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );
    }

    internal static async Task RunAsync(E2ESession session, Func<Task> body)
    {
        await using (session)
        {
            Exception? error = null;
            try
            {
                await body();
            }
            catch (Exception ex)
            {
                error = ex;
            }

            session.Complete(error);
            Assert.Null(error);
        }
    }
}

internal sealed class TinySite : IDisposable
{
    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<HttpListenerContext, Task> _handler;

    private TinySite(HttpListener listener, string url, Func<HttpListenerContext, Task> handler)
    {
        _listener = listener;
        Url = url;
        _handler = handler;
    }

    public string Url { get; }

    public static Task<TinySite> StartAsync(string html)
    {
        return StartAsync(context => RespondAsync(context, html));
    }

    public static async Task RespondAsync(
        HttpListenerContext context,
        string html,
        string contentType = "text/html; charset=utf-8"
    )
    {
        var page = Encoding.UTF8.GetBytes(html);
        context.Response.ContentType = contentType;
        context.Response.ContentLength64 = page.Length;
        await context.Response.OutputStream.WriteAsync(page);
        context.Response.Close();
    }

    public static Task<TinySite> StartAsync(
        Func<HttpListenerContext, Task> handler,
        string host = "127.0.0.1",
        IReadOnlyList<string>? extraHosts = null
    )
    {
        // .NET-only: HttpListener cannot bind port 0, so take a free port and try again when another test takes it first.
        for (var attempt = 0; ; attempt++)
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var url = "http://" + host + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
            var listener = new HttpListener();
            listener.Prefixes.Add(url);
            foreach (var extra in extraHosts ?? [])
            {
                listener.Prefixes.Add(
                    "http://" + extra + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/"
                );
            }

            try
            {
                listener.Start();
            }
            catch (HttpListenerException)
            {
                listener.Close();
                if (attempt >= 5)
                {
                    throw;
                }

                continue;
            }

            var site = new TinySite(listener, url, handler);
            _ = Task.Run(() => site.ListenAsync(site._stop.Token));
            return Task.FromResult(site);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().WaitAsync(cancellationToken);
            }
            catch (Exception)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(context), CancellationToken.None);
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            await _handler(context);
        }
        catch (Exception)
        {
            context.Response.Abort();
        }
    }
}
