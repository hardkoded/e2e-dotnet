// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.BrowserProvider;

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
    public async Task A_handle_gives_a_web_context_whose_members_record_through_its_step_factory()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(Headless),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = Assert.IsType<WebContext>(context);

        await web.AddInitScriptAsync("window.marker = 'set'");
        await web.RouteAsync("**/api", route => route.FulfillAsync(new RouteFulfillResponse { Body = "routed" }));
        await web.GotoAsync("/first");
        await web.SetViewportAsync(800, 600);
        await web.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "session",
                Value = "1",
                Url = site.Url,
            },
        ]);
        await Expect.That(web.Screen).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("first"));
        var response = web.WaitForResponseAsync("**/api");

        Assert.Equal("set", await web.EvaluateAsync<string>("window.marker"));
        Assert.Equal("routed", await web.EvaluateAsync<string>("fetch('/api').then(reply => reply.text())"));
        Assert.Equal("routed", await (await response).TextAsync());
        Assert.Equal("session", Assert.Single(await web.CookiesAsync()).Name);
        Assert.Equal(BrowserName.Chromium, web.Metadata.Browser);
        Assert.NotEmpty(web.Metadata.Version);

        var steps = context.Screen.Steps!.All();
        var resize = Assert.Single(steps, step => step.Api == "context.setViewport");
        Assert.Equal((800, 600, 1d), (resize.Viewport!.Width, resize.Viewport.Height, resize.Viewport.Scale));
        Assert.Equal(
            [
                (StepKind.Resource, "context.addInitScript"),
                (StepKind.Resource, "context.route"),
                (StepKind.Resource, "context.goto"),
                (StepKind.Resource, "context.setViewport"),
                (StepKind.Resource, "context.setCookies"),
                (StepKind.Assertion, "expect.toHaveURL"),
            ],
            steps.Take(6).Select(step => (step.Kind, step.Api))
        );
        Assert.All(steps, step => Assert.Equal(StepStatus.Passed, step.Status));
    }

    [Fact]
    public async Task A_failed_context_call_on_a_handle_fails_its_step()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(Headless),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = (WebContext)context;
        await web.GotoAsync("/");

        var failure = await Assert.ThrowsAsync<TestException>(() =>
            web.WaitForResponseAsync("**/never", TimeSpan.FromMilliseconds(200))
        );

        var step = context.Screen.Steps!.All()[^1];
        Assert.Equal(("context.waitForResponse", StepStatus.Failed), (step.Api, step.Status));
        Assert.Equal(failure.Code, step.Error?.Code);
    }

    [Fact]
    public async Task A_handles_context_downloads_answers_dialogs_and_controls_the_clock()
    {
        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(Headless),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = (WebContext)context;
        await web.Clock.InstallAsync(new BrowserClockInstallOptions { Time = new DateTime(2030, 1, 2) });
        var tracker = await web.TrackRequestsAsync("**/tracked");
        await web.GotoAsync("/");
        await web.OnDialogAsync(dialog => dialog.AcceptAsync());
        await web.EvaluateAsync<object>("fetch('/tracked').then(() => null)");
        Assert.EndsWith("/tracked", (await tracker.WaitForAsync()).Url, StringComparison.Ordinal);
        Assert.Contains(context.Screen.Steps!.All(), step => step.Api == "context.trackRequests.waitFor");

        var download = await web.WaitForDownloadAsync(() =>
            web.EvaluateAsync<object>(
                """
                () => {
                  const link = document.createElement('a');
                  link.href = URL.createObjectURL(new Blob(['kept']));
                  link.download = 'report.txt';
                  document.body.append(link);
                  link.click();
                }
                """
            )
        );

        Assert.Equal("report.txt", download.SuggestedFilename);
        Assert.Equal("kept", await File.ReadAllTextAsync(download.Path));
        Assert.True(await web.EvaluateAsync<bool>("confirm('sure?')"));
        Assert.Equal(2030, await web.EvaluateAsync<int>("new Date().getFullYear()"));
    }

    [Fact]
    public async Task A_worker_opens_isolated_handles_and_refuses_one_once_it_is_disposed()
    {
        var engine = WebDefinition.DefineWebEngine(Headless);
        var worker = await engine.Start!(new EngineStartOptions<WebResource> { OnEvent = _ => { } });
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
    public async Task Prepare_hands_the_run_environment_to_the_browser_provider()
    {
        var cloud = new ToyCloud();
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var prepared = await engine.Prepare!(
            PrepareOptions() with
            {
                Env = new Dictionary<string, string?> { ["BROWSER_TOKEN"] = "t" },
            }
        );
        try
        {
            var workers = prepared.Workers!;
            Assert.Equal(
                [("run", "web", 0, 2), ("run", "web", 1, 2)],
                workers.Select(worker => (worker.RunId, worker.TargetName, worker.Slot, worker.Slots))
            );
            Assert.Equal(["lease-0", "lease-1"], workers.Select(worker => worker.Lease?.Id));
            Assert.Equal(["wss://0.example", "wss://1.example"], workers.Select(worker => worker.Lease?.CdpEndpoint));
            Assert.All(workers, worker => Assert.Null(worker.Lease!.ReconnectEndpoint));
            Assert.All(workers, worker => Assert.Equal(BrowserProtocol.Cdp, worker.Lease!.Protocol));
            Assert.All(workers, worker => Assert.IsType<BrowserLease>(worker.Lease));
            Assert.Equal(["t", "t"], cloud.Acquired.Select(request => request.Env["BROWSER_TOKEN"]));
        }
        finally
        {
            if (prepared.Dispose is { } dispose)
            {
                await dispose(new EngineDisposeOptions());
            }
        }

        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Prepare_hands_each_worker_its_slots_declared_lease_and_the_worker_attaches_to_it()
    {
        var cloud = new ToyCloud(reconnect: true);
        var dialer = new Dialer();
        var engine = WebDefinition.DefineWebEngine(
            new WebEngineOptions { Headless = true, Browser = cloud },
            dialer.Engine
        );
        var prepared = await engine.Prepare!(PrepareOptions());
        try
        {
            var workers = prepared.Workers!;
            Assert.Equal(["lease-0", "lease-1"], workers.Select(worker => worker.Lease?.Id));
            Assert.Equal(["wss://0.example", "wss://1.example"], workers.Select(worker => worker.Lease?.CdpEndpoint));
            Assert.Equal(
                ["wss://0.example/reconnect", "wss://1.example/reconnect"],
                workers.Select(worker => worker.Lease?.ReconnectEndpoint)
            );
            Assert.All(workers, worker => Assert.Equal(BrowserProtocol.Cdp, worker.Lease!.Protocol));

            // Nothing was attached in the runner: leasing is not connecting.
            Assert.Empty(dialer.Endpoints);

            var started = await engine.Start!(
                new EngineStartOptions<WebResource> { Worker = workers[1], OnEvent = _ => { } }
            );
            try
            {
                var handle = await started.Open(new EngineOpenOptions { AttemptId = "a1" });
                await handle.Dispose!(new EngineDisposeOptions());
            }
            finally
            {
                await started.Dispose(new EngineDisposeOptions());
            }

            Assert.Equal(["wss://1.example"], dialer.Endpoints);
        }
        finally
        {
            if (prepared.Dispose is { } dispose)
            {
                await dispose(new EngineDisposeOptions());
            }
        }

        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Prepare_hands_attempt_scoped_workers_no_lease()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var prepared = await WebEngine.Create(new WebEngineOptions { Browser = cloud }).Prepare!(PrepareOptions());
        try
        {
            var workers = prepared.Workers!;
            Assert.Equal(2, workers.Count);
            Assert.All(workers, worker => Assert.Null(worker.Lease));
        }
        finally
        {
            if (prepared.Dispose is { } dispose)
            {
                await dispose(new EngineDisposeOptions());
            }
        }

        Assert.Empty(cloud.Acquired);
    }

    [Fact]
    public async Task Prepare_handing_leases_to_each_attempt_marks_the_target_for_the_runs_sweep_and_carries_the_runs_reservations()
    {
        var cloud = new ToyCloud(sweep: ToySweep.Open);
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var prepared = await engine.Prepare!(
            PrepareOptions() with
            {
                LeasesPerAttempt = true,
                ReservedResources = ["reserved-by-the-run"],
            }
        );
        try
        {
            var worker = Assert.Single(prepared.Workers!);
            Assert.Equal(
                ("run", "web", 0, 1, true),
                (worker.RunId, worker.TargetName, worker.Slot, worker.Slots, worker.LeasesPerAttempt)
            );
            Assert.Equal(["reserved-by-the-run"], worker.ReservedResources);
            Assert.Empty(cloud.Acquired);
            Assert.NotNull(prepared.Dispose);
        }
        finally
        {
            if (prepared.Dispose is { } dispose)
            {
                await dispose(new EngineDisposeOptions());
            }
        }

        var swept = Assert.Single(cloud.Swept);
        Assert.Equal(("run", "web"), (swept.RunId, swept.TargetName));
    }

    [Fact]
    public async Task Start_refuses_a_worker_whose_resource_prepare_did_not_make_or_has_no_lease()
    {
        var cloud = new ToyCloud();
        var engine = WebDefinition.DefineWebEngine(
            new WebEngineOptions { Headless = true, Browser = cloud },
            new Dialer().Engine
        );

        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            engine.Start!(
                new EngineStartOptions<WebResource> { Worker = new WebResource("run", "web", 0, 1), OnEvent = _ => { } }
            )
        );

        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Contains("worker slot 0 has no browser \"toy-cloud\" leased", refused.Message, StringComparison.Ordinal);

        var missing = await Assert.ThrowsAsync<EngineException>(() =>
            engine.Start!(new EngineStartOptions<WebResource> { OnEvent = _ => { } })
        );
        Assert.Contains(
            "browser provider \"toy-cloud\" prepared nothing for this worker",
            missing.Message,
            StringComparison.Ordinal
        );

        foreach (
            var invalid in new[]
            {
                new WebResource("run", "web", 1, 1),
                new WebResource("run", "web", 0, 1) { Lease = new BrowserLease { Id = "x" } },
            }
        )
        {
            var unreadable = await Assert.ThrowsAsync<EngineException>(() =>
                engine.Start!(new EngineStartOptions<WebResource> { Worker = invalid, OnEvent = _ => { } })
            );
            Assert.Contains(
                "browser provider \"toy-cloud\" prepared nothing for this worker",
                unreadable.Message,
                StringComparison.Ordinal
            );
        }
    }

    [Fact]
    public async Task Prepare_hands_a_large_lease_to_the_worker_without_an_environment_hand_off()
    {
        var endpoint = "wss://d.example/" + new string('ż', 9_000);
        var cloud = new ToyCloud
        {
            OnAcquire = (request, _) =>
                Task.FromResult<BrowserLease>(
                    new BrowserLease { Id = $"lease-{request.Slot}", CdpEndpoint = endpoint }
                ),
        };
        var prepared = await WebEngine
            .Create(new WebEngineOptions { Browser = cloud })
            .Prepare!(PrepareOptions() with { MaxWorkers = 1 });
        try
        {
            var worker = Assert.Single(prepared.Workers!);
            Assert.Equal(endpoint, worker.Lease?.CdpEndpoint);
        }
        finally
        {
            if (prepared.Dispose is { } dispose)
            {
                await dispose(new EngineDisposeOptions());
            }
        }

        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Launch_passes_its_environment_to_the_web_engine_browser_provider()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        await using var context = await Launch.LaunchAsync(
            WebDefinition.DefineWebEngine(new WebEngineOptions { Headless = true, Browser = cloud }, dialer.Engine),
            new LaunchOptions
            {
                App = new LaunchApp { Url = "http://127.0.0.1:1/" },
                Env = new Dictionary<string, string?> { ["BROWSER_TOKEN"] = "launch-token" },
            }
        );

        Assert.Equal("launch-token", Assert.Single(cloud.Acquired).Env["BROWSER_TOKEN"]);
    }

    [Fact]
    public async Task Prepare_reads_the_process_environment_when_the_run_gives_none()
    {
        const string variable = "E2E_WEB_DEFINITION_TEST_TOKEN";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "from-process");
        try
        {
            var cloud = new ToyCloud();
            var prepared = await WebEngine.Create(new WebEngineOptions { Browser = cloud }).Prepare!(PrepareOptions());
            try
            {
                Assert.Equal("from-process", cloud.Acquired[0].Env[variable]);
            }
            finally
            {
                if (prepared.Dispose is { } dispose)
                {
                    await dispose(new EngineDisposeOptions());
                }
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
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
            OnEvent = _ => { },
        };
}
