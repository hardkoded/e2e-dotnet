// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.BrowserProvider.WebProviderHarness;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// <c>describe('web({ browser: provider })')</c> of upstream <c>browser-provider.test.ts</c>. The port's provider is an
/// interface, so an upstream check that a method exists has no counterpart.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebBrowserProviderTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void Rejects_a_provider_without_a_name_the_two_methods_or_a_known_scope_PARTIAL_the_interface_requires_the_two_methods()
    {
        Assert.Contains("non-empty Name", Refused(new NamedProvider("")), StringComparison.Ordinal);
        Assert.Contains(
            "provider \"x\" has scope 7; use Worker or Attempt",
            Refused(new NamedProvider("x", (BrowserProviderScope)7)),
            StringComparison.Ordinal
        );
        _ = WebEngine.Create(new WebEngineOptions { Browser = new ToyCloud(BrowserProviderScope.Attempt) });
    }

    [Fact]
    public void Rejects_downloads_that_are_not_a_directory_and_a_read_or_whose_dir_is_relative_and_takes_an_absolute_POSIX_or_Windows_dir_PARTIAL_null_downloads_are_none()
    {
        static Task<byte[]> Read(
            BrowserLease lease,
            string file,
            BrowserDownloadContext context,
            CancellationToken token
        ) => Task.FromResult(Array.Empty<byte>());
        var empty = new NamedProvider("toy-cloud")
        {
            Downloads = new BrowserProviderDownloads { Dir = "", ReadAsync = Read },
        };
        var unread = new NamedProvider("toy-cloud")
        {
            Downloads = new BrowserProviderDownloads { Dir = "/downloads", ReadAsync = null! },
        };
        Assert.Contains(
            "provider \"toy-cloud\" has downloads that are not a Dir and a ReadAsync",
            Refused(empty),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "provider \"toy-cloud\" has downloads that are not a Dir and a ReadAsync",
            Refused(unread),
            StringComparison.Ordinal
        );
        _ = WebEngine.Create(
            new WebEngineOptions
            {
                Browser = new NamedProvider("toy-cloud")
                {
                    Downloads = new BrowserProviderDownloads { Dir = "/downloads", ReadAsync = Read },
                },
            }
        );
        Assert.Contains(
            "provider \"toy-cloud\" has Downloads.Dir \"downloads\"; name an absolute path on the browser's machine",
            Refused(
                new NamedProvider("toy-cloud")
                {
                    Downloads = new BrowserProviderDownloads { Dir = "downloads", ReadAsync = Read },
                }
            ),
            StringComparison.Ordinal
        );
        _ = WebEngine.Create(
            new WebEngineOptions
            {
                Browser = new NamedProvider("toy-cloud")
                {
                    Downloads = new BrowserProviderDownloads { Dir = "C:\\Users\\kernel\\Downloads", ReadAsync = Read },
                },
            }
        );
    }

    [Fact]
    public void Rejects_a_provider_together_with_connect_two_browser_sources()
    {
        var refused = Assert.Throws<EngineException>(() =>
            WebEngine.Create(
                new WebEngineOptions
                {
                    Browser = new ToyCloud(),
                    Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://x") },
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("two browser sources", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requires_a_local_browser_for_a_dedicated_process()
    {
        var cloud = new ToyCloud();
        var overrides = new WebLaunchOptions { DedicatedProcess = true };
        var provisioned = await Assert.ThrowsAsync<TestException>(() =>
            WebEngine
                .Create(new WebEngineOptions { Browser = cloud })
                .Prepare!(PrepareOptions(1) with { Overrides = overrides })
        );
        Assert.Equal("INVALID_ARGUMENT", provisioned.Code);
        await using var shared = Launch.Prepare(
            WebEngine.Create(new WebEngineOptions { Browser = cloud }),
            new PrepareOptions { App = new LaunchApp { Url = "https://app.example" } }
        );
        var launched = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(shared, new ContextOptions { Overrides = overrides })
        );
        Assert.Equal("INVALID_ARGUMENT", launched.Code);
        Assert.Empty(cloud.Acquired);
        Assert.Contains(
            "requires a local browser",
            Assert
                .Throws<EngineException>(() =>
                    WebEngine.Create(new WebEngineOptions { Browser = new ToyCloud(), DedicatedProcess = true })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "requires a local browser",
            Assert
                .Throws<EngineException>(() =>
                    WebEngine.Create(
                        new WebEngineOptions
                        {
                            Connect = new WebConnectOptions { CdpEndpoint = _ => Task.FromResult<CdpTarget>("ws://x") },
                            DedicatedProcess = true,
                        }
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Rejects_creation_time_headers_credentials_and_user_agent_with_an_attempt_scoped_provider_as_persistent_connect_does()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var headers = new Dictionary<string, string> { ["x-preview"] = "synthetic" };
        Assert.Contains(
            "persistent context",
            Refused(new WebEngineOptions { Browser = cloud, Headers = headers }),
            StringComparison.Ordinal
        );
        var credentials = Assert.Throws<ConfigurationException>(() =>
            WebEngine
                .Create(new WebEngineOptions { Browser = cloud })
                .Validate!(
                    new EngineAppDeclaration
                    {
                        Url = "https://app.example",
                        BasicAuth = new EngineBasicAuth("user", "synthetic"),
                    },
                    new EngineValidateOptions()
                )
        );
        Assert.Contains("persistent context; app.basicAuth requires", credentials.Message, StringComparison.Ordinal);
        Assert.Contains(
            "persistent context",
            Refused(new WebEngineOptions { Browser = cloud, UserAgent = "synthetic playwright" }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; deviceScaleFactor requires",
            Refused(new WebEngineOptions { Browser = cloud, DeviceScaleFactor = 2 }),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "persistent context; touchscreen requires",
            Refused(new WebEngineOptions { Browser = cloud, Touchscreen = true }),
            StringComparison.Ordinal
        );
        _ = WebEngine.Create(new WebEngineOptions { Browser = cloud, Touchscreen = false });
        _ = WebEngine.Create(new WebEngineOptions { Browser = new ToyCloud(), Headers = headers });
        WebEngine
            .Create(new WebEngineOptions { Browser = new ToyCloud() })
            .Validate!(
                new EngineAppDeclaration
                {
                    Url = "https://app.example",
                    BasicAuth = new EngineBasicAuth("user", "synthetic"),
                },
                new EngineValidateOptions()
            );
    }

    [Fact]
    public async Task Declares_context_replacement_for_worker_scope_and_not_for_attempt_scope_and_a_finish_hook_for_both_PARTIAL_the_port_declares_no_capabilities()
    {
        await using var remote = await RemoteChrome.LaunchAsync();

        // Attempt scope rides one persistent context: clearing the state is refused, a restart is not.
        var perAttempt = new ToyCloud(BrowserProviderScope.Attempt)
        {
            OnAcquire = (request, token) => Task.FromResult(Lease(remote)),
        };
        var attemptPrepared = await PreparedRemoteAsync(perAttempt);
        var attemptWorker = await StartAsync(attemptPrepared.Engine, attemptPrepared.Result.Workers![0]);
        try
        {
            var handle = await OpenedAsync(attemptWorker);
            var error = await Assert.ThrowsAsync<EngineException>(() => SessionOf(handle).ClearStateAsync(None));
            Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
            Assert.Equal(
                "context.storage.clear() is unavailable with browser provider \"toy-cloud\" with scope \"attempt\": it replaces the browser context, and the context rides one persistent context; every context already starts on a fresh browser, and scope \"worker\" can clear one mid-test",
                error.Message
            );
            await SessionOf(handle).RestartAsync(None);
            await CloseAsync(handle);
        }
        finally
        {
            await DisposeAsync(attemptWorker, attemptPrepared);
        }

        Assert.Equal(["lease-1"], perAttempt.ReleasedIds);

        // Worker scope replaces the context, and releases what it leased for.
        var perWorker = new ToyCloud { OnAcquire = (request, token) => Task.FromResult(Lease(remote)) };
        var prepared = await PreparedRemoteAsync(perWorker);
        var worker = await StartedAsync(prepared);
        try
        {
            var second = await OpenedAsync(worker);
            await SessionOf(second).ClearStateAsync(None);
            await CloseAsync(second);
        }
        finally
        {
            await DisposeAsync(worker, prepared);
        }

        Assert.Equal(["lease-1"], perWorker.ReleasedIds);
    }

    /// <summary>One slot of the v2 engine prepared over <paramref name="cloud"/>, attaching to the real browser it names.</summary>
    private static async Task<Prepared> PreparedRemoteAsync(ToyCloud cloud)
    {
        var engine = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var lines = new List<string>();
        return new Prepared(engine, await engine.Prepare!(PrepareOptions(1, lines.Add)), lines);
    }

    private static BrowserLease Lease(RemoteChrome remote) => new() { Id = "lease-1", CdpEndpoint = remote.Endpoint };

    private static string Refused(IBrowserProvider provider) => Refused(new WebEngineOptions { Browser = provider });

    private static string Refused(WebEngineOptions options)
    {
        var error = Assert.Throws<EngineException>(() => WebEngine.Create(options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        return error.Message;
    }

    /// <summary>A provider with the members a test sets and nothing else, to hand the engine what the scripted one never would.</summary>
    private sealed class NamedProvider(string name, BrowserProviderScope scope = BrowserProviderScope.Worker)
        : IBrowserProvider
    {
        public string Name => name;

        public BrowserProviderScope Scope => scope;

        public BrowserProviderDownloads? Downloads { get; init; }

        public Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ReleaseAsync(
            BrowserLease lease,
            BrowserReleaseContext context,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }
}
