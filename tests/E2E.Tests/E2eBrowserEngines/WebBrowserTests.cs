// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Helpers;
using Microsoft.Playwright;

namespace E2E.Tests.E2eBrowserEngines;

/// <summary>
/// Upstream's <c>describe.each(['firefox', 'webkit'])('web({ browser: %j })')</c> of
/// <c>packages/web/tests/integration/e2e-browser-engines.test.ts</c>. The port runs both browsers through Playwright, not through
/// <c>e2e-browser</c>; without Playwright's build a test returns at once, as upstream's <c>it.skipIf(!ready)</c> skips it.
/// <c>has its pinned build installed where the run requires it</c> is about the <c>e2e-browser</c> builds and has no counterpart.
/// </summary>
// Runs alone: one test sets TMPDIR for the whole process.
[Collection(Store.ProcessEnvironment.Name)]
public sealed class WebBrowserTests
{
    private const string Page = """
        <!doctype html><title>Orders</title>
        <style>body { margin: 0; background: rgb(0, 128, 0) }</style>
        <h1>Orders</h1>
        <label>Name <input id="name"></label>
        <button onclick="greeting.textContent = 'Hello ' + document.getElementById('name').value">Greet</button>
        <button onclick="fetch('/api/total').then((r) => r.json()).then(({ total }) => { sum.textContent = 'Total ' + total; })">Load total</button>
        <a href="/report" download>Export</a>
        <label>Folder <input id="folder" type="file" webkitdirectory></label>
        <button onclick="document.getElementById('folder').click()">Pick folder</button>
        <p id="greeting"></p><p id="sum"></p>
        """;

    /// <summary>
    /// Partial: upstream also reads the <c>e2e-browser</c> build's raw CDP (<c>surfaceOf</c>), which Playwright's Firefox and WebKit do not
    /// speak.
    /// </summary>
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Partial_drives_the_page_its_cookies_network_downloads_and_raw_CDP_on_the_pinned_build(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        var metadata = Assert.IsType<WebMetadata>(web.Metadata);
        Assert.Equal(browser, metadata.Browser);
        Assert.Matches(@"^\d+\.\d+", metadata.Version);

        await web.GotoAsync("/");
        Assert.Contains("Load total", await screen.TreeAsync(), StringComparison.Ordinal);
        await screen.GetByRole("textbox", new() { Name = "Name" }).FillAsync("Ada");
        await screen.GetByRole("button", new() { Name = "Greet" }).ClickAsync();
        await PollAsync(web, "() => document.getElementById('greeting').textContent", "Hello Ada");

        await web.RouteAsync("**/api/total", route =>
            route.FulfillAsync(new RouteFulfillResponse { Json = new { total = 42 } })
        );
        await screen.GetByRole("button", new() { Name = "Load total" }).TapAsync();
        await PollAsync(web, "() => document.getElementById('sum').textContent", "Total 42");

        await web.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "session",
                Value = "ada",
                Url = "/",
            },
        ]);
        var cookie = Assert.Single(await web.CookiesAsync());
        Assert.Equal(("session", "ada"), (cookie.Name, cookie.Value));
        Assert.Equal(
            "session=ada",
            await web.EvaluateAsync<string>("() => fetch('/echo').then((response) => response.text())")
        );

        var image = ImageOps.DecodePng(await File.ReadAllBytesAsync(await screen.ScreenshotAsync()));
        Assert.Equal((1280, 720), (image.Width, image.Height));
        var pixel = image.Data.AsSpan(((700 * image.Width) + 1_200) * 4, 4).ToArray();
        Assert.Equal(new byte[] { 0, 128, 0, 255 }, pixel);

        var download = await web.WaitForDownloadAsync(() =>
            screen.GetByRole("link", new() { Name = "Export" }).ClickAsync()
        );
        Assert.Equal("report.csv", download.SuggestedFilename);
        Assert.Equal("a,b", await File.ReadAllTextAsync(download.Path));

        await web.EvaluateAsync<object>(
            """
            () => {
              document.body.innerHTML = '<select multiple><option>Open</option><optgroup hidden><option>Closed</option></optgroup></select>';
              const host = document.body.appendChild(document.createElement('div'));
              host.attachShadow({ mode: 'closed' }).innerHTML = '<button>Inside</button>';
              window.Map = 1;
            }
            """
        );
        Assert.Equal(1, await screen.GetByRole("button", new() { Name = "Inside" }).CountAsync());
        var options = web.Locator("option");
        Assert.Equal(2, await options.CountAsync());
        Assert.True(await options.First().IsVisibleAsync());
        Assert.True(await options.Last().IsHiddenAsync());

        await web.EvaluateAsync<object>(
            """
            () => {
              document.open();
              document.write('<div id="host"></div><button onclick="window.open(\'/popup\')">Open popup</button>');
              document.close();
              document.getElementById('host').attachShadow({ mode: 'closed' }).innerHTML = '<button>Rewritten</button>';
              return null;
            }
            """
        );
        Assert.Equal(1, await screen.GetByRole("button", new() { Name = "Rewritten" }).CountAsync());

        var popup = await web.WaitForScreenAsync(() =>
            screen.GetByRole("button", new() { Name = "Open popup" }).ClickAsync()
        );
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (await popup.GetByTestId("ready").CountAsync() != 1 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.Equal(1, await popup.GetByTestId("ready").CountAsync());
        Assert.Equal(1, await popup.GetByRole("button", new() { Name = "Popup pay" }).CountAsync());
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Uploads_a_folder_with_relative_paths_through_the_input_and_its_chooser(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        var root = Directory.CreateTempSubdirectory("e2e-folder-").FullName;
        try
        {
            var folder = Path.Combine(root, "site");
            Directory.CreateDirectory(Path.Combine(folder, "assets"));
            await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), "home");
            await File.WriteAllBytesAsync(Path.Combine(folder, "assets", "logo.bin"), [0, 128, 255]);
            using var site = await StartSiteAsync();
            await using var client = await LaunchAsync(browser, site.Url);
            var screen = client.Screen;
            var web = Assert.IsType<WebContext>(client);
            foreach (
                var control in new[]
                {
                    screen.GetByLabel("Folder"),
                    screen.GetByRole("button", new() { Name = "Pick folder" }),
                }
            )
            {
                await web.GotoAsync("/");
                await web.EvaluateAsync<object>(
                    """
                    () => {
                      const input = document.querySelector('#folder');
                      const from = Array.from;
                      Array.from = new Proxy(from, {
                        apply(target, receiver, args) {
                          if (args[0] instanceof FileList) throw new Error('Unexpected FileList');
                          return Reflect.apply(target, receiver, args);
                        },
                      });
                      input.addEventListener('input', () => { document.title = 'input'; });
                      input.addEventListener('change', () => {
                        Array.from = from;
                        document.title += ' ' + Array.from(input.files, (file) => file.webkitRelativePath).join(' ');
                      });
                      return null;
                    }
                    """
                );
                await control.SetInputFilesAsync(folder);
                await web.EvaluateAsync<int>(
                    "() => Array.from({ length: 300 }, () => Array.from({ length: 20_000 }, (_, index) => ({ index })).length).length"
                );
                Assert.Equal(
                    """[["site/assets/logo.bin",[0,128,255]],["site/index.html",[104,111,109,101]]]""",
                    await web.EvaluateAsync<string>(
                        """
                        async () => JSON.stringify((await Promise.all(Array.from(document.querySelector('#folder').files, async (file) =>
                          [file.webkitRelativePath, [...new Uint8Array(await file.arrayBuffer())]]))))
                        """
                    )
                );
                Assert.Equal("input site/assets/logo.bin site/index.html", await web.TitleAsync());
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Presses_editing_keys_that_change_nothing_and_the_same_keys_where_they_edit(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await client.Screen.NavigateAsync("/");
        var field = screen.GetByRole("textbox", new() { Name = "Name" });
        async Task<string?> PressAsync(params string[] keys)
        {
            foreach (var key in keys)
            {
                await field.PressAsync(key);
            }

            return await web.EvaluateAsync<string>(
                """
                () => {
                  const { value, selectionStart, selectionEnd } = document.querySelector('#name');
                  return JSON.stringify([value, selectionStart, selectionEnd]);
                }
                """
            );
        }

        Assert.Equal("""["",0,0]""", await PressAsync("ArrowLeft", "Backspace", "Delete"));
        await field.FillAsync("abc");
        Assert.Equal(
            """["abc",0,0]""",
            await PressAsync("ArrowLeft", "ArrowLeft", "ArrowLeft", "ArrowLeft", "Backspace")
        );
        Assert.Equal("""["bc",2,2]""", await PressAsync("Delete", "ArrowRight", "ArrowRight", "ArrowRight", "Delete"));
        Assert.Equal("""["b",0,1]""", await PressAsync("Backspace", "Shift+ArrowLeft"));
    }

    // Upstream first waits for Chromium's Log.entryAdded over raw CDP, which Playwright's Firefox and WebKit do not speak; the poll for the
    // three events is the wait here.
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Logs_a_failed_request_as_a_network_event_not_as_console_output_of_the_page(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        var events = new ConcurrentQueue<SessionEvent>();
        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url, onEvent: events.Enqueue);
        var web = Assert.IsType<WebContext>(client);
        await client.Screen.NavigateAsync("/");
        await web.EvaluateAsync<object>(
            """
            async () => {
              await fetch('/teapot');
              console.error('no coffee');
              setTimeout(() => { throw new RangeError('no cups'); }, 0);
              return null;
            }
            """
        );
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (
            !(
                events.OfType<SessionEvent.Network>().Any()
                && events.OfType<SessionEvent.Console>().Any()
                && events.OfType<SessionEvent.PageError>().Any()
            )
            && DateTime.UtcNow < deadline
        )
        {
            await Task.Delay(25);
        }

        Assert.NotEmpty(events.OfType<SessionEvent.PageError>());
        var network = Assert.Single(events.OfType<SessionEvent.Network>());
        Assert.Equal((418, site.Url.TrimEnd('/') + "/teapot"), (network.Status, network.Url));
        var console = Assert.Single(events.OfType<SessionEvent.Console>());
        Assert.Equal((AppLogLevel.Error, "no coffee"), (console.Level, console.Text));
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Returns_from_an_evaluate_that_navigates_the_page(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url);
        var web = Assert.IsType<WebContext>(client);
        for (var round = 0; round < 10; round++)
        {
            await client.Screen.NavigateAsync("/");
            await web.EvaluateAsync<object>(
                "(target) => { window.location.href = target; }",
                $"{site.Url.TrimEnd('/')}/echo?{round}"
            );
            await web.WaitForURLAsync($"**/echo?{round}");
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_the_tree_of_the_document_a_navigation_commits_while_the_old_one_unloads(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        var hidden = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var site = await TinySite.StartAsync(context =>
        {
            switch (context.Request.Url!.AbsolutePath)
            {
                case "/hiding":
                    return TinySite.RespondAsync(
                        context,
                        "<!doctype html><h1>Leaving</h1><script>addEventListener('pagehide', () => { navigator.sendBeacon('/hidden'); const end = Date.now() + 2000; while (Date.now() < end); });</script>"
                    );
                case "/hidden":
                    hidden.TrySetResult();
                    context.Response.Close();
                    return Task.CompletedTask;
                case "/moved":
                    return TinySite.RespondAsync(context, "<!doctype html><h1>Moved</h1>");
                default:
                    return TinySite.RespondAsync(context, Page);
            }
        });
        await using var client = await LaunchAsync(browser, site.Url);
        var web = Assert.IsType<WebContext>(client);
        await client.Screen.NavigateAsync("/hiding");
        await web.EvaluateAsync<object>("() => { window.location.href = \"/moved\"; }");
        await hidden.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("Moved", await client.Screen.TreeAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Opens_the_page_when_TMPDIR_is_a_relative_path(BrowserName browser)
    {
        if (OperatingSystem.IsWindows() || !await InstalledAsync(browser))
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-relative-tmp-").FullName;
        try
        {
            using var relative = Store.ProcessEnvironment.Set(
                "TMPDIR",
                Path.GetRelativePath(Directory.GetCurrentDirectory(), directory)
            );
            using var site = await StartSiteAsync();
            await using var client = await LaunchAsync(browser, site.Url);
            await client.Screen.NavigateAsync("/");
            Assert.Contains("Load total", await client.Screen.TreeAsync(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Says_why_an_app_did_not_open_nothing_listens_there_or_its_certificate_is_not_trusted(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var secure = SelfSignedServer.Start();
        var closedPort = FreePort();
        await using var down = await LaunchAsync(browser, $"http://127.0.0.1:{closedPort}");
        var unreachable = await Assert.ThrowsAsync<EngineException>(() => down.App.OpenAsync());
        Assert.Equal("APP_UNREACHABLE", unreachable.Code);
        Assert.Matches("ECONNREFUSED|ERR_CONNECTION_REFUSED", unreachable.Message);
        await using var untrusted = await LaunchAsync(browser, $"https://127.0.0.1:{secure.Port}");
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() => untrusted.App.OpenAsync());
        Assert.Equal("ACTION_FAILED", refused.Code);
        Assert.Matches("DEPTH_ZERO_SELF_SIGNED_CERT|net::ERR_CERT_AUTHORITY_INVALID", refused.Message);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Saves_the_storage_of_an_origin_with_no_open_tab_while_a_service_worker_controls_the_page(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url);
        var web = Assert.IsType<WebContext>(client);
        var other = site.Url.Replace("127.0.0.1", "localhost", StringComparison.Ordinal).TrimEnd('/');
        await web.GotoAsync(other + "/");
        await web.EvaluateAsync<object?>("() => { localStorage.setItem('other', 'kept'); return null; }");
        await web.GotoAsync("/");
        Assert.True(
            await web.EvaluateAsync<bool>(
                """
                async () => {
                  await navigator.serviceWorker.register('/sw.js');
                  await navigator.serviceWorker.ready;
                  if (!navigator.serviceWorker.controller) await new Promise((resolve) => { navigator.serviceWorker.addEventListener('controllerchange', resolve, { once: true }); });
                  return navigator.serviceWorker.controller !== null;
                }
                """
            )
        );
        var saved = await client.Storage.GetAsync();
        Assert.Contains(other, Encoding.UTF8.GetString(await saved.ToArrayAsync()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Tells_the_page_and_the_server_the_same_user_agent_the_one_its_users_know(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        async Task<JsonElement> AgentsAsync(string? userAgent)
        {
            await using var client = await LaunchAsync(browser, site.Url, userAgent);
            var web = Assert.IsType<WebContext>(client);
            await client.Screen.NavigateAsync("/");
            var agents = await web.EvaluateAsync<string>(
                "async () => JSON.stringify([navigator.userAgent, await fetch('/agent').then((response) => response.text()), 'userAgentData' in navigator])"
            );
            return JsonSerializer.Deserialize<JsonElement>(agents!);
        }

        var own = browser == BrowserName.Webkit ? @"Version/[\d.]+ Safari/[\d.]+$" : @"Gecko/\d+ Firefox/[\d.]+$";
        var agents = await AgentsAsync(null);
        Assert.Matches(own, agents[0].GetString()!);
        Assert.Matches(own, agents[1].GetString()!);
        Assert.False(agents[2].GetBoolean());
        agents = await AgentsAsync("Mozilla/5.0 e2e");
        Assert.Equal("""["Mozilla/5.0 e2e","Mozilla/5.0 e2e",false]""", agents.GetRawText());
    }

    // Upstream's it.each has a second row, a page with more pixels than its build paints in one screenshot; Playwright's Firefox and WebKit
    // paint that page, so only the longer side is ported.
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Partial_refuses_CSS_scale_pixels_of_a_page_with_a_longer_side_than_the_browser_paints_in_one_screenshot_with_UNSUPPORTED_CAPABILITY(
        BrowserName browser
    )
    {
        // Playwright's WebKit has no size limit on macOS.
        if (!await InstalledAsync(browser) || (browser == BrowserName.Webkit && OperatingSystem.IsMacOS()))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context =>
            TinySite.RespondAsync(
                context,
                """<!doctype html><body style="margin:0"><div style="height:34000px">Long</div>"""
            )
        );
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url,
            new WebEngineOptions
            {
                Headless = true,
                BrowserName = browser,
                Viewport = new WebViewport(390, 844),
            }
        );

        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(
                new ObserveOptions { Pixels = true, FullPage = true },
                TimeSpan.FromSeconds(30),
                CancellationToken.None
            )
        );
        Assert.Equal(EngineErrorCodes.UnsupportedCapability, refused.Code);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Taps_buttons_inside_a_CSS_zoomed_iframe_and_a_frame_nested_in_it_and_refuses_them_where_an_overlay_in_the_zoomed_frame_covers_them(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await StartSiteAsync();
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await screen.NavigateAsync("/");
        static string Press(string name) => $"onclick=\"top.document.title = '{name}'\"";
        var nested =
            $"<body style=\"margin:0\"><button style=\"position:absolute;left:20px;top:20px;width:80px;height:30px\" {Press("Inner")}>Inner</button>";
        var html =
            $"<body style=\"margin:0\"><button style=\"position:absolute;left:5px;top:5px;width:80px;height:30px\" {Press("Go")}>Go</button>"
            + $"<div class=\"cover\" hidden style=\"position:absolute;left:35px;top:5px;width:20px;height:30px\" {Press("covered")}></div>"
            + $"<iframe srcdoc=\"{nested.Replace("\"", "&quot;", StringComparison.Ordinal)}\" style=\"position:absolute;left:60px;top:120px;width:200px;height:100px;border:0\"></iframe>"
            + $"<div class=\"cover\" hidden style=\"position:absolute;left:100px;top:140px;width:40px;height:30px\" {Press("covered")}></div>";
        await web.EvaluateAsync<object>(
            """
            (html) => {
              const frame = document.body.appendChild(document.createElement('iframe'));
              frame.style.cssText = 'zoom:1.5;width:400px;height:300px;border:0';
              frame.srcdoc = html;
              return null;
            }
            """,
            html
        );
        var zoomed = screen.Members<WebScreenMembers>().FrameLocator("iframe");
        var buttons = new[]
        {
            ("Go", zoomed.GetByRole("button", "Go")),
            ("Inner", zoomed.FrameLocator("iframe").GetByRole("button", "Inner")),
        };
        foreach (var (name, button) in buttons)
        {
            await button.TapAsync();
            Assert.Equal(name, await web.EvaluateAsync<string>("() => document.title"));
        }

        await web.EvaluateAsync<object>(
            """
            () => {
              document.title = '';
              for (const cover of document.querySelector('iframe').contentDocument.querySelectorAll('.cover')) cover.hidden = false;
              return null;
            }
            """
        );
        foreach (var (_, button) in buttons)
        {
            var refused = await Assert.ThrowsAsync<TestException>(() =>
                button.TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(2) })
            );
            Assert.Equal("ACTION_FAILED", refused.Code);
        }

        Assert.Equal("", await web.EvaluateAsync<string>("() => document.title"));
    }

    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        return File.Exists((name == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit).ExecutablePath);
    }

    private static Task<Context> LaunchAsync(
        BrowserName browser,
        string url,
        string? userAgent = null,
        Action<SessionEvent>? onEvent = null
    ) =>
        Launch.LaunchAsync(
            WebEngine.Create(
                new WebEngineOptions
                {
                    Headless = true,
                    BrowserName = browser,
                    UserAgent = userAgent,
                }
            ),
            new LaunchOptions
            {
                App = new LaunchApp { Url = url },
                OnEvent = onEvent,
            }
        );

    // A port nothing listens on: bound once and closed, as upstream's `closed` server.
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task PollAsync(WebContext web, string expression, string expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (await web.EvaluateAsync<string>(expression) != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.Equal(expected, await web.EvaluateAsync<string>(expression));
    }

    private static Task<TinySite> StartSiteAsync() =>
        TinySite.StartAsync(async context =>
        {
            var response = context.Response;
            var path = context.Request.Url!.AbsolutePath;
            var body = path switch
            {
                "/api/total" => """{"total":1}""",
                "/report" => "a,b",
                "/popup" =>
                    """<!doctype html><div id="host"></div><script>host.attachShadow({ mode: 'closed' }).innerHTML = '<button>Popup pay</button>'</script><p id="ready" data-testid="ready"></p>""",
                "/echo" => context.Request.Headers["cookie"] ?? "",
                "/agent" => context.Request.Headers["user-agent"] ?? "",
                _ => null,
            };
            if (path == "/sw.js")
            {
                response.ContentType = "text/javascript";
                var worker = "addEventListener('activate', (event) => event.waitUntil(clients.claim()));"u8.ToArray();
                response.ContentLength64 = worker.Length;
                await response.OutputStream.WriteAsync(worker);
                response.Close();
                return;
            }

            if (path == "/teapot")
            {
                response.StatusCode = 418;
                response.Close();
                return;
            }

            if (body is null)
            {
                await TinySite.RespondAsync(context, Page);
                return;
            }

            if (path == "/report")
            {
                response.Headers.Add("content-disposition", "attachment; filename=\"report.csv\"");
            }

            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes);
            response.Close();
        });
}
