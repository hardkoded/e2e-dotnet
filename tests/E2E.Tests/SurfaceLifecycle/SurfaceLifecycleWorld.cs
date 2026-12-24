// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AttemptSession;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace E2E.Tests.SurfaceLifecycle;

/// <summary>
/// The web surface over fake Playwright objects (upstream's mocked Playwright surface): a browser context that creates pages,
/// a browser that replaces contexts, and pages whose creation a test can hold to time a page opening out or close the app under it.
/// </summary>
internal sealed class SurfaceLifecycleWorld : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly List<PageModel> _pages = [];
    private readonly string _artifactsDir = Directory.CreateTempSubdirectory("e2e-surface-lifecycle-").FullName;
    private TaskCompletionSource? _entered;
    private TaskCompletionSource? _release;
    private Exception? _failNextContext;
    private int _contextCount;

    public FakeTimeProvider Clock { get; } = new();

    public IEngineSession Session { get; private set; } = null!;

    public ContextModel InitialContext { get; private set; } = null!;

    public Fake<IBrowser> BrowserFake { get; private set; } = null!;

    public int NewContextCalls => Volatile.Read(ref _contextCount);

    /// <summary>Configures each context the browser creates after the first one, such as the candidate a storage restore opens.</summary>
    public Action<ContextModel>? OnNewContext { get; set; }

    public IReadOnlyList<PageModel> Pages
    {
        get
        {
            lock (_gate)
            {
                return [.. _pages];
            }
        }
    }

    public static async Task<SurfaceLifecycleWorld> StartAsync(bool artifacts = false)
    {
        var world = new SurfaceLifecycleWorld();
        world.InitialContext = new ContextModel(world, "context-1");
        var (browser, browserFake) = Fake<IBrowser>.New();
        world._browser = browser;
        world.BrowserFake = browserFake;
        browserFake.Members["get_IsConnected"] = _ => true;
        browserFake.Members["CloseAsync"] = _ => Task.CompletedTask;
        browserFake.Members["NewContextAsync"] = args => world.NewContextAsync((BrowserNewContextOptions?)args[0]);
        var engine = new WebEngineAdapter(
            new WebEngineOptions
            {
                Viewport = new WebViewport(320, 200),
                Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("provisioned") },
            }
        )
        {
            CreatePlaywright = FakeRemote.Playwright,
            ConnectCdp = (_, _, _, _) => Task.FromResult(browser),
            RegisterCdpSelectors = (_, _, _) => Task.CompletedTask,
            Clock = world.Clock,
        };
        var started = await engine.StartAsync(
            new EngineStartOptions
            {
                BaseUrl = "http://app.test/",
                ActionTimeout = TimeSpan.FromSeconds(1),
                ArtifactsDir = artifacts ? world._artifactsDir : null,
            },
            CancellationToken.None
        );
        world.Session = started;
        return world;
    }

    /// <summary>Holds the next page the context creates until the returned release completes.</summary>
    public (TaskCompletionSource Entered, TaskCompletionSource Release) PauseNextNewPage()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _entered = entered;
            _release = release;
        }

        return (entered, release);
    }

    /// <summary>Makes the next context the browser creates fail with <paramref name="failure"/>.</summary>
    public void FailNextNewContext(Exception failure)
    {
        lock (_gate)
        {
            _failNextContext = failure;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync().ConfigureAwait(false);
        try
        {
            Directory.Delete(_artifactsDir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temp directory the OS has not flushed stays out of the test's result.
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private Task<IBrowserContext> NewContextAsync(BrowserNewContextOptions? options)
    {
        _ = options;
        TaskCompletionSource? entered;
        TaskCompletionSource? release;
        ContextModel context;
        lock (_gate)
        {
            _contextCount++;
            if (_contextCount == 1)
            {
                return Task.FromResult(InitialContext.Proxy);
            }

            if (_failNextContext is { } failure)
            {
                _failNextContext = null;
                return Task.FromException<IBrowserContext>(failure);
            }

            entered = _entered;
            release = _release;
            _entered = null;
            _release = null;
            context = new ContextModel(
                this,
                "context-" + _contextCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }

        if (entered is not null)
        {
            return AwaitContextAsync(entered, release!, context);
        }

        OnNewContext?.Invoke(context);
        return Task.FromResult(context.Proxy);
    }

    private async Task<IBrowserContext> AwaitContextAsync(
        TaskCompletionSource entered,
        TaskCompletionSource release,
        ContextModel context
    )
    {
        entered.TrySetResult();
        await release.Task.ConfigureAwait(false);
        OnNewContext?.Invoke(context);
        return context.Proxy;
    }

    internal PageModel CreatePage(ContextModel owner, string id)
    {
        var page = new PageModel(this, owner, id);
        lock (_gate)
        {
            _pages.Add(page);
        }

        return page;
    }

    /// <summary>One fake browser context: the open pages it creates and the options the surface configures it with.</summary>
    internal sealed class ContextModel
    {
        private readonly object _gate = new();
        private readonly List<PageModel> _pages = [];
        private readonly SurfaceLifecycleWorld _world;
        private int _created;

        public ContextModel(SurfaceLifecycleWorld world, string id)
        {
            _world = world;
            Id = id;
            var (proxy, fake) = Fake<IBrowserContext>.New();
            Proxy = proxy;
            Fake = fake;
            fake.Members["get_Pages"] = _ => OpenPages();
            fake.Members["NewPageAsync"] = _ => CreatePageAsync();
            fake.Members["AddInitScriptAsync"] = _ => Task.FromResult(FakeRemote.Registration);
            fake.Members["CloseAsync"] = _ =>
            {
                Closed = true;
                CloseCalls++;
                lock (_gate)
                {
                    foreach (var page in _pages)
                    {
                        page.Closed = true;
                    }
                }

                return Task.CompletedTask;
            };
            fake.Members["SetDefaultTimeout"] = _ => null;
            fake.Members["SetStorageStateAsync"] = _ => SetStorageState is { } set ? set() : Task.CompletedTask;
            fake.Members["SetOfflineAsync"] = args =>
            {
                lock (OfflineCalls)
                {
                    OfflineCalls.Add((bool)args[0]!);
                }

                return Task.CompletedTask;
            };
            fake.Members["get_Browser"] = _ => _world.BrowserProxy;
            var (session, sessionFake) = Fake<ICDPSession>.New();
            sessionFake.Members["SendAsync"] = _ =>
                Task.FromResult<System.Text.Json.JsonElement?>(
                    FakeRemote.Json("""{"targetInfo":{"targetId":"page"}}""")
                );
            sessionFake.Members["DetachAsync"] = _ => Task.CompletedTask;
            fake.Members["NewCDPSessionAsync"] = _ => Task.FromResult(session);
        }

        public string Id { get; }

        public IBrowserContext Proxy { get; }

        public Fake<IBrowserContext> Fake { get; }

        public bool Closed { get; set; }

        public int CloseCalls { get; private set; }

        /// <summary>Each value <c>SetOfflineAsync</c> was called with.</summary>
        public List<bool> OfflineCalls { get; } = [];

        /// <summary>A held step inside a storage restore on this candidate context.</summary>
        public Func<Task>? SetStorageState { get; set; }

        public IReadOnlyList<IPage> OpenPages()
        {
            lock (_gate)
            {
                return [.. _pages.Where(page => !page.Closed).Select(page => page.Page)];
            }
        }

        private Task<IPage> CreatePageAsync()
        {
            TaskCompletionSource? entered;
            TaskCompletionSource? release;
            lock (_world._gate)
            {
                entered = _world._entered;
                release = _world._release;
                _world._entered = null;
                _world._release = null;
            }

            if (entered is not null)
            {
                return AwaitPageAsync(entered, release!);
            }

            return Task.FromResult(NewPage().Page);
        }

        private async Task<IPage> AwaitPageAsync(TaskCompletionSource entered, TaskCompletionSource release)
        {
            entered.TrySetResult();
            await release.Task.ConfigureAwait(false);
            return NewPage().Page;
        }

        private PageModel NewPage()
        {
            PageModel page;
            lock (_gate)
            {
                _created++;
                page = _world.CreatePage(
                    this,
                    Id + "-page-" + _created.ToString(System.Globalization.CultureInfo.InvariantCulture)
                );
                _pages.Add(page);
            }

            return page;
        }
    }

    /// <summary>One fake page the surface opens, closed or not; its screencast writes the video the recorder keeps.</summary>
    internal sealed class PageModel
    {
        private readonly FakeTarget _target;

        public PageModel(SurfaceLifecycleWorld world, ContextModel owner, string id)
        {
            _target = FakeTarget.Create(id);
            Owner = owner;
            Page = _target.Page;
            var fake = _target.PageFake;
            fake.Members["get_IsClosed"] = _ => Closed;
            fake.Members["CloseAsync"] = _ =>
            {
                CloseCalls++;
                Closed = true;
                return Task.CompletedTask;
            };
            fake.Members["get_Url"] = _ => Url;
            fake.Members["GotoAsync"] = args =>
            {
                Url = (string)args[0]!;
                Gotos.Add((Url, ((PageGotoOptions?)args[1])?.Timeout));
                return Task.FromResult<IResponse?>(null);
            };
            fake.Members["TitleAsync"] = _ => Task.FromResult(Title);
            fake.Members["SetDefaultTimeout"] = _ => null;
            fake.Members["SetViewportSizeAsync"] = args =>
            {
                Viewports.Add(((int)args[0]!, (int)args[1]!));
                return Task.CompletedTask;
            };
            fake.Members["EmulateMediaAsync"] = _ => Task.CompletedTask;
            fake.Members["get_ViewportSize"] = _ => new PageViewportSizeResult { Width = 320, Height = 200 };
            var (screencast, screencastFake) = Fake<IScreencast>.New();
            screencastFake.Members["StartAsync"] = args =>
            {
                var start = (ScreencastStartOptions)args[0]!;
                File.WriteAllText(start.Path!, "recording");
                start.OnFrame?.Invoke(new ScreencastFrame());
                return Task.FromResult<IAsyncDisposable>(FakeRemote.Registration);
            };
            screencastFake.Members["StopAsync"] = _ => Task.CompletedTask;
            fake.Members["get_Screencast"] = _ => screencast;
        }

        public ContextModel Owner { get; }

        public IPage Page { get; }

        public string Url { get; private set; } = "about:blank";

        public string Title { get; set; } = "";

        public List<(string Url, float? Timeout)> Gotos { get; } = [];

        public List<(int Width, int Height)> Viewports { get; } = [];

        public int CloseCalls { get; private set; }

        public bool Closed
        {
            get => _target.Closed;
            set => _target.Closed = value;
        }
    }

    private IBrowser BrowserProxy => _browser ?? throw new InvalidOperationException("browser not made");

    private IBrowser? _browser;
}
