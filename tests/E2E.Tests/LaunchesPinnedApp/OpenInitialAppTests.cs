// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.LaunchesPinnedApp;

/// <summary>
/// Upstream's <c>describe('openInitialApp')</c> (<c>launches-pinned-app.test.ts</c>): the unified initial app startup, which opens the app whenever
/// the engine can, treats <c>APP_URL_REQUIRED</c> without <c>app.url</c> as nothing to open yet, and opens the URL otherwise. The port's
/// <c>openApp</c> is <c>App.OpenAsync</c>, which opens the base URL through the engine's <c>Open</c> (upstream's <c>navigate</c>) or launches a pinned app
/// through its <c>Restart</c>, so the tests count those calls. The port's <c>OpenInitialAsync</c> is upstream's <c>openInitialApp</c>.
/// </summary>
public sealed class OpenInitialAppTests
{
    [Fact]
    public async Task Calls_openApp_for_an_engine_with_openApp_and_app_url_even_when_navigate_also_exists()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, "https://app.example.com", open: true, restart: false);
        Assert.True(await session.App.OpenInitialAsync());
        Assert.Equal(["open https://app.example.com/"], calls);
        session.Complete();
    }

    [Fact]
    public async Task Treats_APP_URL_REQUIRED_without_app_url_as_nothing_to_open_yet()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(
            calls,
            baseUrl: null,
            open: true,
            restart: false,
            openFailure: new ConfigurationException("APP_URL_REQUIRED", "no app.url configured")
        );
        Assert.False(await session.App.OpenInitialAsync());
        Assert.Equal(["open "], calls);
        session.Complete();
    }

    [Fact]
    public async Task Launches_a_pinned_app_when_openApp_succeeds_without_app_url()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(
            calls,
            baseUrl: null,
            open: false,
            restart: true,
            bundleId: "com.example.app"
        );
        Assert.True(await session.App.OpenInitialAsync());
        Assert.Equal(["restart"], calls);
        session.Complete();
    }

    [Fact]
    public async Task Treats_UNSUPPORTED_CAPABILITY_without_app_url_or_pinned_app_identity_as_nothing_to_open_yet()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(
            calls,
            baseUrl: null,
            open: false,
            restart: true,
            restartFailure: new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "mobile() needs app.bundleId or app.appPath"
            )
        );
        Assert.False(await session.App.OpenInitialAsync());
        Assert.Equal(["restart"], calls);
        session.Complete();
    }

    [Fact]
    public async Task Preserves_URL_free_APP_URL_REQUIRED_diagnostics_for_query_bearing_relative_paths_and_drops_unsafe_APP_UNREACHABLE_detail()
    {
        await using (
            var noBase = await StartAsync(
                [],
                baseUrl: null,
                open: true,
                restart: false,
                openFailure: new ConfigurationException(
                    "APP_URL_REQUIRED",
                    "screen.navigate() needs app.linkBase to join a path to; the target declares none"
                )
            )
        )
        {
            var required = await Assert.ThrowsAsync<ConfigurationException>(() =>
                noBase.Screen.NavigateAsync("/orders?token=secret")
            );
            Assert.Equal("APP_URL_REQUIRED", required.Code);
            Assert.Contains("app.linkBase", required.Message, StringComparison.Ordinal);
            noBase.Complete();
        }

        await using var unreachable = await StartAsync(
            [],
            "http://127.0.0.1:4599",
            open: true,
            restart: false,
            openFailure: new EngineException(EngineErrorCodes.AppUnreachable, "failed at /login?token=secret123", false)
        );
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            unreachable.Screen.NavigateAsync("/login?token=secret123#frag")
        );
        Assert.Equal("APP_UNREACHABLE", error.Code);
        Assert.Contains("http://127.0.0.1:4599/login", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret123", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("frag", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret123", error.InnerException?.ToString() ?? "", StringComparison.Ordinal);
        unreachable.Complete();
    }

    [Fact]
    public async Task Returns_false_when_neither_openApp_nor_app_url_is_present()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, baseUrl: null, open: false, restart: false);
        Assert.False(await session.App.OpenInitialAsync());
        Assert.Empty(calls);
        session.Complete();
    }

    private static Task<E2ESession> StartAsync(
        List<string> calls,
        string? baseUrl,
        bool open,
        bool restart,
        Exception? openFailure = null,
        Exception? restartFailure = null,
        string? bundleId = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = EngineManifest.DefineEngine(
                    new EngineSpec
                    {
                        Name = "probe",
                        Version = "1.0.0",
                        Platform = "kiosk",
                        Observe = (context, options) =>
                            Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                        Session = new EngineSessionSpec
                        {
                            Open = open
                                ? (url, context) =>
                                {
                                    calls.Add("open " + url);
                                    return openFailure is null ? Task.CompletedTask : Task.FromException(openFailure);
                                }
                                : null,
                            Restart = restart
                                ? context =>
                                {
                                    calls.Add("restart");
                                    return restartFailure is null
                                        ? Task.CompletedTask
                                        : Task.FromException(restartFailure);
                                }
                                : null,
                        },
                    }
                ),
                BaseUrl = baseUrl,
                BundleId = bundleId,
                TestTitle = "open initial app",
                CacheEnabled = false,
            }
        );
}
