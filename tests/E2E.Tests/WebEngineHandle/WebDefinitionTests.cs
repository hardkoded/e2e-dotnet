// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.WebEngineHandle;

/// <summary>
/// .NET-only: upstream's <c>web()</c> is the engine itself, so no upstream <c>it</c> covers the port's contract-v2 engine over
/// <see cref="WebEngineAdapter"/>: its worker, its handles, and what a handle reports to core.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebDefinitionTests
{
    private const string Page = """
        <!doctype html><html lang="en"><body>
        <button onclick="console.log('pressed')">Press</button>
        </body></html>
        """;

    private static readonly WebEngineOptions Headless = new() { Headless = true };

    [Fact]
    public async Task A_context_reaches_the_app_its_console_screenshots_and_video()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(Headless),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );

        // A path resolves against the app's URL, which the engine reads from the start options.
        await context.Screen.NavigateAsync("/");
        await context.Screen.StartRecordingAsync();
        await context.Screen.GetByRole("button", "Press").TapAsync();
        await Expect
            .Poll(async () => (await context.App.Logs.SnapshotAsync()).Select(entry => entry.Text))
            .ToContainAsync("pressed");
        var shot = await context.Screen.ScreenshotAsync("pressed");
        var videos = await context.Screen.StopRecordingAsync();

        Assert.True(new FileInfo(shot).Length > 0);
        var video = Assert.IsType<RecordedVideoFile>(Assert.Single(videos));
        Assert.True(new FileInfo(video.Path).Length > 0);
    }

    [Fact]
    public async Task A_handle_adds_the_web_members_to_the_context_and_each_screen()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(Headless),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var members = context.Members<PageMembers>();
        var screen = context.Screen.Members<WebScreenMembers>();

        await members.GotoAsync("/first");
        await screen.WaitForURLAsync("/first");

        Assert.EndsWith("/first", await members.UrlAsync(), StringComparison.Ordinal);
        Assert.Equal("Press", await screen.EvaluateAsync<string>("document.querySelector('button').textContent"));
        await Expect.That(screen.Locator("button")).ToHaveCountAsync(1);

        // A second tab's members act on it, and the first screen's stay on the first tab.
        var second = await ((WindowContext)context).NewScreenAsync("/second");
        var other = second.Members<WebScreenMembers>();

        Assert.EndsWith("/second", await other.UrlAsync(), StringComparison.Ordinal);
        Assert.EndsWith("/first", await screen.UrlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_worker_opens_isolated_handles_and_refuses_one_once_it_is_disposed()
    {
        var engine = WebDefinition.DefineWebEngine(Headless);
        var worker = await engine.Start!(new EngineStartOptions<WebResource> { OnNotice = _ => { } });
        EngineSessionHandle first;
        try
        {
            first = await worker.Open(new EngineOpenOptions { AttemptId = "first" });
            var second = await worker.Open(new EngineOpenOptions { AttemptId = "second" });

            Assert.Equal(WebEngineAdapter.WebActionKinds, first.Actions!.Kinds);
            Assert.Equal(EngineActionKinds.Pointer, first.PointerActions!.Kinds);
            Assert.True(first.Logs);
            Assert.True(first.Errors);
            Assert.NotNull(second.Navigate);
            await first.Dispose!(new EngineDisposeOptions());
            await first.Dispose!(new EngineDisposeOptions());
        }
        finally
        {
            // The handle still open is closed by the worker.
            await worker.Dispose(new EngineDisposeOptions());
        }

        var refused = await Assert.ThrowsAsync<EngineException>(() => worker.Open(new EngineOpenOptions()));
        Assert.Equal(EngineErrorCodes.InvalidState, refused.Code);
    }

    [Fact]
    public async Task Prepare_without_a_provider_hands_no_worker_data()
    {
        var prepared = await WebDefinition.DefineWebEngine(Headless).Prepare!(PrepareOptions());

        Assert.Null(prepared.Workers);
        Assert.Null(prepared.Dispose);
    }

    [Fact]
    public async Task Prepare_installs_the_browser_the_engine_launches()
    {
        var installed = new List<(BrowserName Name, bool Headed)>();
        var engine = WebDefinition.DefineWebEngine(Headless, options => new WebEngineAdapter(options)
        {
            EnsureBrowser = (name, headed, _) =>
            {
                installed.Add((name, headed));
                return Task.CompletedTask;
            },
        });

        await engine.Prepare!(PrepareOptions());

        Assert.Equal([(BrowserName.Chromium, false)], installed);
    }

    [Fact]
    public async Task Prepare_fails_on_an_init_script_that_cannot_be_read()
    {
        var engine = WebDefinition.DefineWebEngine(
            new WebEngineOptions { InitScripts = [WebInitScript.FromPath("missing-init-script.js")] }
        );

        var refused = await Assert.ThrowsAsync<EngineException>(() => engine.Prepare!(PrepareOptions()));

        Assert.Equal("INVALID_CONFIG", refused.Code);
    }

    [Fact]
    public void Passing_the_engine_to_surfaceOf_is_an_error()
    {
        var refused = Assert.Throws<ConfigurationException>(() =>
            WebEngine.SurfaceOf(WebDefinition.DefineWebEngine(Headless))
        );

        Assert.Equal("INVALID_CONFIG", refused.Code);
    }

    private static EnginePrepareOptions PrepareOptions() =>
        new()
        {
            RunId = "run",
            TargetName = "web",
            MaxWorkers = 2,
            OnNotice = _ => { },
        };
}
