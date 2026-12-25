// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.WebMcp;

/// <summary>
/// Upstream's <c>describe('screen.webMcp')</c> (<c>packages/web/tests/integration/webmcp.test.ts</c>): <c>screen.webMcp</c> in a real browser. The tools
/// a tab's page registers through <c>document.modelContext</c> (Chromium) or <c>navigator.modelContext</c> (Firefox) are listed and called from test
/// code, on the addressed tab even when it is in the background, when the engine launched the browser with <c>WebMcp = true</c>. Without the option
/// the same calls say how to turn WebMCP on, and the option is refused where the engine launches no browser. The nested <c>describe</c>s of upstream are
/// methods of this class. The Firefox half runs where Playwright's Firefox is installed and is left out elsewhere.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScreenWebMcpTests : IAsyncLifetime
{
    private const string FirstScreen = OperationContext.FirstScreen;
    private static readonly CancellationToken None = CancellationToken.None;

    private TinySite _site = null!;
    private string _origin = "";
    private string _artifacts = "";

    public Task InitializeAsync()
    {
        _artifacts = Directory.CreateTempSubdirectory("e2e-webmcp-").FullName;
        return StartSiteAsync();
    }

    public Task DisposeAsync()
    {
        _site.Dispose();
        Directory.Delete(_artifacts, recursive: true);
        return Task.CompletedTask;
    }

    private async Task StartSiteAsync()
    {
        // `localhost`, not the address: WebMCP needs a secure context, which localhost is.
        _site = await TinySite.StartAsync(
            async context =>
            {
                var path = context.Request.Url!.PathAndQuery;
                if (path == "/reloading.js")
                {
                    await Task.Delay(WebMcpPages.SlowReloadMs);
                    context.Response.ContentType = "text/javascript";
                    await WriteAsync(context, WebMcpPages.ReloadingScript);
                    return;
                }

                if (path.StartsWith("/reloading", StringComparison.Ordinal))
                {
                    await Task.Delay(path.EndsWith("?slow", StringComparison.Ordinal) ? WebMcpPages.SlowReloadMs : 0);
                    await TinySite.RespondAsync(context, WebMcpPages.Reloading);
                    return;
                }

                await TinySite.RespondAsync(
                    context,
                    path switch
                    {
                        "/plain" => WebMcpPages.Plain,
                        "/second" => WebMcpPages.SecondTab,
                        "/acting" => WebMcpPages.Acting,
                        "/odd" => WebMcpPages.Odd,
                        "/activation" => WebMcpPages.Activation,
                        "/framed" => WebMcpPages.Framed,
                        _ => WebMcpPages.Tools,
                    }
                );
            },
            "localhost"
        );
        _origin = _site.Url.TrimEnd('/');
    }

    private static async Task WriteAsync(HttpListenerContext context, string body)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(body);
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
    }

    /// <summary>The browsers the tests run in: Chromium, and Firefox where Playwright's is installed.</summary>
    public static TheoryData<BrowserName> Browsers()
    {
        var data = new TheoryData<BrowserName> { BrowserName.Chromium };
        var root =
            Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH") is { Length: > 0 } configured ? configured
            : OperatingSystem.IsWindows()
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ms-playwright"
                )
            : OperatingSystem.IsMacOS()
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Library",
                    "Caches",
                    "ms-playwright"
                )
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright");
        if (Directory.Exists(root) && Directory.EnumerateDirectories(root, "firefox-*").Any())
        {
            data.Add(BrowserName.Firefox);
        }

        return data;
    }

    private static OperationContext At(string? screen = null, int timeoutMs = 30_000) =>
        OperationContext.Test with
        {
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            Screen = screen,
        };

    /// <summary>One engine with an open context, as core holds them while a test runs.</summary>
    private sealed class Booted(IEngineSession session) : IAsyncDisposable
    {
        public IEngineSession Session { get; } = session;

        /// <summary>The members the engine adds to a screen: the tab shown, or the screen <paramref name="screen"/> names; <paramref name="timeoutMs"/> is each step's budget.</summary>
        public WebScreenMembers Shown(string? screen = null, int timeoutMs = 30_000)
        {
            var observation = new Observation { Route = "/", Roots = [] };
            var fixture = new Screen(
                _ => Task.FromResult(observation),
                (_, _, _) => Task.CompletedTask,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1)
            );
            return (WebScreenMembers)
                ((IEngine)new WebEngineAdapter(headless: true)).ScreenMembers!(
                    Session,
                    new EngineFixtureContext(fixture, () => At(screen, timeoutMs))
                );
        }

        /// <summary>Navigates the context the way <c>app.open()</c> does.</summary>
        public Task OpenAsync(string url) => Session.OpenAsync(url, At(), None);

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private async Task<Booted> BootAsync(WebEngineOptions options, string? artifacts = null) =>
        new(
            await new WebEngineAdapter(options).StartAsync(
                new EngineStartOptions
                {
                    BaseUrl = _site.Url,
                    ArtifactsDir = artifacts ?? _artifacts,
                    ActionTimeout = TimeSpan.FromSeconds(30),
                },
                None
            )
        );

    private static async Task<E2EException> FailsAsync(Func<Task> call) =>
        await Assert.ThrowsAnyAsync<E2EException>(call);

    /// <summary>
    /// The engine's own code for <paramref name="failure"/>. Upstream's test drives the engine's hooks and reads it directly; here the step layer
    /// translates it as <c>translateEngineError</c> does (an action that may have committed, and a timeout, are <c>ACTION_FAILED</c>), keeping the engine
    /// error as the cause.
    /// </summary>
    private static string EngineCodeOf(E2EException failure) =>
        failure is EngineException
            ? failure.Code
            : (failure.InnerException as EngineException)?.Code ?? failure.Code + ": " + failure.Message;

    private static string[] Names(IEnumerable<WebMcpTool> tools) => [.. tools.Select(tool => tool.Name)];

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    private static string Text(JsonElement result) => result.GetProperty("content")[0].GetProperty("text").GetString()!;

    private async Task<Booted> OpenToolsAsync(BrowserName name)
    {
        var booted = await BootAsync(
            new WebEngineOptions
            {
                Headless = true,
                WebMcp = true,
                BrowserName = name,
            }
        );
        try
        {
            await booted.OpenAsync(_origin + "/");
            return booted;
        }
        catch
        {
            await booted.DisposeAsync();
            throw;
        }
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Lists_the_tools_the_page_registered_as_the_page_describes_them(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var tools = await booted.Shown().WebMcp.ListToolsAsync();
        // The browsers list them in different orders.
        Assert.Equal(["add", "echo", "refuse", "rename"], Names(tools).Order(StringComparer.Ordinal));
        var add = tools.Single(tool => tool.Name == "add");
        Assert.Equal("Adds two numbers", add.Description);
        using var expected = JsonDocument.Parse(
            """{"type":"object","properties":{"a":{"type":"number"},"b":{"type":"number"}},"required":["a","b"]}"""
        );
        Assert.True(JsonElement.DeepEquals(expected.RootElement, add.InputSchema!.Value));
        Assert.Equal(new WebMcpAnnotations { ReadOnly = true }, add.Annotations);
    }

    // Partial: upstream also passes an input with a getter and checks it is read once. CallToolAsync takes a JsonElement, which is already read.
    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Partial_Calls_a_tool_and_resolves_with_its_result_reading_the_input_once(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var result = await booted.Shown().WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }"""));
        Assert.Equal("42", Text(result));
        Assert.Equal("text", result.GetProperty("content")[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Leaves_out_a_tool_that_only_a_frame_inside_the_page_registered_as_Playwright_does()
    {
        await using var booted = await OpenToolsAsync(BrowserName.Chromium);
        await booted.OpenAsync(_origin + "/framed");
        var screen = booted.Shown();
        var registered = 0;
        for (var tries = 0; tries < 50 && registered != 2; tries++)
        {
            registered = await screen.EvaluateAsync<int>(
                "document.modelContext.getTools().then((tools) => tools.length)"
            );
            await Task.Delay(100);
        }

        Assert.Equal(2, registered);
        Assert.Equal(["cart"], Names(await screen.WebMcp.ListToolsAsync()));
        var failure = await FailsAsync(() => screen.WebMcp.CallToolAsync("gift"));
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal("screen.webMcp.callTool: No WebMCP tool named \"gift\". Available tools: cart.", failure.Message);
        Assert.Equal("20", Text(await screen.WebMcp.CallToolAsync("cart")));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Calls_a_tool_with_an_empty_object_when_no_input_is_given_and_the_tool_acts_on_the_page(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        var screen = booted.Shown();
        Assert.Equal("renamed", Text(await screen.WebMcp.CallToolAsync("rename")));
        Assert.Equal("untitled", await screen.EvaluateAsync<string>("document.title"));
        await screen.WebMcp.CallToolAsync("rename", Json("""{ "title": "tools" }"""));
        Assert.Equal("tools", await screen.EvaluateAsync<string>("document.title"));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Gives_the_tool_an_object_when_the_input_is_left_out_or_null_and_resolves_with_null_when_the_tool_resolves_with_nothing(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        var webMcp = booted.Shown().WebMcp;
        Assert.Equal("object", Text(await webMcp.CallToolAsync("echo")));
        // A null input is sent as an empty object too, so a tool never sees null.
        Assert.Equal("object", Text(await webMcp.CallToolAsync("echo", Json("null"))));
        Assert.Equal(
            JsonValueKind.Null,
            (await webMcp.CallToolAsync("echo", Json("""{ "silent": true }"""))).ValueKind
        );
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Sees_a_tool_the_page_registers_after_load(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var screen = booted.Shown();
        await screen.EvaluateAsync<JsonElement?>("window.registerLate()");
        Assert.Contains("late", Names(await screen.WebMcp.ListToolsAsync()));
        Assert.Equal("late", Text(await screen.WebMcp.CallToolAsync("late")));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Runs_a_tool_with_user_activation_as_a_persons_input_would(BrowserName name)
    {
        if (name != BrowserName.Chromium)
        {
            return;
        }

        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/activation");
        var result = await booted.Shown().WebMcp.CallToolAsync("activation");
        Assert.Equal("true", Text(result));
        Assert.Equal("text", result.GetProperty("content")[0].GetProperty("type").GetString());
        await booted.OpenAsync(_origin + "/");
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Fails_a_call_to_a_tool_the_page_does_not_register_naming_the_ones_it_does(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var failure = await FailsAsync(() =>
            booted.Shown().WebMcp.CallToolAsync("subtract", Json("""{ "a": 1, "b": 1 }"""))
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Matches(
            @"^screen\.webMcp\.callTool: No WebMCP tool named ""subtract""\. Available tools: (\w+, ){3,}\w+",
            failure.Message
        );
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reads_a_missing_tool_as_missing_whatever_its_name_says(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        // The message repeats the requested name, which must not be read as the browser's own report.
        foreach (var missing in new[] { "WebMCP is not enabled", "execution context was destroyed", "target closed" })
        {
            var failure = await FailsAsync(() => booted.Shown().WebMcp.CallToolAsync(missing));
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains($"No WebMCP tool named \"{missing}\"", failure.Message);
        }
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Fails_a_call_whose_tool_throws(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var failure = await FailsAsync(() => booted.Shown().WebMcp.CallToolAsync("refuse"));
        Assert.Equal("ACTION_FAILED", failure.Code);
        // Chromium reports a fixed message, Firefox the tool's own.
        Assert.Equal(
            $"screen.webMcp.callTool: the tool \"refuse\" failed: {(name == BrowserName.Firefox ? "not today" : "Tool execution failed.")}",
            failure.Message
        );
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reads_a_tool_that_throws_as_the_tool_failing_whatever_its_message_says(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/odd");
        foreach (var (tool, text) in WebMcpPages.BrowserLikeMessages)
        {
            var failure = await FailsAsync(() => booted.Shown().WebMcp.CallToolAsync(tool));
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Equal(
                $"screen.webMcp.callTool: the tool \"{tool}\" failed: {(name == BrowserName.Firefox ? text : "Tool execution failed.")}",
                failure.Message
            );
        }

        await booted.OpenAsync(_origin + "/");
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Refuses_a_name_that_is_not_a_non_empty_string_and_input_that_is_not_a_JSON_object(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        var webMcp = booted.Shown().WebMcp;
        Assert.Equal("INVALID_ARGUMENT", (await FailsAsync(() => webMcp.CallToolAsync(""))).Code);
        foreach (var (input, kind) in new[] { ("42", "a number"), ("\"{}\"", "a string"), ("[2, 40]", "an array") })
        {
            var failure = await FailsAsync(() => webMcp.CallToolAsync("add", Json(input)));
            Assert.Equal("INVALID_ARGUMENT", failure.Code);
            Assert.Equal($"screen.webMcp.callTool: input must be an object, got {kind}", failure.Message);
        }
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Resolves_with_the_result_as_JSON_carries_it_an_undefined_property_is_left_out_and_null_stays(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/odd");
        var result = await booted.Shown().WebMcp.CallToolAsync("sparse");
        Assert.Equal("""{"ok":true,"none":null,"list":[1,null,{}]}""", result.GetRawText());
        await booted.OpenAsync(_origin + "/");
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reads_a_result_that_is_not_plain_JSON_from_its_text_the_same_in_every_browser(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/odd");
        var results = new List<string>();
        foreach (var tool in new[] { "date", "bigint", "nan", "number", "text", "jsonText", "inside" })
        {
            results.Add(tool + "=" + (await booted.Shown().WebMcp.CallToolAsync(tool)).GetRawText());
        }

        Assert.Equal(
            [
                "date=\"1970-01-01T00:00:00.000Z\"",
                "bigint=1",
                "nan=\"NaN\"",
                "number=42",
                "text=\"done\"",
                "jsonText=42",
                "inside={\"at\":\"1970-01-01T00:00:00.000Z\",\"ratio\":null}",
            ],
            results
        );
        await booted.OpenAsync(_origin + "/");
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Fails_a_call_whose_tool_resolves_with_something_JSON_cannot_hold(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/odd");
        foreach (var tool in new[] { "bigintInside", "cycle" })
        {
            var failure = await FailsAsync(() => booted.Shown().WebMcp.CallToolAsync(tool));
            Assert.Equal("ACTION_FAILED", failure.Code);
            // Chromium reports it as it reports a tool that throws; Firefox hands over the value, so the engine can say more.
            Assert.Contains(
                name == BrowserName.Firefox
                    ? $"screen.webMcp.callTool: the tool \"{tool}\" ran, and its result has no JSON form: "
                    : $"screen.webMcp.callTool: the tool \"{tool}\" failed: Tool execution failed.",
                failure.Message
            );
        }

        await booted.OpenAsync(_origin + "/");
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Routes_listTools_and_callTool_to_the_addressed_tab_even_when_it_is_in_the_background_without_focusing_it(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        var tab = await booted.Session.OpenScreenAsync(At(), None);
        var firstScreen = booted.Shown(FirstScreen);
        var secondScreen = booted.Shown(tab.Id);
        async Task<EngineScreen> ActiveAsync() => (await booted.Session.ScreensAsync(At(), None)).Single(s => s.Active);

        // Navigate the second tab in the background while the first tab stays active.
        await secondScreen.GotoAsync(_origin + "/second");
        var before = await ActiveAsync();
        Assert.True(before.First);
        Assert.Equal(["multiply"], Names(await secondScreen.WebMcp.ListToolsAsync()));
        Assert.Equal("42", Text(await secondScreen.WebMcp.CallToolAsync("multiply", Json("""{ "a": 6, "b": 7 }"""))));
        // Calling on the background tab never activates it.
        var afterBackground = await ActiveAsync();
        Assert.True(afterBackground.First);
        Assert.NotEqual(tab.Id, afterBackground.Id);

        // Focus the second tab; calls on the first screen now hit the background first tab.
        await booted.Session.ActivateScreenAsync(tab.Id, At(), None);
        Assert.Contains("add", Names(await firstScreen.WebMcp.ListToolsAsync()));
        Assert.Equal("42", Text(await firstScreen.WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }"""))));
        Assert.Equal(tab.Id, (await ActiveAsync()).Id);

        // A page with no tools lists none on its own tab while the background first tab keeps its tools.
        await secondScreen.GotoAsync(_origin + "/plain");
        Assert.Empty(await secondScreen.WebMcp.ListToolsAsync());
        Assert.Equal(
            "ACTION_FAILED",
            (await FailsAsync(() => secondScreen.WebMcp.CallToolAsync("add", Json("""{ "a": 1, "b": 1 }""")))).Code
        );
        Assert.NotEmpty(await firstScreen.WebMcp.ListToolsAsync());

        // Closing the second tab rejects calls on it rather than falling back to the active tab.
        await booted.Session.CloseScreenAsync(tab.Id, At(), None);
        Assert.Equal("ACTION_FAILED", (await FailsAsync(() => secondScreen.WebMcp.ListToolsAsync())).Code);
        Assert.NotEmpty(await firstScreen.WebMcp.ListToolsAsync());
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Says_the_page_is_not_a_secure_context_when_it_is_served_over_plain_http(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var live = WebEngineAdapter.SurfaceOf(booted.Session)!;
        await live.Context()
            .RouteAsync("http://insecure.test/", route =>
                route.FulfillAsync(new RouteFulfillOptions { Body = WebMcpPages.Tools, ContentType = "text/html" })
            );
        await booted.OpenAsync("http://insecure.test/");
        var screen = booted.Shown();
        foreach (
            var call in new Func<Task>[]
            {
                () => screen.WebMcp.ListToolsAsync(),
                () => screen.WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }""")),
            }
        )
        {
            var failure = await FailsAsync(call);
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
            Assert.Matches(
                "this page has no WebMCP because it is not a secure context; serve it on https: or localhost",
                failure.Message
            );
        }

        await live.Context().UnrouteAllAsync();
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reports_a_tool_that_navigates_the_page_away_as_possibly_committed_and_the_next_navigation_goes_through(
        BrowserName name
    )
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/acting");
        var failure = await FailsAsync(() => booted.Shown().WebMcp.CallToolAsync("leave"));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", EngineCodeOf(failure));
        Assert.Matches(
            @"^screen\.webMcp\.callTool: the page navigated before the tool ""leave"" answered; the tool may have run",
            failure.Message
        );
        await booted.OpenAsync(_origin + "/");
        Assert.Equal("tools", await booted.Shown().EvaluateAsync<string>("document.title"));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Lists_the_tools_after_a_tool_that_answered_and_then_reloaded_the_page(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/reloading");
        var webMcp = booted.Shown().WebMcp;
        Assert.Equal("reloading", Text(await webMcp.CallToolAsync("restart")));
        Assert.Equal(["ping", "restart"], Names(await webMcp.ListToolsAsync()).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Calls_a_tool_after_a_tool_that_answered_and_then_reloaded_the_page(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/reloading");
        var webMcp = booted.Shown().WebMcp;
        await webMcp.CallToolAsync("restart");
        Assert.Equal("pong", Text(await webMcp.CallToolAsync("ping")));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reports_a_tool_the_deadline_cut_off_as_possibly_committed(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        await booted.OpenAsync(_origin + "/acting");
        var failure = await FailsAsync(() => booted.Shown(timeoutMs: 2_000).WebMcp.CallToolAsync("stall"));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", EngineCodeOf(failure));
        Assert.Matches(
            @"^screen\.webMcp\.callTool: the tool ""stall"" did not answer in time; it may have run",
            failure.Message
        );
        Assert.Equal("stalled", await booted.Shown().EvaluateAsync<string>("document.title"));
    }

    [Theory]
    [MemberData(nameof(Browsers))]
    public async Task Reports_a_deadline_that_ran_out_before_the_tool_was_called_as_a_plain_timeout(BrowserName name)
    {
        await using var booted = await OpenToolsAsync(name);
        var screen = booted.Shown();
        // The page is busy for longer than the call's budget, so the call never reaches the tool.
        var busy = screen.EvaluateAsync<int>(
            "(() => { const end = Date.now() + 3000; while (Date.now() < end); return 0; })()"
        );
        var failure = await FailsAsync(() =>
            booted.Shown(timeoutMs: 1_000).WebMcp.CallToolAsync("rename", Json("""{ "title": "never" }"""))
        );
        Assert.Equal("OPERATION_TIMEOUT", EngineCodeOf(failure));
        await busy;
        // The abandoned call must not reach the tool once the page is free again; give a late dispatch time to land.
        await Task.Delay(1_500);
        Assert.Equal("tools", await screen.EvaluateAsync<string>("document.title"));
    }

    [Fact]
    public async Task Says_how_to_turn_WebMCP_on_when_that_browser_was_started_without_it()
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        await AttachedAsync(remote, async screen =>
        {
            foreach (
                var call in new Func<Task>[]
                {
                    () => screen.WebMcp.ListToolsAsync(),
                    () => screen.WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }""")),
                }
            )
            {
                var failure = await FailsAsync(call);
                Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
                Assert.Matches(
                    @"this browser runs without WebMCP; set web\(\{ WebMcp = true \}\).*--enable-features=WebMCP",
                    failure.Message
                );
            }
        });
    }

    [Fact]
    public async Task Lists_and_calls_tools_when_that_browser_was_started_with_it()
    {
        await using var remote = await RemoteChrome.LaunchAsync(["--enable-features=WebMCP"]);
        await AttachedAsync(remote, async screen =>
        {
            Assert.Contains("add", Names(await screen.WebMcp.ListToolsAsync()));
            Assert.Equal("42", Text(await screen.WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }"""))));
        });
    }

    /// <summary>Attaches an engine to <paramref name="remote"/>, opens the tools page in it, and runs <paramref name="body"/> on its screen.</summary>
    private async Task AttachedAsync(RemoteChrome remote, Func<WebScreenMembers, Task> body)
    {
        await using var booted = await BootAsync(
            new WebEngineOptions
            {
                Headless = true,
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint) },
            }
        );
        await booted.OpenAsync(_origin + "/");
        await body(booted.Shown());
    }

    [Fact]
    public async Task Says_how_to_turn_WebMCP_on_when_the_browser_runs_without_it()
    {
        await using var booted = await BootAsync(new WebEngineOptions { Headless = true });
        await booted.OpenAsync(_origin + "/");
        var screen = booted.Shown();
        var listed = await FailsAsync(() => screen.WebMcp.ListToolsAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", listed.Code);
        Assert.Matches(@"^screen\.webMcp\.listTools: ", listed.Message);
        Assert.Matches(
            @"this browser runs without WebMCP; set web\(\{ WebMcp = true \}\).*--enable-features=WebMCP",
            listed.Message
        );
        var called = await FailsAsync(() => screen.WebMcp.CallToolAsync("add", Json("""{ "a": 2, "b": 40 }""")));
        Assert.Equal("UNSUPPORTED_CAPABILITY", called.Code);
        Assert.Matches(
            @"this browser runs without WebMCP; set web\(\{ WebMcp = true \}\).*--enable-features=WebMCP",
            called.Message
        );
    }

    [Fact]
    public async Task Launches_Chromium_with_the_features_Playwright_itself_turns_on_next_to_WebMCP()
    {
        // The engine repeats Playwright's list, which Playwright does not export; this fails when a Playwright bump changes it.
        // Chromium reports its command line only when started with `--enable-automation`.
        using var playwright = await Playwright.CreateAsync();
        await using var plain = await playwright.Chromium.LaunchAsync(
            new BrowserTypeLaunchOptions { Args = ["--enable-automation"] }
        );
        var session = await plain.NewBrowserCDPSessionAsync();
        var commandLine = await session.SendAsync("Browser.getBrowserCommandLine");
        const string prefix = "--enable-features=";
        var features = commandLine!
            .Value.GetProperty("arguments")
            .EnumerateArray()
            .Select(argument => argument.GetString()!)
            .FirstOrDefault(argument => argument.StartsWith(prefix, StringComparison.Ordinal))
            ?.Substring(prefix.Length)
            .Split(',')
            ?? [];
        Assert.Equal(
            [E2E.Engine.WebMcp.Launch(BrowserName.Chromium).Args!.Single()],
            [prefix + string.Join(',', [.. features, "WebMCP"])]
        );
    }

    [Fact]
    public void Refuses_the_option_where_the_engine_launches_no_browser_on_WebKit_and_when_it_is_not_a_boolean()
    {
        var provider = new HostedProvider();
        Assert.Matches(
            @"web\(\{ WebMcp \}\) is a launch setting, and with browser provider ""hosted"" the engine does not launch the browser",
            Assert
                .Throws<EngineException>(() =>
                    new WebEngineAdapter(new WebEngineOptions { WebMcp = true, Browser = provider })
                )
                .Message
        );
        Assert.Matches(
            "with connect the engine does not launch the browser",
            Assert
                .Throws<EngineException>(() =>
                    new WebEngineAdapter(
                        new WebEngineOptions
                        {
                            WebMcp = true,
                            Connect = new WebConnectOptions
                            {
                                CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://127.0.0.1:1"),
                            },
                        }
                    )
                )
                .Message
        );
        Assert.Matches(
            @"web\(\{ WebMcp \}\) requires the chromium or firefox browser; WebKit does not implement WebMCP",
            Assert
                .Throws<EngineException>(() =>
                    new WebEngineAdapter(new WebEngineOptions { WebMcp = true, BrowserName = BrowserName.Webkit })
                )
                .Message
        );
        _ = new WebEngineAdapter(new WebEngineOptions { WebMcp = true, BrowserName = BrowserName.Firefox });
        _ = new WebEngineAdapter(new WebEngineOptions { WebMcp = false, Browser = provider });
    }

    private sealed class HostedProvider : IBrowserProvider
    {
        public string Name => "hosted";

        public Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new BrowserLease { Id = "b1", CdpEndpoint = "ws://127.0.0.1:1" });

        public Task ReleaseAsync(
            BrowserLease lease,
            BrowserReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }
}
