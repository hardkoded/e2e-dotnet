// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.KeptBuiltins;

/// <summary>
/// .NET-only, for the built-ins the web engine keeps on Firefox and WebKit, where upstream reads from an isolated world
/// (e2e-inc/e2e#4280). Without Playwright's build a test returns at once.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class KeptBuiltinsTests
{
    private const string Page = """
        <!doctype html><title>Orders</title>
        <script>
          window.Map = window.Set = window.WeakMap = window.WeakRef = window.Element = 1;
          [].__proto__.toJSON = function () { return 'replaced'; };
          JSON.stringify = function () { return '{}'; };
        </script>
        <h1>Orders</h1>
        <label>Name <input id="name"></label>
        <input type="checkbox" aria-label="Agree">
        <button onclick="greeting.textContent = 'Hello ' + document.getElementById('name').value">Greet</button>
        <p id="greeting"></p>
        <iframe srcdoc="<script>window.Map = 1;</script><button>Framed</button>"></iframe>
        """;

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Locates_acts_and_observes_on_a_page_that_replaced_built_ins(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        await screen.GetByLabel("Name").FillAsync("Ada");
        await screen.GetByRole("checkbox", new() { Name = "Agree" }).CheckAsync();
        await screen.GetByRole("button", new() { Name = "Greet" }).ClickAsync();
        await Expect.That(screen.GetByText("Hello Ada")).ToBeVisibleAsync();
        Assert.Equal(1, await web.Locator("iframe >> internal:control=enter-frame >> button").CountAsync());
        var tree = await screen.TreeAsync();
        Assert.Contains("button \"Framed\"", tree, StringComparison.Ordinal);
        Assert.Contains("checkbox \"Agree\"", tree, StringComparison.Ordinal);
    }

    // A light-DOM and a closed-root password field, each a solid red box where nothing masks it, on a page that also replaced
    // querySelectorAll: the mask's selector engines run in Playwright's utility world (#4669).
    private const string SecurePage = """
        <!doctype html><title>Sign in</title>
        <style>body { margin: 0 } input { position: absolute; left: 0; width: 200px; height: 50px; border: 0; background: red; color: red }</style>
        <input type="password" style="top: 0" value="x">
        <div id="host"></div>
        <ul><li>one</li></ul>
        <script>
          document.getElementById('host').attachShadow({ mode: 'closed' }).innerHTML =
            '<input type="password" value="x" style="position: absolute; left: 0; top: 100px; width: 200px; height: 50px; border: 0; background: red; color: red">';
          document.querySelectorAll = Element.prototype.querySelectorAll = ShadowRoot.prototype.querySelectorAll = () => [];
          window.Map = window.Set = window.WeakMap = window.Element = 1;
        </script>
        """;

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Masks_secure_fields_in_a_screenshot_of_a_page_that_replaced_built_ins(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, SecurePage));
        await using var client = await LaunchAsync(browser, site.Url);
        await Assert.IsType<WebContext>(client).GotoAsync("/");

        var image = ImageOps.DecodePng(await File.ReadAllBytesAsync(await client.Screen.ScreenshotAsync()));

        foreach (var y in new[] { 25, 125 })
        {
            var pixel = image.Data.AsSpan(((y * image.Width) + 100) * 4, 4).ToArray();
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixel);
        }
    }

    // A page that stops every event whose name it can build from its own global symbols, before it attaches a closed root: the
    // bridge's channel must not be among them.
    private const string ListeningPage = """
        <!doctype html><style>body { margin: 0 }</style>
        <div id="host"></div>
        <script>
          for (const symbol of Object.getOwnPropertySymbols(window)) {
            for (const id of symbol.description?.match(/[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}/g) ?? []) {
              performance.addEventListener(id + ':closed-root', (event) => event.stopImmediatePropagation());
            }
          }
          document.getElementById('host').attachShadow({ mode: 'closed' }).innerHTML =
            '<input type="password" value="x" style="position: absolute; left: 0; top: 0; width: 200px; height: 50px; border: 0; background: red; color: red">';
        </script>
        """;

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Masks_a_closed_root_field_on_a_page_that_listens_for_the_bridge(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, ListeningPage));
        await using var client = await LaunchAsync(browser, site.Url);
        await Assert.IsType<WebContext>(client).GotoAsync("/");

        var image = ImageOps.DecodePng(await File.ReadAllBytesAsync(await client.Screen.ScreenshotAsync()));

        var pixel = image.Data.AsSpan(((25 * image.Width) + 100) * 4, 4).ToArray();
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixel);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_a_trailing_capture_on_a_page_that_replaced_built_ins(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, CapturePage));
        await using var client = await LaunchAsync(browser, site.Url);
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        Assert.Equal(3, await web.Locator("*css=li").CountAsync());
        Assert.Equal("one", await web.Locator("css=ul >> *css=li").Filter(hasText: "one").TextContentAsync());
        Assert.Equal("two", await web.Locator("css=ul >> *css=li").Filter(hasText: "two").TextContentAsync());
        Assert.Equal(
            "other",
            await web.Locator("css=ul >> *css=li")
                .Or(web.Locator("css=ol >> *css=li"))
                .Filter(hasText: "other")
                .TextContentAsync()
        );
    }

    // A page that broke window.Array still locates, acts, reads the tree and evaluates, and its iframe works too.
    private const string ArrayPage = """
        <!doctype html><title>Orders</title>
        <script>
          window.Array = 1;
        </script>
        <h1>Orders</h1>
        <label>Name <input id="name"></label>
        <input type="checkbox" aria-label="Agree">
        <button onclick="greeting.textContent = 'Hello ' + document.getElementById('name').value">Greet</button>
        <p id="greeting"></p>
        <iframe srcdoc="<script>window.Array = 1;</script><button>Framed</button>"></iframe>
        """;

    private const string DeletedArrayPage = """
        <!doctype html><title>Orders</title>
        <script>
          delete window.Array;
        </script>
        <h1>Orders</h1>
        <ul><li>one</li><li>two</li></ul>
        <button>Greet</button>
        """;

    private const string CapturePage = """
        <!doctype html><ul><li>one</li><li>two</li></ul><ol><li>other</li></ol>
        <script>
          window.Map = 1;
        </script>
        """;

    private const string ArraySecurePage = """
        <!doctype html><title>Sign in</title>
        <style>body { margin: 0 } input { position: absolute; left: 0; width: 200px; height: 50px; border: 0; background: red; color: red }</style>
        <input type="password" style="top: 0" value="x">
        <script>
          window.Array = 1;
        </script>
        """;

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Locates_acts_and_observes_on_a_page_that_replaced_Array(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, ArrayPage));
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        await screen.GetByLabel("Name").FillAsync("Ada");
        await screen.GetByRole("checkbox", new() { Name = "Agree" }).CheckAsync();
        await screen.GetByRole("button", new() { Name = "Greet" }).ClickAsync();
        await Expect.That(screen.GetByText("Hello Ada")).ToBeVisibleAsync();
        Assert.Equal(1, await web.Locator("iframe >> internal:control=enter-frame >> button").CountAsync());
        var tree = await screen.TreeAsync();
        Assert.Contains("button \"Framed\"", tree, StringComparison.Ordinal);
        Assert.Contains("checkbox \"Agree\"", tree, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Evaluates_locates_and_screenshots_a_page_that_deleted_Array(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, DeletedArrayPage));
        await using var client = await LaunchAsync(browser, site.Url);
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        var read = await web.EvaluateAsync<JsonElement>(
            "() => ({ array: typeof window.Array, title: document.title, n: 41 + 1 })"
        );
        Assert.Equal("undefined", read.GetProperty("array").GetString());
        Assert.Equal("Orders", read.GetProperty("title").GetString());
        Assert.Equal(42, read.GetProperty("n").GetInt32());
        Assert.Equal(
            "4|undefined",
            await web.EvaluateAsync<string>("(v) => `${v.count}|${typeof window.Array}`", new { count = 4 })
        );
        Assert.Equal(2, await web.Locator("li").CountAsync());
        Assert.Contains("button \"Greet\"", await screen.TreeAsync(), StringComparison.Ordinal);
        Assert.True((await File.ReadAllBytesAsync(await screen.ScreenshotAsync())).Length > 0);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Masks_secure_fields_in_a_screenshot_of_a_page_that_replaced_Array(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, ArraySecurePage));
        await using var client = await LaunchAsync(browser, site.Url);
        await Assert.IsType<WebContext>(client).GotoAsync("/");

        var image = ImageOps.DecodePng(await File.ReadAllBytesAsync(await client.Screen.ScreenshotAsync()));
        var pixel = image.Data.AsSpan(((25 * image.Width) + 100) * 4, 4).ToArray();
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, pixel);
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Calls_only_a_script_failure_a_page_script_failure_on_a_page_that_replaced_built_ins(
        BrowserName browser
    )
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var client = await LaunchAsync(browser, site.Url);
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");
        var page = WebEngineAdapter.SurfaceOf(client)!.Page();

        Task<TestException?> Classify(string message) =>
            WebErrors.PageScriptFailureAsync(page, new PlaywrightException(message), "locate", 5_000);

        Assert.Null(await Classify("Protocol error: something else"));
        Assert.Equal("EVALUATE_FAILED", (await Classify("Map is not a constructor"))!.Code);
        await web.EvaluateAsync<int>("() => { window.Array = 1; return 0; }");
        Assert.Equal("EVALUATE_FAILED", (await Classify("Protocol error: something else"))!.Code);
    }

    private static async Task<bool> InstalledAsync(BrowserName browser)
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        return File.Exists((browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit).ExecutablePath);
    }

    private static Task<Context> LaunchAsync(BrowserName browser, string url) =>
        Launch.LaunchAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }),
            new LaunchOptions { App = new LaunchApp { Url = url } }
        );
}
