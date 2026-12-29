// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.OpenHostLifecycle;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.Core;

/// <summary>
/// Upstream's <c>describe('e2e/core')</c> (<c>tests/integration/core.test.ts</c>): launches, contexts, storage, secrets, timeouts, link bases, and the
/// agent's cache. The <c>it</c> of <c>describe('context.agent')</c> are in <c>ContextAgentTests</c> and <c>ProjectToolsOnACachedRunTests</c>.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class CoreTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-tests-").FullName;

    private readonly List<IAsyncDisposable> _hosts = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var opened in _hosts)
        {
            try
            {
                await opened.DisposeAsync();
            }
            catch (AggregateException)
            {
                // Closing is checked by the tests that look at it.
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    private static List<SemanticNode> Password() =>
        [new SemanticNode(new NodeRef("password", ""), Role: "textbox", Name: "Password", Text: "")];

    private async Task<Context> HostOf(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            (IEngine)engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _hosts.Add(opened);
        return opened;
    }

    private async Task<Context> FixtureHostOf(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _hosts.Add(opened);
        return opened;
    }

    // The port's context also holds the engine's members as Members<T>, so the gadget is read there, and its Name/Target are the
    // one C# class's, where upstream's launched context has neither.
    [Fact]
    public async Task Launches_straight_into_a_context_with_screen_storage_and_the_engine_members_and_create_opens_siblings_at_once()
    {
        var fake = new CoreFakeEngine(
            scene:
            [
                new SemanticNode(
                    new NodeRef("price", ""),
                    Role: "text",
                    Name: "Price",
                    Text: "39,000",
                    TestId: "sale-price"
                ),
            ]
        );
        var context = await FixtureHostOf(fake, new LaunchOptions { App = FakeApp });

        Assert.Equal("fake", context.Platform);
        await context.Screen.NavigateAsync("/");
        Assert.Equal("39,000", await context.Screen.GetByTestId("sale-price").TextContentAsync());
        Assert.Equal("gadget on fake", context.Members<CoreFakeFixtures>().Gadget);
        Assert.IsType<ContextStorage>(context.Storage);
        Assert.NotNull(context.Agent);
        // None of the host and session members launch() replaced.
        Assert.Null(typeof(Context).GetMethod("NewSessionAsync"));
        Assert.Null(typeof(Context).GetMethod("SaveStateAsync"));
        Assert.Null(typeof(Context).GetMethod("SetDefaultTimeout"));
        Assert.Null(typeof(Context).GetMethod("Secret"));
        // Siblings open beside the first, any number at once, each on its own handle.
        var siblings = await Task.WhenAll(
            context.CreateAsync(new ContextOptions()),
            context.CreateAsync(new ContextOptions())
        );
        var second = siblings[0];
        var third = siblings[1];
        Assert.Equal(3, fake.Starts);
        await second.CloseAsync();
        await second.CloseAsync();
        await context.CloseAsync();
        Assert.Equal(3, fake.Starts);
        Assert.Equal(2, fake.Disposes);
        Assert.Equal(0, fake.WorkerDisposes);
        Assert.Equal(
            "CANCELLED",
            (await Assert.ThrowsAnyAsync<E2EException>(() => context.CreateAsync(new ContextOptions()))).Code
        );
        await third.Screen.NavigateAsync("/");
        Assert.Equal("39,000", await third.Screen.GetByTestId("sale-price").TextContentAsync());
        var fourth = await third.CreateAsync(new ContextOptions());
        await third.CloseAsync();
        Assert.Equal(
            "CANCELLED",
            (await Assert.ThrowsAnyAsync<E2EException>(() => third.Screen.GetByTestId("sale-price").CountAsync())).Code
        );
        await fourth.Screen.NavigateAsync("/");
        await fourth.CloseAsync();
        Assert.Equal(4, fake.Starts);
        Assert.Equal(4, fake.Disposes);
        Assert.Equal(1, fake.WorkerDisposes);
    }

    // .NET-only, the inverted case of upstream's `refuses an engine's context member named as a core one, and opens nothing it would have
    // shadowed` (core.test.ts, e2e-inc/e2e#2969, #3683): upstream copies the engine's members onto the launched context and refuses a
    // `dispose` member with INVALID_CONFIG after opening the handle; a C# context takes no members at run time, so the launched context opens,
    // the members stay on their own object, and the core members keep their names.
    [Fact]
    public async Task Opens_a_launched_context_whose_engine_members_are_named_like_core_ones()
    {
        var extendCalls = 0;
        var engine = TestEngines.Of("fake", () => new EngineSessionHandle
            {
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Extend = (_, _) =>
                {
                    extendCalls++;
                    return new EngineExtension { Context = new CoreNamedMembers() };
                },
            });
        var context = await Launch.LaunchAsync(
            engine,
            new LaunchOptions { Cwd = _dir, Env = new Dictionary<string, string?>() }
        );
        _hosts.Add(context);

        var members = context.Members<CoreNamedMembers>();
        Assert.Equal("engine dispose", members.Dispose);
        Assert.Equal("engine name", members.Name);
        Assert.Equal("engine platform", members.Platform);
        Assert.Equal("fake", context.Platform);
        Assert.NotEqual(members.Name, context.Name);
        Assert.IsType<ContextStorage>(context.Storage);
        Assert.Equal(1, extendCalls);
        await context.DisposeAsync();
    }

    private sealed class CoreNamedMembers
    {
        public string Dispose => "engine dispose";

        public string Name => "engine name";

        public string Platform => "engine platform";
    }

    [Fact]
    public async Task Prepares_lazily_shares_a_single_start_across_concurrent_launches_and_owns_outstanding_contexts()
    {
        var fake = new CoreFakeEngine(
            scene:
            [
                new SemanticNode(
                    new NodeRef("price", ""),
                    Role: "text",
                    Name: "Price",
                    Text: "39,000",
                    TestId: "sale-price"
                ),
            ]
        );
        await using var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                Cwd = _dir,
                App = FakeApp,
                Env = new Dictionary<string, string?>(),
            }
        );
        Assert.Empty(fake.Events);
        var clients = await Task.WhenAll(
            Launch.LaunchAsync(runtime, new ContextOptions { Name = "alice" }),
            Launch.LaunchAsync(runtime, new ContextOptions { Name = "bob" })
        );
        var alice = clients[0];
        var bob = clients[1];
        Assert.Single(fake.Events, name => name == "init");
        Assert.Equal(2, fake.Starts);
        await alice.DisposeAsync();
        await alice.DisposeAsync();
        await bob.App.OpenAsync();
        Assert.Equal("39,000", await bob.Screen.GetByTestId("sale-price").TextContentAsync());
        await bob.DisposeAsync();
        Assert.Equal(2, fake.Disposes);
        Assert.Equal(0, fake.Stats().Disposes);
        var next = await Launch.LaunchAsync(runtime);
        await next.App.OpenAsync();
        var closing = runtime.DisposeAsync().AsTask();
        Assert.Same(closing, runtime.DisposeAsync().AsTask());
        await closing;
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() =>
            next.Screen.GetByTestId("sale-price").CountAsync()
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        cancelled = await Assert.ThrowsAnyAsync<E2EException>(() => Launch.LaunchAsync(runtime));
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Equal(1, fake.Stats().Inits);
        Assert.Equal(3, fake.Starts);
        Assert.Equal(3, fake.Disposes);
        Assert.Equal(1, fake.Stats().Disposes);
        Assert.Single(fake.Events, name => name == "dispose");
    }

    [Fact]
    public async Task Snapshots_overrides_before_startup_and_passes_them_to_runtime_launch()
    {
        var received = new List<object?>();
        var fake = new CoreFakeEngine { OnStart = options => received.Add(options.Overrides) };
        await using var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                Cwd = _dir,
                App = FakeApp,
                Env = new Dictionary<string, string?>(),
            }
        );
        var options = new CoreOverrides { Viewport = new CoreViewport { Width = 390 } };
        var opening = Launch.LaunchAsync(runtime, new ContextOptions { Overrides = options });
        options.Viewport.Width = 1200;
        await opening;
        await Launch.LaunchAsync(runtime, new ContextOptions { Overrides = options });
        var secret = new CoreOverrides
        {
            Viewport = options.Viewport,
            Locale = options.Locale,
            Password = Secret.Create("PASSWORD", "hunter2-hunter2", "generic-secret"),
        };
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Overrides = secret })
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Equal(
            [(390, null, null), (1200, null, null)],
            received
                .Select(Assert.IsType<CoreOverrides>)
                .Select(taken => (taken.Viewport.Width, taken.Viewport.Height, taken.Locale))
        );
    }

    private sealed class CoreOverrides
    {
        public required CoreViewport Viewport { get; init; }

        public string? Locale { get; init; }

        public Secret? Password { get; init; }
    }

    private sealed class CoreViewport
    {
        public int Width { get; set; }

        public int? Height { get; init; }
    }

    [Fact]
    public async Task RunsPastScreenPauseRightAwayInAProgram()
    {
        var fake = new CoreFakeEngine(
            scene:
            [
                new SemanticNode(
                    new NodeRef("price", ""),
                    Role: "text",
                    Name: "Price",
                    Text: "39,000",
                    TestId: "sale-price"
                ),
            ]
        );
        var context = await FixtureHostOf(fake, new LaunchOptions { App = FakeApp });
        await context.Screen.NavigateAsync("/");
        await context.Screen.PauseAsync();
        Assert.Equal("39,000", await context.Screen.GetByTestId("sale-price").TextContentAsync());
    }

    [Fact]
    public async Task HasNoDeadlineEvenWhenAContextStaysOpenPast249Days()
    {
        // Upstream mocks Date.now past the largest timer (2^31 ms); the port's launched contexts read LaunchOptions.Clock.
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var fake = new CoreFakeEngine();
        var context = await HostOf(fake, new LaunchOptions { Clock = clock });
        clock.Advance(TimeSpan.FromMilliseconds(2_147_483_648));
        await context.CloseAsync();
    }

    [Fact]
    public async Task Lets_two_launches_share_one_engine_instance_each_on_a_worker_scope_of_its_own()
    {
        var fake = new CoreFakeEngine();
        var first = await HostOf(fake);
        var second = await HostOf(fake);
        await first.CloseAsync();

        // The engine's worker is shut down by the last launch that shares it, not by the first.
        Assert.Equal(0, fake.WorkerDisposes);

        // The second launch still opens a sibling once the first closed.
        var again = await second.CreateAsync(new ContextOptions());
        await again.CloseAsync();
        await second.CloseAsync();

        Assert.Equal(1, fake.WorkerDisposes);
        Assert.Equal(3, fake.Starts);
        Assert.Equal(3, fake.Disposes);
        Assert.Equal(2, fake.Stats().Inits);
        // What both launches prepared is released once, by the last launch to close.
        Assert.Equal(1, fake.Stats().Disposes);
    }

    // Partial: C# has no way to hand a prepared launch a shared setting such as appIdentity, which ContextOptions lacks. The settings it has that
    // a client may not give a prepared launch, a test's Target and Session, are refused before the runtime starts.
    [Fact]
    public async Task Partial_Rejects_shared_settings_on_a_prepared_launch_before_starting_the_runtime()
    {
        var fake = new CoreFakeEngine();
        await using var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Target = "shop" })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Empty(fake.Events);
        await Launch.LaunchAsync(runtime);
        Assert.Equal((1, 1), (fake.Stats().Inits, fake.Starts));
    }

    [Fact]
    public async Task Starts_independent_runtimes_for_two_ordinary_launches_of_the_same_engine()
    {
        var fake = new RuntimeFake();
        var options = new LaunchOptions { Cwd = _dir, Env = new Dictionary<string, string?>() };
        var first = await Launch.LaunchAsync(fake.Engine, options);
        _hosts.Add(first);
        var second = await Launch.LaunchAsync(fake.Engine, options);
        _hosts.Add(second);
        Assert.Equal((2, 2, 0), (fake.Starts, fake.Opens, fake.Disposes));
        await first.CloseAsync();
        Assert.Equal((2, 2, 1, 1), (fake.Starts, fake.Opens, fake.Closes, fake.Disposes));
        await second.CloseAsync();
        Assert.Equal((2, 2), (fake.Closes, fake.Disposes));
    }

    [Fact]
    public async Task Gives_a_context_the_engines_screens_acted_on_and_read_each_by_itself()
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                Shop = true,
                Navigation = true,
            }
        );
        var opened = await Launch.LaunchAsync(
            fake.Handle,
            new LaunchOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _hosts.Add(opened);
        var context = Assert.IsAssignableFrom<WindowContext>(opened);
        Assert.Equal("fake", context.Platform);
        await context.Screen.NavigateAsync("/");
        fake.Windows!.Add("Popup");
        var screens = await context.ScreensAsync();
        var first = screens[0];
        var popup = screens[1];
        var titles = new[] { await first.TitleAsync(), await popup.TitleAsync() };
        Assert.Equal(["Main", "Popup"], titles);
        await popup.GetByRole("button", "Add to cart").TapAsync();
        var popupCart = await popup.GetByRole("region", "Cart").IsVisibleAsync();
        var firstCart = await context.Screen.GetByRole("region", "Cart").IsVisibleAsync();
        Assert.Equal((true, false), (popupCart, firstCart));
    }

    [Fact]
    public async Task Retires_a_runtime_when_a_failed_launch_cannot_dispose_of_its_handle()
    {
        var fake = new LaunchFailureEngine(onEndAttempt: () =>
            throw new InvalidOperationException("isolation did not close")
        );
        var worker = await Standalone.OpenWorkerAsync(
            new StandaloneHostOptions
            {
                EngineHandle = fake.Handle,
                TargetName = "kiosk",
                ProjectRoot = _dir,
            },
            new AttemptPolicy { Launched = _ => throw new InvalidOperationException("fixtures broke") }
        );
        var attempt = new E2ESessionOptions
        {
            ResultsDirectory = Path.Combine(_dir, "results"),
            TargetName = "kiosk",
            EngineHandle = fake.Handle,
            CacheEnabled = false,
            TestTitle = "retire",
        };
        var failed = await Assert.ThrowsAnyAsync<Exception>(() => worker.OpenAttemptAsync(attempt));
        Assert.Contains("fixtures broke", failed.Message, StringComparison.Ordinal);

        var reuse = await Assert.ThrowsAsync<EngineException>(() => worker.OpenAttemptAsync(attempt));
        Assert.Equal("ENGINE_FAILURE", reuse.Code);
        Assert.Equal((1, 1, 1), (fake.AttemptsStarted, fake.AttemptsEnded, fake.Disposes));
        Assert.Contains(
            "isolation did not close",
            string.Join("\n", (await worker.CloseAsync()).Select(error => error.Message)),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_the_downloads_a_context_reported_before_it_was_disposed_of_and_none_the_engine_reports_after()
    {
        var fake = new FakeScreensEngine();
        var artifactsDir = Path.Combine(_dir, "kept");
        await using var runtime = Launch.Prepare(
            fake.Handle,
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                ArtifactsDir = artifactsDir,
                Secrets = new Dictionary<string, string?> { ["KEY"] = "private-download-token" },
            }
        );
        var context = await Launch.LaunchAsync(runtime);
        var sibling = await Launch.LaunchAsync(runtime);
        await fake.EmitDownloadAsync(1, "before: private-download-token", "before.txt");
        await sibling.CloseAsync();
        await fake.EmitDownloadAsync(1, "after.txt", "after.txt");
        await context.CloseAsync();

        var kept = Directory
            .EnumerateFiles(artifactsDir, "*", SearchOption.AllDirectories)
            .Where(entry => Regex.IsMatch(entry, @"[\\/]downloads[\\/]"))
            .Select(File.ReadAllText)
            .ToList();
        Assert.Equal(["before: <secret:KEY>"], kept);
    }

    [Fact]
    public async Task Fails_a_launch_and_its_close_together_when_the_attempt_cannot_end()
    {
        var fake = new LaunchFailureEngine(
            onStartAttempt: index =>
                index == 0 ? throw new InvalidOperationException("launch broke") : Task.CompletedTask,
            onEndAttempt: () => throw new InvalidOperationException("isolation did not close")
        );
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            Launch.LaunchAsync(fake.Handle, new LaunchOptions { Cwd = _dir, Env = new Dictionary<string, string?>() })
        );
        Assert.Contains("launch broke", failure.Message);
        Assert.Contains("isolation did not close", failure.Message);
        Assert.Equal(1, fake.AttemptsStarted);
        Assert.Equal(1, fake.AttemptsEnded);
        Assert.Equal(1, fake.Disposes);
    }

    // .NET-only: the handle overload's own happy path, launching straight into a context.
    [Fact]
    public async Task Lets_a_launch_over_an_engine_handle_open_and_close_a_context()
    {
        var fake = new LaunchFailureEngine();
        var context = await Launch.LaunchAsync(
            fake.Handle,
            new LaunchOptions { Cwd = _dir, Env = new Dictionary<string, string?>() }
        );
        _hosts.Add(context);

        Assert.Equal("toy", context.Platform);
        await context.CloseAsync();

        Assert.Equal(1, fake.AttemptsStarted);
        Assert.Equal(1, fake.Disposes);
        Assert.Equal(1, fake.Finishes);
    }

    [Fact]
    public async Task Hands_onEvent_the_engines_notices_redacted_the_apps_events_and_background_failures_and_ignores_what_it_throws()
    {
        var fake = new CoreFakeEngine
        {
            OnStart = options => options.OnEvent!(new EngineEvent.Notice("booting with launch-notice-token-1")),
        };
        var heard = new List<SessionEvent>();
        var opened = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["NOTICE_TOKEN"] = "launch-notice-token-1" },
                OnEvent = heardEvent =>
                {
                    heard.Add(heardEvent);
                    throw new InvalidOperationException("the listener broke");
                },
            }
        );
        var session = opened;
        fake.Emit(0, new EngineEvent.Notice("leased launch-notice-token-1"));
        fake.Emit(0, new EngineEvent.Console(AppLogLevel.Error, "boom"));
        fake.Emit(0, new EngineEvent.Download(Blob.FromBytes([97]), "a.txt"));
        fake.Emit(0, new EngineEvent.Failure(new InvalidOperationException("a route handler threw")));
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => session.CloseAsync());

        Assert.Contains("a route handler threw", failure.Message, StringComparison.Ordinal);
        Assert.Equal(
            [
                typeof(SessionEvent.Notice),
                typeof(SessionEvent.Notice),
                typeof(SessionEvent.Console),
                typeof(SessionEvent.Failure),
            ],
            heard.Select(heardEvent => heardEvent.GetType())
        );
        var notices = heard.OfType<SessionEvent.Notice>().Select(notice => notice.Message).ToList();
        Assert.Equal(["booting with <secret:NOTICE_TOKEN>", "leased <secret:NOTICE_TOKEN>"], notices);
        Assert.DoesNotContain("launch-notice-token-1", string.Join("\n", notices), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Hands_onEvent_the_apps_events_with_every_secret_redacted_and_ignores_a_listener_that_throws()
    {
        var fake = new CoreFakeEngine();
        var heard = new List<SessionEvent>();
        var opened = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["API_TOKEN"] = "launch-event-token-1" },
                OnEvent = heardEvent =>
                {
                    heard.Add(heardEvent);
                    throw new InvalidOperationException("the listener broke");
                },
            }
        );
        var session = opened;
        fake.Emit(0, new EngineEvent.Console(AppLogLevel.Error, "token launch-event-token-1"));
        fake.Emit(0, new EngineEvent.Network("GET", "https://app.test/?t=launch-event-token-1", 500));
        fake.Emit(0, new EngineEvent.Navigation("navigated to /?t=launch-event-token-1"));
        await session.CloseAsync();

        Assert.Equal(
            [typeof(SessionEvent.Console), typeof(SessionEvent.Network), typeof(SessionEvent.Navigation)],
            heard.Select(heardEvent => heardEvent.GetType())
        );
        Assert.Contains(new SessionEvent.Network("GET", "https://app.test/?t=<secret:API_TOKEN>", 500), heard);
        Assert.DoesNotContain(
            "launch-event-token-1",
            string.Join("\n", heard.Select(heardEvent => heardEvent.ToString())),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Redacts_a_basic_auth_password_an_app_prints_while_it_starts_before_OnEvent_hears_it()
    {
        var fake = new CoreFakeEngine { StartupLogLine = "booting with unique-password-123" };
        var heard = new List<SessionEvent>();
        var opened = await HostOf(
            fake,
            new LaunchOptions
            {
                App = new LaunchApp
                {
                    Url = "http://127.0.0.1:4500",
                    BasicAuth = new EngineBasicAuth("admin", "unique-password-123"),
                },
                OnEvent = heard.Add,
            }
        );
        var session = opened;
        await session.CloseAsync();

        Assert.NotEmpty(heard);
        Assert.DoesNotContain(
            "unique-password-123",
            string.Join("\n", heard.Select(heardEvent => heardEvent.ToString())),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Hands_the_engine_of_each_launch_a_token_of_its_own_and_leaves_the_target_named_as_the_program_wrote_it()
    {
        var fakes = new[] { new CoreFakeEngine(), new CoreFakeEngine(), new CoreFakeEngine() };
        var opened = await Task.WhenAll(fakes.Take(2).Select(fake => HostOf(fake)));
        opened = [.. opened, await HostOf(fakes[2])];
        foreach (var context in opened)
        {
            await context.CloseAsync();
        }

        var ids = fakes.Select(fake => fake.InitInfos[0].HostId).ToList();
        Assert.Equal(3, ids.Distinct().Count());
        foreach (var id in ids)
        {
            Assert.Matches(@"\A[0-9a-f]{24}\z", id);
        }

        Assert.Equal(["fake", "fake", "fake"], fakes.Select(fake => fake.InitInfos[0].TargetName));

        // Prepare, init, and finish of one launch see one token.
        var hooks = new CoreFakeEngine();
        var single = await HostOf(hooks);
        await single.CloseAsync();
        var seen = hooks.HostIds;
        Assert.Equal(3, seen.Count);
        Assert.Matches(@"\A[0-9a-f]{24}\z", seen[0]);
        Assert.Single(seen.Distinct());

        // Launches from two copies of the library share the process and load their own copy of the module.
        var copyIds = await Task.WhenAll(
            Enumerable
                .Range(0, 2)
                .Select(async index =>
                    await IsolatedHost.HostIdFromOwnCopyAsync(
                        Directory.CreateDirectory(Path.Combine(_dir, $"copy-{index}")).FullName
                    )
                )
        );
        Assert.Matches(@"\A[0-9a-f]{24}\z", copyIds[0]);
        Assert.Matches(@"\A[0-9a-f]{24}\z", copyIds[1]);
        Assert.NotEqual(copyIds[0], copyIds[1]);
    }

    [Fact]
    public async Task Names_a_workers_artifact_folders_after_its_token_so_a_platform_that_is_a_secrets_value_never_reaches_a_path()
    {
        var secret = "private-label";
        var artifactsDir = Path.Combine(_dir, "kept");
        var opened = await HostOf(
            new CoreFakeEngine(platform: secret),
            new LaunchOptions
            {
                Secrets = new Dictionary<string, string?> { ["LABEL"] = secret },
                ArtifactsDir = artifactsDir,
            }
        );
        await opened.CloseAsync();
        var entries = Directory
            .EnumerateFileSystemEntries(artifactsDir, "*", SearchOption.AllDirectories)
            .Select(entry => Path.GetRelativePath(artifactsDir, entry))
            .ToList();
        Assert.Contains(entries, entry => Regex.IsMatch(entry, @"(^|[\\/])core[\\/]host-[0-9a-f]{24}-[^\\/]+$"));
        Assert.DoesNotContain(entries, entry => entry.Contains(secret, StringComparison.Ordinal));
    }

    // Partial: C# types an engine and an app, so a non-engine and an app key the config does not take cannot be passed. Checked: a missing engine,
    // an engine with no platform, and a relative ArtifactsDir resolving from Cwd.
    [Fact]
    public async Task Partial_Refuses_what_is_not_an_engine_and_a_relative_artifactsDir_resolves_from_cwd()
    {
        var missing = await Assert.ThrowsAsync<TestException>(() => Launch.LaunchAsync((IEngine)null!));
        Assert.Equal("INVALID_ARGUMENT", missing.Code);
        Assert.Contains("launch takes an engine", missing.Message, StringComparison.Ordinal);
        var missingHandle = await Assert.ThrowsAsync<TestException>(() => Launch.LaunchAsync((EngineHandle)null!));
        Assert.Equal("INVALID_ARGUMENT", missingHandle.Code);
        Assert.Contains("launch takes an engine", missingHandle.Message, StringComparison.Ordinal);
        var blank = await Assert.ThrowsAsync<TestException>(() =>
            Launch.LaunchAsync(
                new Engine<object>
                {
                    Name = "toy",
                    Version = "1.0.0",
                    Platform = "",
                    AppIdentity = (_, _) => "toy",
                }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", blank.Code);
        Assert.Contains("engine \"toy\": platform must be a non-empty string", blank.Message, StringComparison.Ordinal);

        var badEnvironment = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(
                (IEngine)new CoreFakeEngine(),
                new LaunchOptions
                {
                    Environment = "preview",
                    Cwd = _dir,
                    Env = new Dictionary<string, string?>(),
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", badEnvironment.Code);
        Assert.Contains(
            "launch environment must be one of test, staging, production",
            badEnvironment.Message,
            StringComparison.Ordinal
        );

        var opened = await HostOf(new CoreFakeEngine(), new LaunchOptions { App = FakeApp, ArtifactsDir = "shots" });
        var session = opened;
        await session.Screen.NavigateAsync("/");

        Assert.Contains(
            Path.Combine(_dir, "shots"),
            await session.Screen.ScreenshotAsync("product"),
            StringComparison.Ordinal
        );
        await session.CloseAsync();
    }

    [Fact]
    public async Task Says_a_disposed_context_is_disposed_of_and_redacts_a_secret_from_the_error_an_operation_throws()
    {
        var fake = new CoreFakeEngine(
            scene:
            [
                new SemanticNode(new NodeRef("add", ""), Role: "button", Name: "Add to cart"),
                new SemanticNode(
                    new NodeRef("price", ""),
                    Role: "text",
                    Name: "Price",
                    Text: "$9",
                    TestId: "sale-price"
                ),
            ]
        )
        {
            OnNavigate = url =>
                url.EndsWith("/broken", StringComparison.Ordinal)
                    ? new InvalidOperationException("the page printed hunter2-secret and stopped")
                    : null,
        };
        var opened = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SHOP_PASSWORD"] = "hunter2-secret" },
            }
        );
        var session = opened;

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => session.Screen.NavigateAsync("/broken"));

        // Whatever an engine throws reaches the program with a code.
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("the page printed", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2-secret", failure.ToString(), StringComparison.Ordinal);
        await session.CloseAsync();

        var tap = await Assert.ThrowsAnyAsync<E2EException>(() =>
            session.Screen.GetByRole("button", "Add to cart").TapAsync()
        );
        Assert.Equal("CANCELLED", tap.Code);
        Assert.Contains("the context is disposed of", tap.Message, StringComparison.Ordinal);
        Assert.Equal(
            "CANCELLED",
            (await Assert.ThrowsAnyAsync<E2EException>(() => session.Screen.NavigateAsync("/"))).Code
        );
        // A read reaches the engine with no step around it, and says the same.
        var count = await Assert.ThrowsAnyAsync<E2EException>(() =>
            session.Screen.GetByTestId("sale-price").CountAsync()
        );
        Assert.Equal("CANCELLED", count.Code);
        Assert.Equal("the context is disposed of", count.Message);
    }

    [Fact]
    public async Task Redacts_the_screenshot_path_of_an_agent_error_an_operation_throws()
    {
        var fake = new CoreFakeEngine
        {
            OnNavigate = _ => new AgentException("ACTION_FAILED", "the step failed", false)
            {
                Screenshot = "/artifacts/hunter2-secret/failure.png",
            },
        };
        var session = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SHOP_PASSWORD"] = "hunter2-secret" },
            }
        );

        var failure = await Assert.ThrowsAnyAsync<AgentException>(() => session.Screen.NavigateAsync("/broken"));

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal("/artifacts/<secret:SHOP_PASSWORD>/failure.png", failure.Screenshot);
        await session.CloseAsync();
    }

    [Fact]
    public async Task Cancels_only_the_closing_contexts_running_calls_each_by_name_at_its_own_line()
    {
        var slow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new CoreFakeEngine(
            scene:
            [
                new SemanticNode(
                    new NodeRef("price", ""),
                    Role: "text",
                    Name: "Price",
                    Text: "$9",
                    TestId: "sale-price"
                ),
            ]
        )
        {
            OnNavigateTask = url => url.EndsWith("/slow", StringComparison.Ordinal) ? slow.Task : null,
        };
        await using var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                Cwd = _dir,
                App = FakeApp,
                Env = new Dictionary<string, string?>(),
            }
        );
        var root = await Launch.LaunchAsync(runtime);
        var sibling = await Launch.LaunchAsync(runtime);
        await sibling.Screen.NavigateAsync("/");
        var missing = sibling.Screen.GetByRole("button", "Missing");
        static async Task<Exception?> Failed(Task call)
        {
            try
            {
                await call;
                return null;
            }
            catch (Exception cause)
            {
                return cause;
            }
        }

        // A step that returns its own task and one an async method wraps end the same way.
        var tap = Failed(missing.TapAsync());
        var wait = Failed(missing.WaitForAsync());

        // Closing is how a program cancels: what it cut is the caller's to handle, never a failure of the close.
        await sibling.CloseAsync();
        foreach (var (failure, api) in new[] { (await tap, "locator.tap"), (await wait, "locator.waitFor") })
        {
            var cut = Assert.IsAssignableFrom<E2EException>(failure);
            Assert.Equal("CANCELLED", cut.Code);
            Assert.StartsWith(
                "the context was disposed of while " + api + " \"",
                cut.Message,
                StringComparison.Ordinal
            );
            Assert.EndsWith("\" was running", cut.Message, StringComparison.Ordinal);
            Assert.Contains(nameof(CoreTests), cut.StackTrace, StringComparison.Ordinal);
        }

        var next = await Launch.LaunchAsync(runtime);
        var open = Failed(next.Screen.NavigateAsync("/slow"));
        var own = Failed(root.Screen.NavigateAsync("/slow"));
        await root.CloseAsync();
        slow.SetResult();
        var cutOwn = Assert.IsAssignableFrom<E2EException>(await own);
        Assert.Equal("CANCELLED", cutOwn.Code);
        Assert.Equal("the context was disposed of while screen.navigate \"/slow\" was running", cutOwn.Message);
        Assert.Null(await open);
        await next.CloseAsync();

        // A call made after the dispose has nothing to name.
        var after = await Assert.ThrowsAnyAsync<E2EException>(() => next.Screen.NavigateAsync("/"));
        Assert.Equal("CANCELLED", after.Code);
        Assert.Equal("the context is disposed of", after.Message);
    }

    [Fact]
    public async Task Restores_a_storage_Blob_across_shared_and_independent_runtimes()
    {
        var fake = new CoreFakeEngine(state: true);
        await using var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                Cwd = _dir,
                App = FakeApp,
                Env = new Dictionary<string, string?>(),
            }
        );
        var context = await Launch.LaunchAsync(runtime);
        var storage = await context.Storage.GetAsync();
        Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(await storage.ToArrayAsync()));

        var sibling = await Launch.LaunchAsync(runtime, new ContextOptions { Storage = storage });
        await sibling.Storage.SetAsync(storage);
        // An engine with no reset cannot clear, and says so with nothing of its own attached.
        var clear = await Assert.ThrowsAsync<ConfigurationException>(() => sibling.Storage.ClearAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", clear.Code);
        await sibling.CloseAsync();
        var relaunched = await Launch.LaunchAsync(
            (IEngine)fake,
            new LaunchOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Storage = storage,
            }
        );
        _hosts.Add(relaunched);
        await relaunched.CloseAsync();
        Assert.Equal(3, fake.RestoredStates.Count);
        foreach (var restored in fake.RestoredStates)
        {
            Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(await restored.Data.ToArrayAsync()));
        }

        // Upstream's context.storage.set('saved'): the .NET port's typed storage always passes, so the refusal stands for a null.
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.SetAsync(null!))).Code
        );
        await context.CloseAsync();
    }

    [Fact]
    public async Task Refuses_an_aborted_launch_signal_with_CANCELLED_before_the_engine_prepares()
    {
        var fake = new CoreFakeEngine();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(
                (IEngine)fake,
                new LaunchOptions
                {
                    App = FakeApp,
                    Cwd = _dir,
                    Env = new Dictionary<string, string?>(),
                    Signal = cancelled.Token,
                }
            )
        );

        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal(0, fake.Starts);
    }

    [Fact]
    public async Task Fails_a_storage_read_with_the_error_classified_and_redacted_carrying_no_engine_cause()
    {
        var fake = new CoreFakeEngine(state: true)
        {
            OnCapture = () => new InvalidOperationException("capture failed with capture-secret-123"),
        };
        var context = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["CAPTURE"] = "capture-secret-123" },
            }
        );

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.GetAsync());

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.DoesNotContain("capture-secret-123", failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
        await context.CloseAsync();
    }

    [Fact]
    public async Task Redacts_in_each_context_the_values_every_other_launch_was_given_while_it_is_open()
    {
        const string browserSecret = "browser-only-secret-5511";
        const string phoneSecret = "phone-only-secret-8823";
        static CoreFakeEngine Showing(string text, bool state = false) =>
            new([new SemanticNode(new NodeRef("echo", ""), Role: "paragraph", Name: "", Text: text)], state: state);

        var browser = await HostOf(
            Showing($"the phone sent {phoneSecret}", state: true),
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["BROWSER"] = browserSecret },
                Timeout = TimeSpan.FromMilliseconds(200),
            }
        );
        await browser.Screen.NavigateAsync("/");
        Assert.Contains(phoneSecret, await browser.Screen.TreeAsync(), StringComparison.Ordinal);

        // A context opened before the other launch redacts its values from the moment it declares them; one opened after does too.
        await using var runtime = Launch.Prepare(
            (IEngine)Showing($"the browser sent {browserSecret}"),
            new PrepareOptions
            {
                Cwd = _dir,
                App = FakeApp,
                Env = new Dictionary<string, string?>(),
                Secrets = new Dictionary<string, string?> { ["PHONE"] = phoneSecret },
            }
        );
        var phone = await Launch.LaunchAsync(runtime);
        Assert.Contains("the phone sent <secret:PHONE>", await browser.Screen.TreeAsync(), StringComparison.Ordinal);
        await phone.Screen.NavigateAsync("/");
        Assert.Contains("the browser sent <secret:BROWSER>", await phone.Screen.TreeAsync(), StringComparison.Ordinal);

        var failure = await Assert.ThrowsAsync<TestException>(() => browser.Screen.GetByText(phoneSecret).TapAsync());
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Contains("<secret:PHONE>", failure.Message, StringComparison.Ordinal);
        Assert.Contains("<secret:PHONE>", failure.Details?.Locator, StringComparison.Ordinal);
        Assert.DoesNotContain(
            phoneSecret,
            $"{failure.Message} {failure.StackTrace} {System.Text.Json.JsonSerializer.Serialize(failure.Details)}",
            StringComparison.Ordinal
        );

        var sibling = await Launch.LaunchAsync(runtime);
        await phone.CloseAsync();
        Assert.Contains("the phone sent <secret:PHONE>", await browser.Screen.TreeAsync(), StringComparison.Ordinal);
        await sibling.CloseAsync();
        await runtime.DisposeAsync();
        Assert.Contains(phoneSecret, await browser.Screen.TreeAsync(), StringComparison.Ordinal);
    }

    // The secrets a Blob's facts carry restore with it: a launch given none of them still redacts what the app echoes.
    [Fact]
    public async Task Carries_every_secret_value_a_storage_Blob_knew_so_a_launch_without_them_still_redacts_what_the_app_echoes()
    {
        var saving = await HostOf(
            new CoreFakeEngine(Password(), state: true),
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SHOP_PASSWORD"] = "hunter2-secret" },
            }
        );
        await saving.Screen.NavigateAsync("/");
        await saving
            .Screen.GetByRole("textbox", "Password")
            .FillAsync(Secret.Create("SHOP_PASSWORD", "hunter2-secret"));
        var storage = await saving.Storage.GetAsync();
        await saving.CloseAsync();

        var echo = new CoreFakeEngine(
            [new SemanticNode(new NodeRef("echo", ""), Role: "paragraph", Name: "", Text: "remembered hunter2-secret")],
            state: true
        );
        var restoring = await HostOf(echo, new LaunchOptions { App = FakeApp, Storage = storage });
        await restoring.Screen.NavigateAsync("/");

        var tree = await restoring.Screen.TreeAsync();
        Assert.Contains("remembered", tree, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2-secret", tree, StringComparison.Ordinal);
        await restoring.CloseAsync();
    }

    [Fact]
    public async Task Hands_secrets_out_by_name_and_redacts_their_values_from_what_the_screen_reads()
    {
        var fake = new CoreFakeEngine(Password());
        var context = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SHOP_PASSWORD"] = "hunter2-secret" },
            }
        );
        await context.Screen.NavigateAsync("/");

        var nope = await Assert.ThrowsAsync<TestException>(() =>
            context.Screen.GetByRole("textbox", "Password").FillAsync(context.Secrets.Get("NOPE"))
        );
        Assert.Equal("SECRET_UNAVAILABLE", nope.Code);
        await context.Screen.GetByRole("textbox", "Password").FillAsync(context.Secrets.Get("SHOP_PASSWORD"));

        var fill = Assert.IsType<LocatorAction.Fill>(Assert.Single(fake.Performed).Action);
        Assert.Equal(("hunter2-secret", true), (fill.Value, fill.Sensitive));
        Assert.DoesNotContain("hunter2-secret", await context.Screen.TreeAsync(), StringComparison.Ordinal);
        await context.CloseAsync();
    }

    [Fact]
    public async Task Bounds_each_operation_by_the_launch_timeout_the_agents_engine_operations_too_with_no_context_deadline()
    {
        var fake = new CoreFakeEngine();
        var observer = new TestExecutor("observer", async (context, _) =>
        {
            await context.ObserveAsync();
            return ExecutorKit.Passed("looked");
        });
        var context = await HostOf(
            fake,
            new LaunchOptions
            {
                App = FakeApp,
                Timeout = TimeSpan.FromMilliseconds(200),
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = observer },
                },
            }
        );
        await context.Screen.NavigateAsync("/");

        var started = DateTime.UtcNow;
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            context.Screen.GetByRole("button", "Missing").TapAsync()
        );

        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.Equal(
            "INVALID_ARGUMENT",
            (
                await Assert.ThrowsAsync<TestException>(() =>
                    Launch.LaunchAsync(
                        (IEngine)fake,
                        new LaunchOptions
                        {
                            Timeout = TimeSpan.Zero,
                            Cwd = _dir,
                            Env = new Dictionary<string, string?>(),
                        }
                    )
                )
            ).Code
        );

        // The agent's engine operations take the same.
        var before = fake.Operations.Count;
        await context.Agent.ActAsync("look at the page");
        var observes = fake.Operations.Skip(before).Where(operation => operation.Method == "observe").ToList();
        Assert.NotEmpty(observes);
        foreach (var operation in observes)
        {
            Assert.True(operation.Timeout <= TimeSpan.FromMilliseconds(200));
        }

        await context.CloseAsync();
    }

    [Fact]
    public async Task Hands_screen_navigate_path_to_a_device_engine_as_written_for_its_navigate_to_resolve_against_its_link_base()
    {
        var fake = new CoreFakeEngine(device: true, links: true);
        var context = await HostOf(
            fake,
            new LaunchOptions
            {
                App = new LaunchApp { BundleId = "com.example.shop", LinkBase = "shopapp://" },
            }
        );
        await context.Screen.NavigateAsync("/products/A-1001");
        await context.Screen.NavigateAsync("https://shop.example.com/orders/42");
        Assert.Equal(["/products/A-1001", "https://shop.example.com/orders/42"], fake.OpenedLinks);

        var nowhere = await HostOf(
            new CoreFakeEngine(device: true),
            new LaunchOptions { App = new LaunchApp { BundleId = "com.example.shop" } }
        );
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (await Assert.ThrowsAnyAsync<E2EException>(() => nowhere.Screen.NavigateAsync("/orders"))).Code
        );
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (await Assert.ThrowsAnyAsync<E2EException>(() => nowhere.Screen.BackAsync())).Code
        );
    }

    [Fact]
    public async Task Gives_a_navigation_the_long_default_until_launch_sets_a_timeout_which_then_bounds_it_too()
    {
        var app = new LaunchApp { BundleId = "com.example.shop", LinkBase = "shopapp://" };
        async Task<TimeSpan?> OpenTimeout(CoreFakeEngine fake, Context context)
        {
            var before = fake.Operations.Count;
            await context.Screen.NavigateAsync("/cart");
            return fake.Operations.Skip(before).First(operation => operation.Method == "session.openLink").Timeout;
        }

        var plain = new CoreFakeEngine(device: true, links: true);
        var session = await HostOf(plain, new LaunchOptions { App = app });
        Assert.True(await OpenTimeout(plain, session) > TimeSpan.FromSeconds(60));
        await session.CloseAsync();

        var bounded = new CoreFakeEngine(device: true, links: true);
        var launched = await HostOf(bounded, new LaunchOptions { App = app, Timeout = TimeSpan.FromSeconds(5) });
        Assert.True(await OpenTimeout(bounded, launched) <= TimeSpan.FromSeconds(5));
        await launched.CloseAsync();
    }

    [Fact]
    public async Task Only_records_the_passing_checkout_when_a_standalone_test_unexpectedly_passes()
    {
        var project = RunProject.CreateProject();
        try
        {
            var cacheDir = Path.Combine(project.Dir, ".e2e", "cache");
            static async Task Checkout(E2ESession session)
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync("checkout with the coupon");
            }

            async Task<RunOutcome> Run(InMemoryTest test) =>
                await RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        Tests = [test],
                        EngineDefinition = DocumentEngine.Create(ContextAgentTests.Shop()),
                        Config =
                            """{ "actionTimeout": 300, "assertionTimeout": 300, "cache": { "mode": "read-write" } }""",
                        BaseUrl = "https://fixture.test",
                        Agents = new Dictionary<string, AgentOptions>
                        {
                            ["default"] = new AgentOptions { Executor = ContextAgentTests.Scripted().Brain },
                        },
                    }
                );

            var unexpected = await Run(
                new InMemoryTest("unexpected checkout", Checkout) { ExpectedFailure = "planted bug" }
            );
            var unexpectedResult = RunProject.ResultByTitle(unexpected, "unexpected checkout");
            Assert.Equal(E2E.Reports.ResultStatus.Failed, unexpectedResult.Status);
            Assert.Equal("UNEXPECTED_PASS", unexpectedResult.Attempts[0].Error?.Code);

            var expected = await Run(new InMemoryTest("expected failure checkout", async session =>
                {
                    await Checkout(session);
                    await session
                        .Screen.GetByRole("button", "Missing")
                        .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromMilliseconds(100) });
                }) { ExpectedFailure = "planted bug" });
            var expectedResult = RunProject.ResultByTitle(expected, "expected failure checkout");
            Assert.Equal(E2E.Reports.ResultStatus.Passed, expectedResult.Status);
            Assert.Null(expectedResult.Attempts[0].Error);
            Assert.Equal("LOCATOR_NOT_FOUND", expectedResult.Attempts[0].ExpectedFailure?.Error?.Code);

            var ordinary = await Run(new InMemoryTest("ordinary checkout", Checkout));
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(ordinary, "ordinary checkout").Status
            );

            var file = Assert.Single(
                Directory.Exists(cacheDir)
                    ? Directory.EnumerateFiles(cacheDir, RecordingFiles.Pattern, SearchOption.AllDirectories)
                    : []
            );
            var entry = RecordingFiles.ReadFile(file);
            Assert.Contains("ordinary checkout", entry.Test, StringComparison.Ordinal);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
