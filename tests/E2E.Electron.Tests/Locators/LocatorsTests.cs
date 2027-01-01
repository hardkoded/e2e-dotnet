// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron.Tests.Locators;

/// <summary>Upstream's <c>describe('locators')</c> of <c>packages/electron/tests/integration/locators.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class LocatorsTests
{
    [Fact]
    public async Task Finds_fields_and_buttons_on_a_page_whose_forms_have_fields_named_hasAttribute_or_children()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <form><input name="hasAttribute"></form>
            <canvas><form><input name="hasAttribute"></form></canvas>
            <div hidden><canvas><form><input name="hasAttribute"></form></canvas></div>
            <label>Search<input data-testid="Search" placeholder="Search" value="Kyoto"></label>
            <form><input name="children" aria-label="Children"><button>Submit</button></form>
            <button>Save</button>
            <iframe></iframe><div id="adopted"></div>
            <script>
              const source = document.querySelector('iframe').contentDocument;
              source.body.innerHTML = '<input value="Osaka">';
              window.adopted = source.body.firstChild;
              document.getElementById('adopted').append(window.adopted);
            </script>
            """
        );
        var screen = app.Screen;

        await Expect.That(screen.GetByDisplayValue("Osaka")).ToHaveCountAsync(1);
        await Expect.That(Css(app, "body").GetByDisplayValue("Osaka")).ToHaveCountAsync(1);
        foreach (
            var search in new[]
            {
                screen.GetByTestId("Search"),
                screen.GetByPlaceholder("Search"),
                screen.GetByLabel("Search"),
                screen.GetByDisplayValue("Kyoto"),
                Css(app, "body").GetByDisplayValue("Kyoto"),
            }
        )
        {
            await Expect.That(search).ToHaveCountAsync(1);
            await Expect.That(search).ToHaveRoleAsync("textbox");
        }

        await Expect.That(screen.GetByText("Save")).ToHaveRoleAsync("button");
        await Expect.That(screen.GetByRole("button", "Submit")).ToHaveCountAsync(1);
        Assert.Contains("button \"Save\"", await screen.TreeAsync());
    }

    [Fact]
    public async Task Fails_a_role_query_in_a_window_with_more_than_50_000_elements_counting_ones_the_accessibility_tree_leaves_out()
    {
        await using var app = await OpenAsync(
            """<title>Page</title><button>First</button><div aria-hidden="true"></div><button>Last</button>"""
        );

        await app.ScreenEvaluateAsync<object>(
            "() => { document.querySelector('[aria-hidden]')?.append(...Array.from({ length: 50001 }, () => document.createElement('div'))); }"
        );

        var failure = await Record.ExceptionAsync(() =>
            app.Screen.GetByRole("button", "First").TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(3) })
        );

        Assert.NotNull(failure);
        Assert.Contains("the window was read only in part (more than 50000 elements)", failure.ToString());
    }

    [Fact]
    public async Task Leaves_a_control_under_aria_hidden_out_of_role_queries_while_text_and_CSS_locators_still_find_it()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <div aria-hidden="true"><button id="copy">Save</button></div>
            <button>Save</button>
            <div aria-hidden="TRUE"><span id="host"></span></div>
            <div id="component"><button>Slotted</button></div>
            <button>Outside</button>
            <script>
              document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<button>Inner</button>';
              document.getElementById('component').attachShadow({ mode: 'open' }).innerHTML = '<div aria-hidden="true"><slot></slot></div>';
            </script>
            """
        );
        var screen = app.Screen;

        await Expect.That(screen.GetByRole("button")).ToHaveTextAsync(["Save", "Outside"]);
        await Expect.That(screen.GetByRole("button", "Inner")).ToHaveCountAsync(0);
        await Expect.That(Css(app, "[aria-hidden=\"true\"]").GetByRole("button")).ToHaveCountAsync(0);

        await Expect.That(screen.GetByText("Save")).ToHaveCountAsync(2);
        await Expect.That(Css(app, "#copy")).ToBeVisibleAsync();
        await Expect.That(Css(app, "#copy")).ToHaveRoleAsync("button");
        await Expect.That(Css(app, "#component button")).ToHaveTextAsync("Slotted");
    }

    [Fact]
    public async Task Filters_icons_by_their_own_disabled_state_and_reads_a_meter_inside_a_radio()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <label for="q"><span role="img" aria-label="Info">i</span></label><input id="q" disabled>
            <button disabled><span role="img" aria-label="Save">icon</span></button>
            <div role="radio" aria-checked="true"><meter data-testid="usage" max="10" value="3"></meter></div>
            """
        );
        var screen = app.Screen;

        Assert.Equal(2, await screen.GetByRole("img").CountAsync());
        Assert.Equal(2, await screen.GetByRole("img", new RoleOptions { Disabled = false }).CountAsync());
        Assert.Equal(0, await screen.GetByRole("img", new RoleOptions { Disabled = true }).CountAsync());
        Assert.True(await Css(app, "button").GetByRole("img", new RoleOptions { Disabled = false }).IsDisabledAsync());
        Assert.Equal("3", await screen.GetByTestId("usage").InputValueAsync());
    }

    [Fact]
    public async Task Matches_a_heading_level_only_where_the_page_states_one()
    {
        await using var app = await OpenAsync(
            """<title>Page</title><div role="heading">Bare</div><div role="heading" aria-level="2">Stated</div><h2>Tag</h2>"""
        );

        await Expect
            .That(app.Screen.GetByRole("heading", new RoleOptions { Level = 2 }))
            .ToHaveTextAsync(["Stated", "Tag"]);
    }

    [Fact]
    public async Task Lists_role_matches_in_the_same_order_as_CSS_matches_around_a_shadow_host()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <div id="host"><button>light</button></div>
            <button>after</button>
            <script>
              document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<slot></slot><button>shadow</button>';
            </script>
            """
        );

        await Expect.That(app.Screen.GetByRole("button")).ToHaveTextAsync(["light", "shadow", "after"]);
        await Expect.That(Css(app, "button")).ToHaveTextAsync(["light", "shadow", "after"]);
    }

    [Fact]
    public async Task Hides_a_checkbox_drawn_by_its_label_when_an_ancestor_has_display_none_or_hidden()
    {
        const string box = "style=\"position: absolute; width: 0; height: 0; margin: 0; border: 0; padding: 0\"";
        await using var app = await OpenAsync(
            $"""
            <title>Page</title>
            <label for="drawn">Drawn</label><input type="checkbox" id="drawn" {box}>
            <label for="gone">Gone</label><div style="display: none"><input type="checkbox" id="gone" {box}></div>
            <label for="unlisted">Unlisted</label><div hidden><span><input type="checkbox" id="unlisted" {box}></span></div>
            """
        );

        await Expect.That(app.Screen.GetByRole("checkbox")).ToHaveCountAsync(1);
        await Expect.That(app.Screen.GetByRole("checkbox")).ToHaveAccessibleNameAsync("Drawn");
        await Expect.That(Css(app, "#gone")).ToHaveCountAsync(1);
        await Expect.That(Css(app, "#gone")).ToBeHiddenAsync();
        await Expect.That(Css(app, "#unlisted")).ToHaveCountAsync(1);
        await Expect.That(Css(app, "#unlisted")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Finds_elements_that_a_page_never_shows_such_as_head_title_and_meta_table_columns_and_canvas_fallback_content_by_CSS_or_test_id()
    {
        await using var app = await OpenAsync(
            """
            <html><head><title>Invoices</title><meta name="theme-color" content="#123456"></head><body>
            <table><colgroup><col data-testid="amount"></colgroup><tr><td>1</td></tr></table>
            <canvas><button id="fallback">Redraw</button></canvas>
            </body></html>
            """
        );

        await Expect.That(Css(app, "head > title")).ToHaveTextAsync("Invoices");
        await Expect.That(Css(app, "meta[name=\"theme-color\"]")).ToHaveAttributeAsync("content", "#123456");
        await Expect.That(app.Screen.GetByTestId("amount")).ToHaveCountAsync(1);
        await Expect.That(Css(app, "#fallback")).ToHaveCountAsync(1);
        await Expect.That(app.Screen.GetByText("Invoices")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Reports_that_the_pages_html_element_is_in_the_viewport()
    {
        await using var app = await OpenAsync("<title>Page</title><p>Text</p>");

        await Expect.That(Css(app, "html")).ToBeInViewportAsync();
    }

    [Fact]
    public async Task Matches_a_CSS_locator_in_the_document_and_in_open_and_script_attached_closed_shadow_roots_one_root_at_a_time()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <p class="hit">document</p>
            <div id="host"></div>
            <div><template shadowrootmode="closed"><p class="hit">declared closed</p></template></div>
            <script>
              const root = document.getElementById('host').attachShadow({ mode: 'open' });
              root.innerHTML = '<p class="hit">open</p><div id="nested"></div>';
              root.getElementById('nested').attachShadow({ mode: 'open' }).innerHTML = '<p class="hit">nested open</p>';
              document.body.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' }).innerHTML = '<p class="hit">closed</p>';
            </script>
            """
        );

        await app.ScreenEvaluateAsync<object>(
            "() => { document.body.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' }).innerHTML = '<p class=\"hit\">closed later</p>'; }"
        );

        Assert.Equal(
            ["closed", "closed later", "document", "nested open", "open"],
            (await Css(app, ".hit").AllTextContentsAsync()).Order(StringComparer.Ordinal)
        );
        await Expect.That(Css(app, "#host .hit")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Reports_how_much_of_an_element_a_clipping_scroller_leaves_in_the_viewport()
    {
        await using var app = await OpenAsync(
            """
            <title>Page</title>
            <body style="margin: 0">
              <div style="width: 100px; height: 100px; overflow: hidden; position: relative">
                <div id="half" style="width: 100px; height: 100px; margin-top: 50px"></div>
                <div id="scrolled-out" style="width: 100px; height: 50px; margin-top: 500px"></div>
                <div id="fixed" style="position: fixed; left: 0; top: 0; width: 10px; height: 10px"></div>
              </div>
              <div id="below" style="margin-top: 5000px; width: 10px; height: 10px"></div>
              <span id="boxless" style="display: none">N</span>
            </body>
            """
        );

        await Expect.That(Css(app, "#half")).ToBeInViewportAsync(ratio: 0.5);
        await Expect.That(Css(app, "#half")).Not.ToBeInViewportAsync(ratio: 0.6);
        await Expect.That(Css(app, "#fixed")).ToBeInViewportAsync(ratio: 1);
        await Expect.That(Css(app, "#scrolled-out")).Not.ToBeInViewportAsync();
        await Expect.That(Css(app, "#below")).Not.ToBeInViewportAsync();
        await Expect.That(Css(app, "#boxless")).Not.ToBeInViewportAsync();
    }

    [Fact]
    public async Task Reads_a_window_on_a_local_file_outside_the_app_for_a_test_the_agent_and_the_trace()
    {
        var projectRoot = Directory.CreateTempSubdirectory("e2e-electron-").FullName;
        var surface = new ElectronSurface(
            ElectronOptionsResolver.Resolve(new ElectronOptions { ExecutablePath = ElectronBinary.Binary() })
        );
        try
        {
            var app = Path.Combine(projectRoot, "app");
            Directory.CreateDirectory(app);
            var outsidePage = Path.Combine(projectRoot, "outside.html");
            File.WriteAllText(outsidePage, "<title>Outside</title><h1>Outside heading</h1>");
            File.WriteAllText(Path.Combine(app, "index.html"), "<title>Inside</title><h1>Inside heading</h1>");
            File.WriteAllText(
                Path.Combine(app, "package.json"),
                JsonSerializer.Serialize(new { name = "electron-test", main = "main.js" })
            );
            File.WriteAllText(
                Path.Combine(app, "main.js"),
                $$"""
                const { app, BrowserWindow } = require('electron');
                app.whenReady().then(async () => {
                  await new BrowserWindow({ show: false }).loadFile('index.html');
                  await new BrowserWindow({ show: false }).loadFile({{JsonSerializer.Serialize(outsidePage)}});
                });
                """
            );
            var snapshots = new List<EngineSnapshot>();
            await surface.InitAsync(
                new EngineInitInfo
                {
                    ProjectRoot = projectRoot,
                    RunId = "run",
                    TargetName = "electron",
                    WorkerSlot = 0,
                    Log = _ => { },
                    App = new EngineAppInfo { AppPath = "app" },
                    Env = ElectronBinary
                        .LaunchEnvironment()
                        .ToDictionary(pair => pair.Key, pair => (string?)pair.Value),
                }
            );
            await surface.StartAttemptAsync(
                new EngineAttemptContext
                {
                    AttemptId = "attempt",
                    ArtifactsDir = Path.Combine(projectRoot, "artifacts"),
                    ResolveSecret = (_, _) => Task.FromResult(""),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                    Screen = snapshot =>
                    {
                        lock (snapshots)
                        {
                            snapshots.Add(snapshot);
                        }
                    },
                }
            );
            var call = OperationContext.Test with { Timeout = TimeSpan.FromSeconds(20) };
            await surface.OpenAppAsync(null, call);

            async Task<List<string?>> HeadingsAsync(string screenId, OperationContext origin)
            {
                var nodes = await surface.LocateAsync(
                    LocatorExpression.ForRole("heading", null, new RoleOptions()),
                    origin with
                    {
                        Timeout = call.Timeout,
                        Screen = screenId,
                    }
                );
                return [.. nodes.Select(node => node.Name)];
            }

            await DomReads.PollUntilAsync(async () => (await surface.ScreensAsync(call)).Count, count => count == 2);
            var screens = await surface.ScreensAsync(call);
            var (inside, outside) = (screens[0].Id, screens[1].Id);

            await DomReads.PollUntilAsync(
                async () => string.Join('|', await HeadingsAsync(outside, OperationContext.Test)),
                names => names == "Outside heading"
            );
            Assert.Equal(["Outside heading"], await HeadingsAsync(outside, OperationContext.Agent));
            Assert.Equal(["Inside heading"], await HeadingsAsync(inside, OperationContext.Agent));

            string traced;
            lock (snapshots)
            {
                traced = JsonSerializer.Serialize(snapshots, JsonDefaults.Options);
            }

            Assert.Contains("Inside heading", traced);
            Assert.Contains("Outside heading", traced);
        }
        finally
        {
            try
            {
                await surface.EndAttemptAsync(new EngineCleanupContext(default, TimeSpan.FromSeconds(10)));
            }
            finally
            {
                Directory.Delete(projectRoot, recursive: true);
            }
        }
    }

    /// <summary>Upstream's <c>launchApp(oneWindow(html))</c> of <c>integration/app.ts</c>, then <c>context.app.open()</c>.</summary>
    private static async Task<PublicApp> OpenAsync(string html)
    {
        var app = await PublicApp.LaunchAsync(
            $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl(html))}));"
        );
        try
        {
            await app.App.OpenAsync();
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    private static Locator Css(PublicApp app, string selector) =>
        app.Screen.Members<ElectronScreenMembers>().Locator(selector);

    [Fact]
    public async Task Fails_a_CSS_query_that_matches_150_000_elements_with_the_large_window_error()
    {
        await using var app = await OpenAsync("""<title>Page</title><ul></ul>""");

        var listBottom = await app.ScreenEvaluateAsync<double>(
            """
            () => {
              const items = document.createDocumentFragment();
              for (let index = 0; index < 150_000; index += 1) items.append(document.createElement('li'));
              const list = document.querySelector('ul');
              list?.append(items);
              return list?.getBoundingClientRect().bottom ?? 0;
            }
            """
        );
        Assert.True(listBottom > 0);

        var failure = await Record.ExceptionAsync(() =>
            Css(app, "li").First().TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(3) })
        );

        Assert.NotNull(failure);
        Assert.Contains("the window was read only in part (more than 50000 elements)", failure.ToString());
    }
}
