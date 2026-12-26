// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.E2eBrowserEngines;

/// <summary>
/// Upstream's <c>describe.each(['firefox', 'webkit'])('web({ browser: %j })')</c> of
/// <c>packages/web/tests/integration/e2e-browser-engines.test.ts</c>. The port runs both browsers through Playwright, not through
/// <c>e2e-browser</c>; without Playwright's build a test returns at once, as upstream's <c>it.skipIf(!ready)</c> skips it. The other
/// <c>it</c>s of the file are issue #4589.
/// </summary>
[Collection(BrowserCollection.Name)]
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
    /// speak, and replaces <c>window.Map</c> before its locators, which Playwright's main-world scripts do not survive (issue #4588).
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
            }
            """
        );
        Assert.Equal(1, await screen.GetByRole("button", new() { Name = "Inside" }).CountAsync());
        var options = web.Locator("option");
        Assert.Equal(2, await options.CountAsync());
        Assert.True(await options.First().IsVisibleAsync());
        Assert.True(await options.Last().IsHiddenAsync());
    }

    // Partial: Playwright lists a folder's files in the order the file system returns them, which differs between machines, so the files
    // are compared sorted, and upstream's order is not checked.
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Partial_uploads_a_folder_with_relative_paths_through_the_input_and_its_chooser(
        BrowserName browser
    )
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
                        document.title += ' ' + Array.from(input.files, (file) => file.webkitRelativePath).sort().join(' ');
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
                          [file.webkitRelativePath, [...new Uint8Array(await file.arrayBuffer())]]))).sort())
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

    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        return File.Exists((name == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit).ExecutablePath);
    }

    private static Task<Context> LaunchAsync(BrowserName browser, string url) =>
        Launch.LaunchAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }),
            new LaunchOptions { App = new LaunchApp { Url = url } }
        );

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
                "/echo" => context.Request.Headers["cookie"] ?? "",
                _ => null,
            };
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
