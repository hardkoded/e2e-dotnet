// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CdpPageRegressions;

/// <summary>
/// Upstream's <c>describe('CdpPage regressions on real Chromium')</c> of <c>packages/web/tests/unit/chromium-page.test.ts</c> is
/// direct-CDP (<c>chrome</c> in COMPATIBILITY.md), so only the masks-popover regression, which runs the shared
/// <see cref="Masks.PlaceMasks"/> script on the same real Chromium and checks the captured pixels, is ported here. The library-override
/// case and the other regressions of e2e-inc/e2e#3954 run through the public API in <c>ChromiumPageRegressions</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class CdpPageRegressionsOnRealChromiumTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Leaves_the_pages_popover_rules_out_of_a_capture_with_nothing_to_mask_and_with_a_field_masked()
    {
        var page = chromium.Page;
        await page.SetContentAsync(
            """
            <!doctype html><style>body { margin: 0; background: rgb(0, 255, 0) } [popover]::backdrop { background: rgba(0, 0, 0, 0.5) !important } html:has(:popover-open) body { background: red }</style><body>
              <button popovertarget="menu">Options</button><div popover id="menu">CSV</div>
            </body>
            """
        );
        await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        var own = ImageOps.DecodePng(await page.ScreenshotAsync());
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, PixelAt(own, 400, 300));
        await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        // Over a field the masks are in the top layer, where the page's backdrop rule still must not dim it.
        await page.EvaluateAsync(
            "() => { document.styleSheets[0].deleteRule(2); document.body.insertAdjacentHTML('beforeend', '<input type=\"password\" value=\"hunter2\" style=\"position:absolute;left:0;top:100px;width:100px;height:40px\">'); }"
        );
        await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        var image = ImageOps.DecodePng(await page.ScreenshotAsync());
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, PixelAt(image, 50, 120));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, PixelAt(image, 400, 300));
        await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
    }

    private const string PageClasses = """
        <script>
        const builtins = Object.getOwnPropertyNames(globalThis).filter((name) => /^[A-Z]\w*$/.test(name) && Object.getOwnPropertyDescriptor(globalThis, name).configurable);
        const script = document.createElement('script');
        script.textContent = builtins.map((name) => 'class ' + name + ' {}').join('\n');
        document.head.append(script);
        </script>
        <button onclick="this.textContent = 'Saved'">Save</button><input type="password" value="hunter2"><div style="height:2000px">Tall</div>
        """;

    // Upstream's 'locates, taps, swipes, captures, and sets the clock on a page that declares a top-level class named after every built-in'
    // (e2e-inc/e2e#3818), with the port's Playwright web engine using its CDP fallback for shadowed built-ins.
    [Fact]
    public async Task Locates_taps_swipes_captures_and_sets_the_clock_on_a_page_that_declares_a_top_level_class_named_after_every_built_in() =>
        await RunWithScreenAsync(PageClasses, async session =>
        {
            Assert.False(
                await session.Web().EvaluateAsync<bool>("Map === globalThis.Map || Element === globalThis.Element")
            );
            await session.Screen.GetByRole("button", "Save").TapAsync();
            Assert.Equal(
                "Saved",
                await session.Web().EvaluateAsync<string>("document.querySelector(\"button\").textContent")
            );
            await session.Screen.SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Down,
                    Distance = 0.5,
                    Duration = TimeSpan.FromMilliseconds(200),
                }
            );
            Assert.True(await session.Web().EvaluateAsync<double>("window.scrollY") > 0);
            Assert.True(new FileInfo(await session.Screen.ScreenshotAsync()).Length > 0);
            await session.BrowserCore.Clock.SetFixedTimeAsync(86_400_000L);
            Assert.Equal(86_400_000, await session.Web().EvaluateAsync<double>("globalThis.Date.now()"));
        });

    // .NET-only: the issue covers observation too, and the upstream test only locates, taps, swipes, captures and sets the clock.
    [Fact]
    public async Task Observes_a_page_that_declares_a_top_level_class_named_after_every_built_in() =>
        await RunWithScreenAsync(PageClasses, async session =>
        {
            var observation = await session.Screen.ObserveAsync(CancellationToken.None);
            Assert.Contains(Flatten(observation.Roots), node => node.Role == "button" && node.Name == "Save");
            await session.Screen.GetByRole("button", "Save").TapAsync();
            Assert.Equal(
                "Saved",
                await session.Web().EvaluateAsync<string>("document.querySelector(\"button\").textContent")
            );
        });

    // .NET-only: Playwright for .NET's own handle evaluation runs in the page's main world, which these classes break (issue #4559), so
    // every action and assertion that reads an element runs through the engine world. Upstream drives CDP, so it has no such call sites.
    [Fact]
    public async Task Checks_drags_uploads_and_reads_frames_on_a_page_that_declares_built_in_class_names()
    {
        var folder = Directory.CreateTempSubdirectory("e2e-builtins-");
        try
        {
            var file = Path.Combine(folder.FullName, "a.txt");
            await File.WriteAllTextAsync(file, "a");
            await RunWithScreenAsync(
                PageClasses + BuiltInControls,
                async session =>
                {
                    var screen = session.Screen;
                    var box = screen.GetByRole("checkbox", "Agree");
                    await box.CheckAsync();
                    await Expect.That(box).ToBeCheckedAsync();
                    await box.UncheckAsync();
                    await Expect.That(box).Not.ToBeCheckedAsync();
                    await Expect.That(box).ToBeInViewportAsync();

                    await screen.GetByText("Card").DragToAsync(screen.GetByText("Zone"));
                    await Expect.That(screen.GetByText("Dropped")).ToBeVisibleAsync();
                    await screen.GetByText("Slider").DragToAsync(screen.GetByText("Dropped"));
                    await Expect.That(screen.GetByText("Held")).ToBeVisibleAsync();

                    await screen.GetByLabel("One").SetInputFilesAsync(file);
                    await screen.GetByText("Labelled").SetInputFilesAsync(new FilePayload("b.txt", "text/plain", [98]));
                    await screen.GetByLabel("Folder").SetInputFilesAsync(folder.FullName);
                    const string Names =
                        "[...document.querySelectorAll('input[type=file]')].map((i) => i.files[0]?.name).join()";
                    Assert.Equal("a.txt,b.txt,a.txt", await session.Web().EvaluateAsync<string>(Names));
                    await screen.GetByLabel("One").SetInputFilesAsync([]);
                    Assert.Equal(",b.txt,a.txt", await session.Web().EvaluateAsync<string>(Names));
                    var several = await Assert.ThrowsAsync<TestException>(() =>
                        screen.GetByLabel("One").SetInputFilesAsync([file, file])
                    );
                    Assert.Equal("INVALID_ARGUMENT", several.Code);

                    // The chooser's input is read over CDP and set in the engine world (#4706).
                    await screen.GetByRole("button", "Pick file").SetInputFilesAsync(file);
                    Assert.StartsWith("a.txt ", await session.Web().EvaluateAsync<string>("globalThis.picked"));
                    await screen
                        .GetByRole("button", "Pick file")
                        .SetInputFilesAsync(new FilePayload("c.txt", "text/plain", [99]));
                    Assert.StartsWith("c.txt ", await session.Web().EvaluateAsync<string>("globalThis.picked"));

                    var frame = session.Web().FrameLocator("iframe");
                    await frame.GetByRole("checkbox", "Inner").CheckAsync();
                    await Expect.That(frame.GetByRole("checkbox", "Inner")).ToBeCheckedAsync();
                },
                TimeSpan.FromSeconds(10)
            );
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // .NET-only: the issue's own case, a remote browser's path upload on a page whose built-in names break Playwright's upload (#4632).
    [Fact]
    public async Task Uploads_file_and_folder_paths_to_a_remote_browser_on_a_page_that_declares_built_in_class_names()
    {
        await using var remote = await RemoteChrome.LaunchAsync();
        var folder = Directory.CreateTempSubdirectory("e2e-builtins-");
        try
        {
            var file = Path.Combine(folder.FullName, "a.txt");
            await File.WriteAllTextAsync(file, "a");
            using var site = await TinySite.StartAsync(
                "<!DOCTYPE html><html><head></head><body>" + PageClasses + BuiltInControls + "</body></html>"
            );
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(
                        WebEngine.Create(
                            new WebEngineOptions
                            {
                                Headless = true,
                                Connect = new WebConnectOptions
                                {
                                    CdpEndpoint = _ => Task.FromResult<CdpTarget>(remote.Endpoint),
                                },
                            }
                        )
                    ),
                    HookApp = HookApps.At(site.Url),
                    Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                    BaseUrl = site.Url,
                    TestTitle = "web > built-in class names > remote upload",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    AssertionTimeout = TimeSpan.FromSeconds(10),
                }
            );
            await session.Screen.NavigateAsync("/");
            await session.Screen.GetByLabel("One").SetInputFilesAsync(file);
            await session.Screen.GetByLabel("Folder").SetInputFilesAsync(folder.FullName);
            const string Read =
                "[...document.querySelectorAll('input[type=file]')].map((input) => input.files[0] ? [input.files[0].name, input.files[0].webkitRelativePath, input.files[0].size].join('|') : '').join(';')";
            Assert.Equal($"a.txt||1;;a.txt|{folder.Name}/a.txt|1", await session.Web().EvaluateAsync<string>(Read));
            Assert.Equal(
                [folder.Name + "/a.txt", "a.txt"],
                (await session.Web().EvaluateAsync<string[]>("globalThis.imported"))!
            );
            // Through a chooser button too, a file keeps its time and a folder its relative paths (#4706).
            var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(file, written);
            await session.Screen.GetByRole("button", "Pick file").SetInputFilesAsync(file);
            Assert.Equal(
                $"a.txt {new DateTimeOffset(written).ToUnixTimeMilliseconds()}",
                await session.Web().EvaluateAsync<string>("globalThis.picked")
            );
            await session.Screen.GetByRole("button", "Pick folder").SetInputFilesAsync(folder.FullName);
            Assert.Equal(folder.Name + "/a.txt", await session.Web().EvaluateAsync<string>("globalThis.picked"));
            session.Complete(null);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private const string BuiltInControls = """
        <label><input type="checkbox">Agree</label>
        <div draggable="true" style="width:80px;height:40px">Card</div>
        <div style="width:200px;height:60px" ondragover="event.preventDefault()" ondrop="this.textContent='Dropped'">Zone</div>
        <div style="width:80px;height:40px" onpointerdown="this.textContent='Held'">Slider</div>
        <input type="file" aria-label="One">
        <label for="labelled">Labelled</label><input type="file" id="labelled">
        <input type="file" webkitdirectory aria-label="Folder" onchange="event.stopImmediatePropagation(); globalThis.imported = [this.files[0].webkitRelativePath, this.files[0].name]">
        <button onclick="const input = document.createElement('input'); input.type = 'file'; input.onchange = () => globalThis.picked = input.files[0].name + ' ' + input.files[0].lastModified; input.click()">Pick file</button>
        <button onclick="const input = document.createElement('input'); input.type = 'file'; input.webkitdirectory = true; input.onchange = () => globalThis.picked = input.files[0].webkitRelativePath; input.click()">Pick folder</button>
        <iframe srcdoc="<script>const s = document.createElement('script'); s.textContent = 'class Object {} class Symbol {}'; document.head.append(s);</script><label><input type='checkbox'>Inner</label>"></iframe>
        """;

    // .NET-only: observed refs, masked observation pixels and the element bridge are covered directly through the engine session.
    [Fact]
    public async Task Captures_masked_pixels_and_taps_an_observed_ref_on_a_page_that_declares_built_in_class_names()
    {
        using var site = await TinySite.StartAsync(
            "<!DOCTYPE html><html><head></head><body>" + PageClasses + "</body></html>"
        );
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url },
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        var observation = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(10),
            CancellationToken.None
        );
        Assert.NotNull(observation.Pixels);
        Assert.True(observation.Pixels.Png.Length > 0);
        Assert.True(observation.Pixels.MaskedRegionCount >= 1);
        var save = Flatten(observation.Roots).Single(node => node.Role == "button" && node.Name == "Save");
        await session.PerformAsync(save, new LocatorAction.Tap(), CancellationToken.None);
        var result = await ((IBrowserSession)session).EvaluateAsync(
            "document.querySelector(\"button\").textContent",
            null,
            hasArg: false,
            CancellationToken.None
        );
        Assert.Equal("\"Saved\"", result?.GetRawText());
    }

    // Upstream's 'reaches a closed shadow root an opener attaches in a popup that is still paused at its start' (e2e-inc/e2e#3954):
    // the popup document runs its hook before the engine's isolated world exists there, so the hook keeps the closed root's
    // announcement until the engine installs its receiver and replays.
    [Fact]
    public async Task Reaches_a_closed_shadow_root_an_opener_attaches_in_a_popup_that_is_still_paused_at_its_start()
    {
        using var site = await TinySite.StartAsync("<!DOCTYPE html><html><body><p>Plain</p></body></html>");
        await using var session = await new WebEngineAdapter(new WebEngineOptions { Headless = true }).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, ActionTimeout = TimeSpan.FromSeconds(10) },
            CancellationToken.None
        );
        await session.OpenAsync(site.Url, CancellationToken.None);
        await ((IBrowserSession)session).EvaluateAsync(
            """
            (() => {
              const popup = window.open('about:blank');
              const host = popup.document.createElement('div');
              popup.document.body.append(host);
              host.attachShadow({ mode: 'closed' }).innerHTML = '<button>Pay</button>';
              return 0;
            })()
            """,
            null,
            hasArg: false,
            CancellationToken.None
        );
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while ((await session.ObserveAsync(CancellationToken.None)).Tabs?.Count != 2 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        await session.SwitchTabAsync(1, OperationContext.Test, CancellationToken.None);
        var observation = await session.ObserveAsync(CancellationToken.None);
        Assert.Contains(Flatten(observation.Roots), node => node.Role == "button" && node.Name == "Pay");
    }

    private const string CancelUpload = """
        <input id="u" type="file" aria-label="Own" oncancel="this.dataset.cancelled = 'yes'"><button id="pick" onclick="document.querySelector('#u').click()">Pick</button>
        """;

    // Upstream's 'lets a tap that opens a file chooser no upload waits for cancel it, also after an upload through a chooser'.
    [Fact]
    public async Task Lets_a_tap_that_opens_a_file_chooser_no_upload_waits_for_cancel_it_also_after_an_upload_through_a_chooser() =>
        await RunWithScreenAsync(CancelUpload, async session =>
        {
            await session
                .Screen.GetByRole("button", "Pick")
                .SetInputFilesAsync(new FilePayload("a.txt", "text/plain", [97]));
            Assert.Equal(
                "a.txt",
                await session.Web().EvaluateAsync<string>("document.querySelector('#u').files[0].name")
            );
            await session.Screen.GetByLabel("Own").TapAsync();
            await Expect
                .Poll(() => session.Web().EvaluateAsync<string>("document.querySelector('#u').dataset.cancelled"))
                .ToBeAsync("yes");
        });

    // Upstream's 'refuses several files for a chooser whose input the app made single after opening it'.
    [Fact]
    public async Task Refuses_several_files_for_a_chooser_whose_input_the_app_made_single_after_opening_it()
    {
        var folder = Directory.CreateTempSubdirectory("e2e-upload-");
        try
        {
            string[] files = [Path.Combine(folder.FullName, "one.csv"), Path.Combine(folder.FullName, "two.csv")];
            foreach (var file in files)
            {
                await File.WriteAllTextAsync(file, "id");
            }

            await RunWithScreenAsync(
                """
                <input id="u" type="file" multiple hidden><button onclick="const input = document.querySelector('#u'); input.click(); input.multiple = false">Import all</button>
                """,
                async session =>
                {
                    var error = await Assert.ThrowsAsync<TestException>(() =>
                        session.Screen.GetByRole("button", "Import all").SetInputFilesAsync(files)
                    );
                    Assert.Equal("INVALID_ARGUMENT", error.Code);
                    Assert.Equal(
                        0,
                        await session.Web().EvaluateAsync<int>("document.querySelector('#u').files.length")
                    );
                }
            );
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // Upstream's 'keeps a queued upload whose budget ran out from starting the next one ahead of the upload still running'.
    [Fact]
    public async Task Keeps_a_queued_upload_whose_budget_ran_out_from_starting_the_next_one_ahead_of_the_upload_still_running() =>
        await RunWithFileInputAsync(async page =>
        {
            var events = new List<string>();
            Task Open() => page.EvaluateAsync("() => document.querySelector('#u').click()");
            Func<PageWorld.FileInput, Task> Note(string note) =>
                _ =>
                {
                    events.Add(note);
                    return Task.CompletedTask;
                };
            var first = WithChooserAsync(
                page,
                () =>
                {
                    events.Add("first clicks");
                    _ = Task.Delay(500).ContinueWith(_ => Open(), TaskScheduler.Default).Unwrap();
                    return Task.CompletedTask;
                },
                Note("first uploads"),
                TimeSpan.FromSeconds(5)
            );
            var second = WithChooserAsync(
                page,
                () =>
                {
                    events.Add("second clicks");
                    return Task.CompletedTask;
                },
                Note("second uploads"),
                TimeSpan.FromMilliseconds(100)
            );
            var third = WithChooserAsync(
                page,
                async () =>
                {
                    events.Add("third clicks");
                    await Open();
                },
                Note("third uploads"),
                TimeSpan.FromSeconds(5)
            );
            await Task.WhenAll(first, third);
            Assert.Equal(
                EngineErrorCodes.OperationTimeout,
                (await Assert.ThrowsAsync<EngineException>(() => second)).Code
            );
            Assert.Equal(["first clicks", "first uploads", "third clicks", "third uploads"], events);
        });

    // Upstream's 'never hands a chooser to an upload whose click never answered'.
    [Fact]
    public async Task Never_hands_a_chooser_to_an_upload_whose_click_never_answered() =>
        await RunWithFileInputAsync(async page =>
        {
            var events = new List<string>();
            var dead = WithChooserAsync(
                page,
                () => new TaskCompletionSource().Task,
                _ =>
                {
                    events.Add("dead uploads");
                    return Task.CompletedTask;
                },
                TimeSpan.FromMilliseconds(100)
            );
            await WithChooserAsync(
                page,
                () => page.EvaluateAsync("() => document.querySelector('#u').click()"),
                _ =>
                {
                    events.Add("next uploads");
                    return Task.CompletedTask;
                },
                TimeSpan.FromSeconds(3)
            );
            Assert.Equal(
                EngineErrorCodes.OperationTimeout,
                (await Assert.ThrowsAsync<EngineException>(() => dead)).Code
            );
            Assert.Equal(["next uploads"], events);
        });

    private static Task WithChooserAsync(
        IPage page,
        Func<Task> trigger,
        Func<PageWorld.FileInput, Task> use,
        TimeSpan timeout
    ) =>
        PageWorld.WithFileChooserAsync(
            page,
            trigger,
            use,
            new OperationBudget(timeout, "file chooser", CancellationToken.None),
            () => new EngineException(EngineErrorCodes.NotActionable, "no file chooser", retryable: false)
        );

    private async Task RunWithFileInputAsync(Func<IPage, Task> run)
    {
        await using var context = await chromium.Page.Context.Browser!.NewContextAsync();
        PageWorld.MarkEngineContext(context);
        var page = await context.NewPageAsync();
        await page.SetContentAsync("<input id=\"u\" type=\"file\">");
        await run(page);
    }

    private static byte[] PixelAt(RgbaImage image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return image.Data[at..(at + 4)];
    }
}
