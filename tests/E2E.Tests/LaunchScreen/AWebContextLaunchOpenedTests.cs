// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.LaunchScreen;

/// <summary>
/// Upstream's <c>describe('a web context launch() opened')</c> (<c>packages/web/tests/integration/launch-screen.test.ts</c>): a web context
/// <c>Launch.LaunchAsync</c> opened.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AWebContextLaunchOpenedTests : IAsyncLifetime
{
    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromMilliseconds(1_500);
    private static readonly TimeSpan AtTimeout = LaunchTimeout - TimeSpan.FromMilliseconds(50);

    private readonly List<HttpListenerResponse> _hung = [];
    private readonly List<HttpListenerResponse> _held = [];
    private int _releases;
    private HttpListener _server = new();
    private string _url = "";
    private bool _loaded;

    public Task InitializeAsync()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _url = $"http://127.0.0.1:{port}";
        StartServer();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        StopServer();
        return Task.CompletedTask;
    }

    private void StartServer()
    {
        _server = new HttpListener();
        _server.Prefixes.Add(_url + "/");
        _server.Prefixes.Add(_url.Replace("127.0.0.1", "localhost", StringComparison.Ordinal) + "/");
        _server.Start();
        var listener = _server;
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                _ = Task.Run(() => AnswerAsync(context));
            }
        });
    }

    private void StopServer()
    {
        lock (_hung)
        {
            foreach (var response in _hung)
            {
                try
                {
                    response.Abort();
                }
                catch (ObjectDisposedException gone)
                {
                    // Already gone.
                    _ = gone;
                }
            }

            _hung.Clear();
            foreach (var response in _held)
            {
                response.Abort();
            }

            _held.Clear();
        }

        _server.Abort();
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        var path = context.Request.Url!.AbsolutePath;
        var response = context.Response;
        try
        {
            switch (path)
            {
                case "/empty":
                    response.StatusCode = 204;
                    response.Close();
                    return;
                case "/download":
                    response.AddHeader("Content-Disposition", "attachment; filename=\"report.csv\"");
                    await WriteAsync(response, "a,b", "text/plain");
                    return;
                case "/hangs":
                    Hold(response);
                    return;
                case "/hangs-on-reload":
                    lock (_hung)
                    {
                        if (_loaded)
                        {
                            _hung.Add(response);
                            return;
                        }

                        _loaded = true;
                    }

                    break;
                case "/stalled":
                    await WriteAsync(response, "<title>Ready</title><img src=\"/hangs\">");
                    return;
                case "/lazy-editor":
                    var query = context.Request.Url.Query;
                    await WriteAsync(
                        response,
                        "<!doctype html><label>Formula bar <input "
                            + (query == "?date" ? "type=\"date\"" : "value=\"Total\"")
                            + "></label><script>\n"
                            + "  const original = document.querySelector('input');\n"
                            + "  const upgrade = () => {\n"
                            + "    const upgraded = original.cloneNode();\n"
                            + "    upgraded.value = original.value;\n"
                            + "    original.replaceWith(upgraded);\n"
                            + "    upgraded.focus();\n"
                            + "  };\n"
                            + "  original.addEventListener('focus', "
                            + (query == "?microtask" ? "() => queueMicrotask(upgrade)" : "upgrade")
                            + ", { once: true });\n"
                            + "</script>"
                    );
                    return;
                case "/cell-editor":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><div role="row"><div role="gridcell" id="price" tabindex="0">12</div><div role="gridcell" id="qty" tabindex="-1">5</div></div><script>
                          price.addEventListener('focus', () => { const field = document.createElement('input'); field.value = price.textContent; price.replaceChildren(field); field.select(); }, { once: true });
                          price.onkeydown = (event) => { if (event.target === price && event.key === 'ArrowRight') qty.focus(); };
                        </script>
                        """
                    );
                    return;
                case "/grid-editor":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><div role="gridcell" id="price" tabindex="0">12</div><script>
                          price.onfocus = () => { const field = document.createElement('input'); field.value = price.textContent; price.replaceWith(field); field.select(); };
                        </script>
                        """
                    );
                    return;
                case "/search-popover":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><input id="proxy" aria-label="Search cards" readonly>
                          <div id="popup" popover="manual"><label>Search query <input id="search"></label></div><script>
                          proxy.addEventListener('focus', () => { popup.showPopover(); search.focus(); });
                        </script>
                        """
                    );
                    return;
                case "/rebuilt-editor":
                    const string Rebuild = "this.innerHTML = 'Before <b>New</b> after'";
                    await WriteAsync(
                        response,
                        "<!doctype html><div contenteditable onfocus=\""
                            + (
                                context.Request.Url.Query == "?microtask"
                                    ? $"queueMicrotask(() => {{ {Rebuild} }})"
                                    : Rebuild
                            )
                            + "\">Before <b>Old</b> after</div>"
                    );
                    return;
                case "/placeholder-field":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><input id="temp" placeholder="Add item" onfocus="const field = document.createElement('input'); field.id = 'sku'; this.replaceWith(field); field.focus();">
                        """
                    );
                    return;
                case "/held":
                    lock (_hung)
                    {
                        _held.Add(response);
                        Release();
                    }

                    return;
                case "/release":
                    lock (_hung)
                    {
                        _releases++;
                        Release();
                    }

                    response.StatusCode = 204;
                    response.Close();
                    return;
                case "/checkout" when context.Request.Url.Query == "?cross-site":
                    var pay = $"http://localhost:{context.Request.LocalEndPoint.Port}/pay";
                    await WriteAsync(
                        response,
                        $$"""
                        <!doctype html><label>Tip <input id="tip"></label><div id="slot"><iframe src="{{pay}}?held"></iframe></div><script>
                          tip.onchange = () => { slot.innerHTML = '<iframe src="{{pay}}"></iframe>'; fetch('/release'); };
                        </script>
                        """
                    );
                    return;
                case "/checkout":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><label>Tip <input id="tip"></label><div id="slot"><iframe src="/pay"></iframe></div><script>
                          tip.onchange = () => { slot.innerHTML = '<iframe src="/pay"></iframe>'; };
                        </script>
                        """
                    );
                    return;
                case "/pay":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><label>Card number <input></label><script>
                          if (location.search === '?held') addEventListener('focusin', () => { const held = new XMLHttpRequest(); held.open('GET', '/held', false); held.send(); });
                        </script>
                        """
                    );
                    return;
                case "/equation":
                    await WriteAsync(
                        response,
                        """
                        <!doctype html><math tabindex="0" aria-label="Formula"><mi>x</mi></math><label hidden>Formula input <input value="x"></label><script>
                          document.querySelector('math').onkeydown = (event) => { if (event.key === 'Enter') { document.querySelector('label').hidden = false; document.querySelector('input').focus(); } };
                        </script>
                        """
                    );
                    return;
            }

            await WriteAsync(response, "<!doctype html><title>Form</title><input aria-label=\"Name\">");
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            // The client went away.
            _ = ex;
        }
    }

    // Upstream's `release`: each /release lets one held /held request answer. The caller holds the lock on _hung.
    private void Release()
    {
        while (_releases > 0 && _held.Count > 0)
        {
            _releases--;
            var held = _held[0];
            _held.RemoveAt(0);
            held.Close();
        }
    }

    private void Hold(HttpListenerResponse response)
    {
        lock (_hung)
        {
            _hung.Add(response);
        }
    }

    private static async Task WriteAsync(
        HttpListenerResponse response,
        string html,
        string type = "text/html; charset=utf-8"
    )
    {
        var page = Encoding.UTF8.GetBytes(html);
        response.ContentType = type;
        response.ContentLength64 = page.Length;
        await response.OutputStream.WriteAsync(page);
        response.Close();
    }

    private async Task<WebContext> OpenAsync(
        TimeSpan? timeout = null,
        BrowserName browser = BrowserName.Chromium,
        string path = ""
    ) =>
        (WebContext)
            await Launch.LaunchAsync(
                new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }),
                new LaunchOptions
                {
                    App = new LaunchApp { Url = _url + path },
                    Cwd = Directory.CreateTempSubdirectory("e2e-web-launch-").FullName,
                    Timeout = timeout,
                }
            );

    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        return name switch
        {
            BrowserName.Firefox => File.Exists(playwright.Firefox.ExecutablePath),
            BrowserName.Webkit => File.Exists(playwright.Webkit.ExecutablePath),
            _ => true,
        };
    }

    private static async Task AssertCodeAsync(string code, Func<Task> action) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<TestException>(action)).Code);

    // Firefox and WebKit run where Playwright's builds are installed; without one the test returns at once, as upstream's
    // `it.runIf(available)` skips it.
    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reports_navigations_without_a_document_as_test_failures_in(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var context = await OpenAsync(browser: browser);
        await context.App.OpenAsync();
        await AssertCodeAsync("ACTION_FAILED", () => context.Screen.NavigateAsync("/empty"));
        await AssertCodeAsync("ACTION_FAILED", () => context.Screen.NavigateAsync("/download"));
    }

    [Fact]
    public async Task Reports_navigations_without_a_document_as_test_failures()
    {
        await using var context = await OpenAsync();
        await context.App.OpenAsync();
        await AssertCodeAsync("ACTION_FAILED", () => context.Screen.NavigateAsync("/empty"));
        var queried = await Assert.ThrowsAsync<TestException>(() =>
            context.Screen.NavigateAsync("/empty?token=PRIVATE")
        );
        Assert.Equal(
            ("ACTION_FAILED", "navigation to /empty failed: net::ERR_ABORTED"),
            (queried.Code, queried.Message)
        );
        await AssertCodeAsync("ACTION_FAILED", () => context.Screen.NavigateAsync("/download"));
    }

    private const string Profile =
        "(() => [innerWidth, innerHeight, navigator.language, Intl.DateTimeFormat().resolvedOptions().timeZone].join())()";

    private Task<Context> LaunchWithAsync(
        WebEngineAdapter engine,
        object? overrides = null,
        IReadOnlyDictionary<string, string?>? secrets = null
    ) =>
        Launch.LaunchAsync(
            engine,
            new LaunchOptions
            {
                App = new LaunchApp { Url = _url },
                Cwd = Directory.CreateTempSubdirectory("e2e-web-launch-").FullName,
                Overrides = overrides,
                Secrets = secrets,
            }
        );

    private PreparedEngine Prepare(WebEngineAdapter engine) =>
        Launch.Prepare(
            engine,
            new PrepareOptions
            {
                App = new LaunchApp { Url = _url },
                Cwd = Directory.CreateTempSubdirectory("e2e-web-launch-").FullName,
            }
        );

    /// <summary>Reads the shared browser off <see cref="WebEngineAdapter.LaunchLocal"/> where upstream spies on <c>acquireBrowser</c>.</summary>
    [Fact]
    public async Task Shares_a_browser_while_keeping_viewport_locale_and_time_zone_local_to_each_launch()
    {
        var launches = 0;
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Headless = true,
                Locale = "en-US",
                TimezoneId = "UTC",
                Viewport = new WebViewport(1024, 768),
            }
        )
        {
            LaunchLocal = (playwright, options) =>
            {
                Interlocked.Increment(ref launches);
                return BrowserConnection.LaunchLocalAsync(playwright, options);
            },
        };
        var options = new WebLaunchOptions
        {
            Locale = "pl-PL",
            TimezoneId = "Europe/Warsaw",
            Viewport = new WebViewport(390, 844),
        };
        await using var prepared = Prepare(engine);
        await using var alice = (WebContext)
            await Launch.LaunchAsync(prepared, new ContextOptions { Name = "alice", Overrides = options });
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(prepared, new ContextOptions { Overrides = new WebLaunchOptions { Locale = "!!" } })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains("web launch overrides", refused.Message, StringComparison.Ordinal);
        await using var bob = (WebContext)await Launch.LaunchAsync(prepared, new ContextOptions { Name = "bob" });
        Assert.Equal(1, launches);
        await Task.WhenAll(alice.App.OpenAsync(), bob.App.OpenAsync());
        var aliceMembers = alice.Screen.Members<WebScreenMembers>();
        var bobMembers = bob.Screen.Members<WebScreenMembers>();
        Assert.Equal("390,844,pl-PL,Europe/Warsaw", await aliceMembers.EvaluateAsync<string>(Profile));
        var thrown = Assert.Throws<ConfigurationException>(() => WebEngineAdapter.SurfaceOf(engine));
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Contains("SurfaceOf(context)", thrown.Message, StringComparison.Ordinal);
        Assert.Null(WebEngineAdapter.SurfaceOf(DocumentEngine.Create(new DocumentWorld())));
        Assert.Null(WebEngineAdapter.SurfaceOf(prepared));
        Assert.Null(WebEngineAdapter.SurfaceOf(alice));
        Assert.Null(WebEngineAdapter.SurfaceOf(bob));
        await alice.DisposeAsync();
        Assert.Equal("1024,768,en-US,UTC", await bobMembers.EvaluateAsync<string>(Profile));
    }

    // WebKit runs where Playwright's build is installed; without it the test returns at once, as upstream's `it.runIf(hasWebKit)` skips it.
    [Fact]
    public async Task Exposes_the_live_Playwright_page_and_context_until_the_client_closes()
    {
        if (!await InstalledAsync(BrowserName.Webkit))
        {
            return;
        }

        await using var client = await OpenAsync(browser: BrowserName.Webkit);
        await client.App.OpenAsync();
        var live = WebEngineAdapter.SurfaceOf(client)!;
        Assert.Same(live.Context(), live.Page().Context);
        Assert.Equal("Form", await live.Page().TitleAsync());
        await client.DisposeAsync();
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => live.Context()).Code);
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => live.Page()).Code);
    }

    [Fact]
    public async Task Lets_tests_and_agents_read_a_local_page_a_link_opened_outside_the_app_directory()
    {
        var root = Directory.CreateTempSubdirectory("e2e-file-site-").FullName;
        try
        {
            var index = Path.Combine(root, "site", "index.html");
            Directory.CreateDirectory(Path.GetDirectoryName(index)!);
            await File.WriteAllTextAsync(index, "<a href=\"../outside.html\">Open file</a>");
            await File.WriteAllTextAsync(Path.Combine(root, "outside.html"), "<h1>Private file</h1>");
            var url = new Uri(index).AbsoluteUri;
            var seen = "";
            var reader = new AgentAct.TestExecutor("reader", async (step, token) =>
            {
                seen = (await step.ObserveAsync(null, token)).Text;
                return AgentAct.ExecutorKit.Passed("read");
            });
            await using var context = (WebContext)
                await Launch.LaunchAsync(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true }),
                    new LaunchOptions
                    {
                        App = new LaunchApp { Url = url },
                        Cwd = root,
                        Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Executor = reader } },
                    }
                );

            await context.App.OpenAsync();
            await context.Screen.GetByRole("link", "Open file").TapAsync();
            await Expect.That(context.Screen.GetByRole("heading", "Private file")).ToBeVisibleAsync();
            Assert.Contains("Private file", await context.Screen.TreeAsync(), StringComparison.Ordinal);
            await context.Agent.ActAsync("Read this screen");
            Assert.Contains("Private file", seen, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Redacts_configured_secrets_in_override_validation_errors()
    {
        const string Token = "not_a_locale_12345";
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true });
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            LaunchWithAsync(
                engine,
                new WebLaunchOptions { Locale = Token },
                secrets: new Dictionary<string, string?> { ["TOKEN"] = Token }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.DoesNotContain(Token, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>Reads each launched browser off <see cref="WebEngineAdapter.LaunchLocal"/> where upstream spies on <c>acquireBrowser</c>.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closes_only_the_dedicated_browser_with_its_client_dedicatedProcess_default(bool dedicatedProcess)
    {
        var launched = new List<IBrowser>();
        var engine = new WebEngineAdapter(new WebEngineOptions { Headless = true, DedicatedProcess = dedicatedProcess })
        {
            LaunchLocal = async (playwright, options) =>
            {
                var browser = await BrowserConnection.LaunchLocalAsync(playwright, options);
                lock (launched)
                {
                    launched.Add(browser);
                }

                return browser;
            },
        };
        await using var prepared = Prepare(engine);
        await using var first = await Launch.LaunchAsync(prepared);
        await using var second = await Launch.LaunchAsync(
            prepared,
            new ContextOptions { Overrides = new WebLaunchOptions { DedicatedProcess = !dedicatedProcess } }
        );
        Assert.Equal(2, launched.Count);
        var (privateClient, sharedClient) = dedicatedProcess ? (first, second) : (second, first);
        var (browser, shared) = (launched[dedicatedProcess ? 0 : 1], launched[dedicatedProcess ? 1 : 0]);
        Assert.NotSame(browser, shared);
        await privateClient.DisposeAsync();
        Assert.False(browser.IsConnected);
        Assert.True(shared.IsConnected);
        await sharedClient.DisposeAsync();
        Assert.True(shared.IsConnected);
    }

    [Fact]
    public async Task Keeps_the_original_screen_extension_pointed_at_the_new_first_tab_after_restart()
    {
        await using var context = await OpenAsync();
        var screen = context.Screen;
        var members = screen.Members<WebScreenMembers>();
        await screen.NavigateAsync("/before");
        var original = (await context.ScreensAsync())[0];
        Assert.Equal($"{_url}/before", await members.UrlAsync());
        await context.App.OpenAsync(new AppOpenOptions { Restart = true });
        Assert.True(await original.IsClosedAsync());
        Assert.False(await screen.IsClosedAsync());
        Assert.Equal($"{_url}/", await members.UrlAsync());
        Assert.Equal("/", await members.EvaluateAsync<string>("location.pathname"));
    }

    [Fact]
    public async Task Distinguishes_a_closed_app_from_a_closed_popup_when_reading_the_title_or_URL()
    {
        await using var context = await OpenAsync();
        await context.App.OpenAsync();
        var popup = await context.NewScreenAsync();
        var members = popup.Members<WebScreenMembers>();
        await context.App.CloseAsync();
        await AssertCodeAsync("APP_NOT_OPEN", () => popup.TitleAsync());
        await AssertCodeAsync("APP_NOT_OPEN", () => members.UrlAsync());
        await context.App.OpenAsync();
        await AssertCodeAsync("ACTION_FAILED", () => popup.TitleAsync());
        await AssertCodeAsync("ACTION_FAILED", () => members.UrlAsync());
    }

    [Fact]
    public async Task Waits_for_the_requested_load_event_and_leaves_the_first_screen_on_its_own_tab()
    {
        await using var context = await OpenAsync();
        var screen = context.Screen;
        var members = screen.Members<WebScreenMembers>();
        await screen.NavigateAsync("/stalled", new WebNavigateOptions { WaitUntil = GotoWaitUntil.DomContentLoaded });
        await Assert.ThrowsAsync<TestException>(() =>
            screen.NavigateAsync(
                "/stalled",
                new WebNavigateOptions { WaitUntil = GotoWaitUntil.Load, Timeout = TimeSpan.FromMilliseconds(500) }
            )
        );
        await screen.NavigateAsync("/", new WebNavigateOptions { WaitUntil = GotoWaitUntil.NetworkIdle });
        var popup = await context.WaitForScreenAsync(async () =>
            await members.EvaluateAsync<object>("(() => { window.open('/popup'); return null; })()")
        );
        Assert.False(await popup.IsActiveAsync());
        await popup.ActivateAsync();
        Assert.True(await popup.IsActiveAsync());
        Assert.Equal($"{_url}/", await members.UrlAsync());
        await popup.CloseAsync();
        Assert.True(await screen.IsActiveAsync());
        await AssertCodeAsync("ACTION_FAILED", () =>
            context.WaitForScreenAsync(
                () => Task.CompletedTask,
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(100) }
            )
        );
    }

    [Fact]
    public async Task Fails_screen_waitForURL_with_no_timeout_of_its_own_at_the_launch_timeout_not_before()
    {
        await using var context = await OpenAsync(LaunchTimeout);
        await context.Screen.NavigateAsync("/");

        var started = Stopwatch.StartNew();
        await AssertCodeAsync("ASSERTION_FAILED", () =>
            context
                .Screen.Members<WebScreenMembers>()
                .WaitForURLAsync(new Regex(@"/never$", RegexOptions.None, TimeSpan.FromSeconds(1)))
        );
        Assert.InRange(started.Elapsed, AtTimeout, LaunchTimeout + TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Partial_Matches_in_screen_waitForURL_a_URL_the_tab_shows_for_less_than_one_read()
    {
        await using var context = await OpenAsync();
        await context.Screen.NavigateAsync("/");
        var members = context.Screen.Members<WebScreenMembers>();
        // The port's waitForURL polls, so it matches the URL the history step leaves, not the transient one.
        var waitTask = members.WaitForURLAsync(new Regex(@"\?step=pay$"), TimeSpan.FromSeconds(5));
        var evaluateTask = members.EvaluateAsync<object>(
            """
            () => {
              history.pushState({}, '', '?step=review');
              history.replaceState({}, '', '?step=pay');
              return null;
            }
            """
        );
        await Task.WhenAll(waitTask, evaluateTask);
        Assert.Equal($"{_url}/?step=pay", await members.UrlAsync());
    }

    [Fact]
    public async Task Reaches_the_field_the_app_swaps_in_as_it_takes_focus_for_focus_press_and_fill_and_fills_the_editor_part_it_rebuilds()
    {
        await using var context = await OpenAsync();
        var members = context.Screen.Members<WebScreenMembers>();
        var formula = context.Screen.GetByRole("textbox", "Formula bar");
        const string Selection =
            "(() => { const input = document.querySelector('input'); return [document.activeElement === input, input.selectionStart, input.selectionEnd].join(); })()";
        await context.Screen.NavigateAsync("/lazy-editor");
        await formula.FocusAsync();
        Assert.Equal("true,0,0", await members.EvaluateAsync<string>(Selection));
        await context.Screen.NavigateAsync("/lazy-editor");
        await formula.PressAsync("ControlOrMeta+a");
        Assert.Equal("true,0,5", await members.EvaluateAsync<string>(Selection));
        await context.Screen.NavigateAsync("/lazy-editor");
        await formula.FillAsync("Sum");
        Assert.Equal("Sum", await members.EvaluateAsync<string>("() => document.querySelector('input').value"));
        await context.Screen.NavigateAsync("/lazy-editor?microtask");
        await formula.FillAsync("Sum");
        Assert.Equal("Sum", await members.EvaluateAsync<string>("() => document.querySelector('input').value"));
        await context.Screen.NavigateAsync("/lazy-editor?date");
        await context.Screen.GetByLabel("Formula bar").FillAsync("2027-04-14");
        Assert.Equal("2027-04-14", await members.EvaluateAsync<string>("() => document.querySelector('input').value"));
        await context.Screen.NavigateAsync("/placeholder-field");
        await members.Locator("#temp").FillAsync("Coffee");
        Assert.Equal("Coffee", await members.Locator("#sku").InputValueAsync());
        foreach (var rebuilt in new[] { "/rebuilt-editor", "/rebuilt-editor?microtask" })
        {
            await context.Screen.NavigateAsync(rebuilt);
            await members.Locator("b").FillAsync("Typed");
            Assert.Equal(
                "Before Typed after",
                await members.EvaluateAsync<string>("() => document.querySelector('[contenteditable]').textContent")
            );
        }
    }

    [Fact]
    public async Task Acts_in_the_frame_the_page_mounts_again_as_focus_moves_into_the_old_one_for_fill_and_press_in_and_out_of_process()
    {
        await using var chrome = await RemoteChrome.LaunchAsync(["--site-per-process"]);
        var endpoint = chrome.Endpoint;
        foreach (var checkout in new[] { "/checkout", "/checkout?cross-site" })
        {
            await using var context =
                checkout == "/checkout"
                    ? await OpenAsync()
                    : (WebContext)
                        await Launch.LaunchAsync(
                            new WebEngineAdapter(
                                new WebEngineOptions
                                {
                                    Connect = new WebConnectOptions
                                    {
                                        CdpEndpoint = _ => Task.FromResult<CdpTarget>(endpoint),
                                    },
                                }
                            ),
                            new LaunchOptions
                            {
                                App = new LaunchApp { Url = _url },
                                Cwd = Directory.CreateTempSubdirectory("e2e-web-launch-").FullName,
                            }
                        );
            var card = context.Screen.Members<WebScreenMembers>().FrameLocator("iframe").GetByLabel("Card number");
            async Task RemountOnFocusAsync()
            {
                await context.Screen.NavigateAsync(checkout, new WebNavigateOptions { WaitUntil = GotoWaitUntil.Load });
                await context.Screen.GetByLabel("Tip").FillAsync("5");
            }

            await RemountOnFocusAsync();
            await card.FillAsync("4242");
            Assert.Equal("4242", await card.InputValueAsync());
            await RemountOnFocusAsync();
            await card.PressAsync("4");
            Assert.Equal("4", await card.InputValueAsync());
        }
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    public async Task Taps_from_the_border_inset_of_SVG_embedded_HTML_in(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        await using var context = await OpenAsync(browser: browser);
        await context.App.OpenAsync();
        var members = context.Screen.Members<WebScreenMembers>();
        foreach (
            var (zoom, viewBox, scale) in new[] { (1, "0 0 200 100", 2), (2, "0 0 200 100", 1), (2, "0 0 400 200", 3) }
        )
        {
            await members.EvaluateAsync<object>(
                """
                ({ zoom, viewBox, scale }) => {
                  document.body.style.margin = '80px';
                  document.body.innerHTML = `
                    <div style="zoom:${zoom}">
                      <svg width="200" height="100" viewBox="${viewBox}">
                        <g transform="scale(${scale})">
                          <foreignObject width="100" height="60">
                            <div id="target" style="border:5px solid;width:30px;height:20px">
                              <button id="inside" style="display:block;width:30px;height:20px;border:0;padding:0">OK</button>
                            </div>
                          </foreignObject>
                        </g>
                      </svg>
                    </div>`;
                  document.body.dataset.clicked = '';
                  document.getElementById('inside').addEventListener('click', () => { document.body.dataset.clicked = 'inside'; });
                  return null;
                }
                """,
                new
                {
                    zoom,
                    viewBox,
                    scale,
                }
            );
            await members.Locator("#target").TapAsync(new TapOptions { Position = new Point(2, 2) });
            var clicked = await members.EvaluateAsync<string>("(() => document.body.dataset.clicked ?? '')()");
            Assert.True(clicked == "inside", $"zoom {zoom}, viewBox {viewBox}, scale {scale}: '{clicked}'");
        }
    }

    [Fact]
    public async Task Sends_focus_and_press_input_to_the_field_the_focus_handler_hands_focus_to_even_when_it_replaces_the_target()
    {
        await using var context = await OpenAsync();
        var proxy = context.Screen.GetByRole("textbox", "Search cards");
        var query = context.Screen.GetByRole("textbox", "Search query");
        await context.Screen.NavigateAsync("/search-popover");
        await proxy.FocusAsync();
        await context.Screen.Keyboard.TypeAsync("abc");
        Assert.Equal("abc", await query.InputValueAsync());
        await context.Screen.NavigateAsync("/search-popover");
        await proxy.PressAsync("d");
        Assert.Equal("d", await query.InputValueAsync());
        await context.Screen.NavigateAsync("/grid-editor");
        await context.Screen.Members<WebScreenMembers>().Locator("#price").PressAsync("5");
        Assert.Equal("5", await context.Screen.Members<WebScreenMembers>().Locator("input").InputValueAsync());
    }

    [Fact]
    public async Task Focuses_a_focusable_MathML_formula_for_focus_and_press_as_Playwright_does()
    {
        await using var context = await OpenAsync();
        var members = context.Screen.Members<WebScreenMembers>();
        var formula = members.Locator("math");
        await context.Screen.NavigateAsync("/equation");
        await formula.FocusAsync();
        Assert.True(
            await members.EvaluateAsync<bool>("(() => document.activeElement === document.querySelector('math'))()")
        );
        await context.Screen.NavigateAsync("/equation");
        await formula.PressAsync("Enter");
        Assert.True(await context.Screen.GetByRole("textbox", "Formula input").IsVisibleAsync());
    }

    [Fact]
    public async Task Gives_focus_back_to_the_target_before_press_when_its_first_focus_mounts_an_editor_inside_it()
    {
        await using var context = await OpenAsync();
        var members = context.Screen.Members<WebScreenMembers>();
        await context.Screen.NavigateAsync("/cell-editor");
        await members.Locator("#price").PressAsync("ArrowRight");
        Assert.Equal("qty", await members.EvaluateAsync<string>("(() => document.activeElement.id)()"));
    }

    [Fact]
    public async Task Retries_the_app_URL_after_a_failed_first_navigation_and_respects_an_explicit_blank_page()
    {
        await using var context = await OpenAsync();
        StopServer();
        var unreachable = await Assert.ThrowsAsync<EngineException>(() => context.App.OpenAsync());
        Assert.Equal("APP_UNREACHABLE", unreachable.Code);
        var notOpen = await Assert.ThrowsAsync<TestException>(() => context.Screen.TitleAsync());
        Assert.Equal("APP_NOT_OPEN", notOpen.Code);
        Assert.Empty(await context.ScreensAsync());
        StartServer();
        await context.App.OpenAsync();
        Assert.Equal(_url + "/", await context.Screen.Members<WebScreenMembers>().UrlAsync());
        await context.App.CloseAsync();
        await context.Screen.NavigateAsync("about:blank");
        await context.App.OpenAsync();
        Assert.Equal("about:blank", await context.Screen.Members<WebScreenMembers>().UrlAsync());
    }

    [Fact]
    public async Task Opens_and_navigates_past_a_stalled_image_and_hides_unrecognized_key_text()
    {
        await using var context = await OpenAsync(path: "/stalled");
        await context.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromSeconds(5) });
        Assert.Equal("Ready", await context.Screen.TitleAsync());
        await context.Screen.NavigateAsync("/stalled", new ActionOptions { Timeout = TimeSpan.FromSeconds(5) });
        Assert.Equal("Ready", await context.Screen.TitleAsync());
        var failure = await Assert.ThrowsAsync<TestException>(() => context.Screen.Keyboard.PressAsync("Hunter22"));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.DoesNotContain("Hunter22", failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
    }

    [Fact]
    public async Task Keeps_the_page_of_a_first_screen_navigate_whose_load_wait_timed_out_after_the_document_committed()
    {
        await using var context = await OpenAsync();
        await Assert.ThrowsAsync<TestException>(() =>
            context.Screen.NavigateAsync(
                "/stalled",
                new WebNavigateOptions { WaitUntil = GotoWaitUntil.Load, Timeout = TimeSpan.FromSeconds(2) }
            )
        );
        Assert.Equal("Ready", await context.Screen.TitleAsync());
        Assert.Equal(_url + "/stalled", await context.Screen.Members<WebScreenMembers>().UrlAsync());
    }

    [Fact]
    public async Task Presses_Playwright_key_names_and_a_character_off_the_US_layout_on_screen_keyboard()
    {
        await using var context = await OpenAsync();
        await context.Screen.NavigateAsync("/");
        await context.Screen.GetByRole("textbox", "Name").TapAsync();
        await context.Screen.Keyboard.PressAsync("ł");
        await context.Screen.Keyboard.PressAsync("Digit5");
        await context.Screen.Keyboard.PressAsync("Shift+KeyA");
        var members = context.Screen.Members<WebScreenMembers>();
        Assert.Equal("ł5A", await members.EvaluateAsync<string>("(() => document.querySelector('input').value)()"));
    }

    [Fact]
    public async Task Fails_screen_navigate_and_the_history_steps_at_the_launch_timeout_not_before()
    {
        await using var context = await OpenAsync(LaunchTimeout);
        var started = Stopwatch.StartNew();
        var navigateFailure = await Assert.ThrowsAnyAsync<TestException>(() =>
            context.Screen.NavigateAsync("/hangs#PRIVATE")
        );
        started.Stop();
        Assert.Equal("navigation to /hangs failed: operation timed out", navigateFailure.Message);
        Assert.Equal("test", ErrorSerializer.Classify(navigateFailure).Category);
        Assert.InRange(started.Elapsed, AtTimeout, LaunchTimeout + TimeSpan.FromSeconds(2));
        var title = await Assert.ThrowsAnyAsync<TestException>(() => ((WindowScreen)context.Screen).TitleAsync());
        Assert.Equal("APP_NOT_OPEN", title.Code);
        Assert.Empty(await context.ScreensAsync());

        var load = new WebNavigateOptions { WaitUntil = GotoWaitUntil.Load };
        await context.Screen.NavigateAsync("/other", load);
        var invalid = await Assert.ThrowsAnyAsync<TestException>(() =>
            context.Screen.NavigateAsync("/other", new WebNavigateOptions { WaitUntil = (GotoWaitUntil)99 })
        );
        Assert.Equal("INVALID_ARGUMENT", invalid.Code);
        await context.Screen.NavigateAsync("/hangs-on-reload", load);
        var reloading = Stopwatch.StartNew();
        var reloadFailure = await Record.ExceptionAsync(() => context.Screen.Members<WebScreenMembers>().ReloadAsync());
        reloading.Stop();
        Assert.NotNull(reloadFailure);
        Assert.InRange(reloading.Elapsed, AtTimeout, LaunchTimeout + TimeSpan.FromSeconds(2));
    }
}
