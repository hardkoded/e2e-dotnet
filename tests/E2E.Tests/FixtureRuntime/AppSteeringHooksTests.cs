// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FixtureRuntime;

public sealed class AppSteeringHooksTests
{
    [Fact]
    public async Task Restarts_the_app_and_reopens_it_after_clearing_storage()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, "http://127.0.0.1:4599");
        await session.App.OpenAsync(new AppOpenOptions { Restart = true });
        await session.Context.Storage.ClearAsync();
        await session.App.OpenAsync();
        Assert.Equal(["restart", "open http://127.0.0.1:4599/", "reset", "open http://127.0.0.1:4599/"], calls);
        Assert.Equal(
            [("app.open", "{ restart: true }"), ("context.storage.clear", ""), ("app.open", "")],
            session.StepRecords.Select(step => (step.Api, step.Label))
        );
        session.Complete();
    }

    // Partial: upstream also passes `null`, `[]` and `{ restart: 'yes' }` to app.open() and expects INVALID_ARGUMENT; a C# caller can pass
    // only an AppOpenOptions or null (meaning no options), and Restart is a bool. The fake timers upstream uses to keep Date fixed are not
    // needed: the timeout is asserted as the operation's Timeout.
    [Fact]
    public async Task Partial_Validates_core_open_options_and_spends_the_timeout_before_passing_engine_options_on()
    {
        object? given = null;
        EngineCall? call = null;
        var engine = TestEngines.Of("fake", () => new EngineSessionHandle
            {
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                OpenApp = (options, operation) =>
                {
                    given = options;
                    call = operation;
                    return Task.CompletedTask;
                },
            });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = engine,
                TestTitle = "open options",
                CacheEnabled = false,
            }
        );

        var refused = await Assert.ThrowsAsync<TestException>(() =>
            session.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromMilliseconds(-1) })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Null(given);
        Assert.Null(call);

        await session.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromMilliseconds(123), Restart = true });
        var options = Assert.IsType<AppOpenOptions>(given);
        Assert.True(options.Restart);
        Assert.Null(options.Timeout);
        Assert.Equal(TimeSpan.FromMilliseconds(123), call!.Timeout);
        session.Complete();
    }

    // .NET-only: upstream's web engine always has an openApp hook, so core makes one call with the spent timeout. For a handle without
    // that hook core opens the web page through `navigate` (`OpenAtAsync`), and a restart runs restart + open in core; both take the
    // open's timeout as upstream's openApp would.
    [Fact]
    public async Task App_open_hands_its_timeout_to_the_open_and_restart_hooks_of_a_web_target_without_openApp()
    {
        var calls = new List<string>();
        var operations = new List<EngineCall>();
        await using var session = await StartAsync(calls, "http://127.0.0.1:4599", operations: operations);

        await session.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromMilliseconds(123) });
        Assert.Equal([TimeSpan.FromMilliseconds(123)], operations.Select(call => call.Timeout));

        operations.Clear();
        calls.Clear();
        await session.App.OpenAsync(new AppOpenOptions { Restart = true, Timeout = TimeSpan.FromMilliseconds(321) });
        Assert.Equal(["restart", "open http://127.0.0.1:4599/"], calls);
        Assert.Equal(
            [TimeSpan.FromMilliseconds(321), TimeSpan.FromMilliseconds(321)],
            operations.Select(call => call.Timeout)
        );
        session.Complete();
    }

    [Fact]
    public async Task BaseUrl_has_no_trailing_slash_so_a_template_joins_a_path_onto_it_app_open_hands_the_raw_path_to_the_engine()
    {
        await using (var origin = await StartAsync([], "http://127.0.0.1:4599"))
        {
            Assert.Equal("http://127.0.0.1:4599", origin.App.BaseUrl);
            origin.Complete();
        }

        var calls = new List<string>();
        await using var nested = await StartAsync(calls, "http://127.0.0.1:4599/app/");
        Assert.Equal("http://127.0.0.1:4599/app", nested.App.BaseUrl);
        Assert.Equal("http://127.0.0.1:4599/app/api/hooks", $"{nested.App.BaseUrl}/api/hooks");
        await nested.App.OpenAsync();
        await nested.Screen.NavigateAsync("settings");
        // The engine resolves the raw path against the app it drives; core hands it over as written.
        Assert.Equal(["open http://127.0.0.1:4599/app/", "open settings"], calls);
        nested.Complete();

        await using var none = await StartAsync([], baseUrl: null);
        Assert.Null(none.App.BaseUrl);
        none.Complete();
    }

    [Fact]
    public async Task Opens_nothing_on_a_surface_without_an_address_a_restart_is_APP_URL_REQUIRED_and_opening_after_a_clear_fails_the_same_way()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, baseUrl: null);
        var restart = await Assert.ThrowsAsync<TestException>(() =>
            session.App.OpenAsync(new AppOpenOptions { Restart = true })
        );
        Assert.Equal("APP_URL_REQUIRED", restart.Code);
        await session.Context.Storage.ClearAsync();
        var open = await Assert.ThrowsAnyAsync<E2EException>(() => session.App.OpenAsync());
        Assert.Equal("APP_URL_REQUIRED", open.Code);
        Assert.Equal(["reset"], calls);
        session.Complete();
    }

    [Fact]
    public async Task App_open_on_a_device_launches_the_pinned_app_fresh_through_restart_as_one_app_open_step()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, baseUrl: null, device: true);
        await session.App.OpenAsync();
        Assert.Equal(["restart"], calls);
        Assert.Equal([("app.open", StepStatus.Passed)], session.StepRecords.Select(step => (step.Api, step.Status)));
        session.Complete();
    }

    // Upstream also has an it for an engine with no relaunch hook (UNSUPPORTED_CAPABILITY, "does not relaunch a pinned app"). It is not ported:
    // the port's PinnedApp capability stands for that hook, so there is no pinned engine without one.
    [Fact]
    public async Task App_open_keeps_the_engines_own_reason_it_cannot_launch()
    {
        const string Reason = "launching the app needs the build installed first with context.installApp()";
        await using var session = await StartAsync(
            [],
            baseUrl: null,
            device: true,
            restartFailure: new EngineException("UNSUPPORTED_CAPABILITY", Reason)
        );
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => session.App.OpenAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Equal(Reason, error.Message);
        session.Complete();
    }

    [Fact]
    public async Task Keeps_URL_credentials_out_of_navigation_steps_unreachable_errors_and_their_causes()
    {
        await using var session = await StartAsync([], "https://example.test", openFailure: url => new EngineException(
            "APP_UNREACHABLE",
            "ECONNREFUSED",
            false,
            new Exception(url)
        ));
        const string link = "https://user:pw@example.test/verify?token=private#test";
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => session.Screen.NavigateAsync(link));
        Assert.Equal("APP_UNREACHABLE", error.Code);
        Assert.Contains("https://example.test/verify (ECONNREFUSED)", error.Message, StringComparison.Ordinal);
        Assert.DoesNotMatch("user:pw|private|#test", error.InnerException?.ToString() ?? "");
        foreach (var route in new[] { "/@oskar", "/users/a@b.co" })
        {
            Assert.Equal(
                "APP_UNREACHABLE",
                (await Assert.ThrowsAnyAsync<E2EException>(() => session.Screen.NavigateAsync(route))).Code
            );
        }

        Assert.Equal(
            ["https://example.test/verify", "/@oskar", "/users/a@b.co"],
            session.StepRecords.Select(step => step.Label)
        );
        Assert.DoesNotMatch("user:pw|private|#test", System.Text.Json.JsonSerializer.Serialize(session.Steps()));
    }

    // Upstream's engine has back and no navigate, and so does this handle.
    [Fact]
    public async Task Supports_screen_back_on_a_handle_with_history_but_no_navigation_hook()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, baseUrl: null, device: true, links: false, back: () =>
            calls.Add("back")
        );
        await session.Screen.BackAsync();
        Assert.Equal(["back"], calls);
        session.Complete();
    }

    // Partial port of upstream's "rejects unsupported navigate, back, and openApp capabilities and preserves engine-supplied reasons": the openApp
    // refusal is not ported (see the note above), and the engine-supplied reason is App_open_keeps_the_engines_own_reason_it_cannot_launch.
    [Fact]
    public async Task Rejects_unsupported_navigate_and_back_capabilities()
    {
        var calls = new List<string>();
        await using var session = await StartAsync(calls, baseUrl: null, device: true, links: false);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => session.Screen.NavigateAsync("/settings"));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("takes no path", refused.Message);
        Assert.DoesNotContain("linkBase", refused.Message);
        var back = await Assert.ThrowsAnyAsync<E2EException>(() => session.Screen.BackAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", back.Code);
        Assert.Empty(calls);
        Assert.Equal("screen.navigate", session.StepRecords.First().Api);
        session.Complete();
    }

    private static Task<E2ESession> StartAsync(
        List<string> calls,
        string? baseUrl,
        bool device = false,
        Exception? restartFailure = null,
        bool links = true,
        Action? back = null,
        Func<string, Exception>? openFailure = null,
        List<EngineCall>? operations = null
    )
    {
        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = new SteerableEngine(
                    calls,
                    device,
                    restartFailure,
                    links,
                    back,
                    openFailure,
                    operations
                ).Engine,
                BaseUrl = baseUrl,
                TestTitle = "steerable",
                CacheEnabled = false,
            }
        );
    }

    private sealed class SteerableEngine(
        List<string> calls,
        bool device,
        Exception? restartFailure,
        bool links,
        Action? back,
        Func<string, Exception>? openFailure,
        List<EngineCall>? operations
    )
    {
        /// <summary>This engine.</summary>
        public Engine<object> Engine => TestEngines.Of("fake", Open);

        private EngineSessionHandle Open()
        {
            Task Restart(EngineCall call)
            {
                operations?.Add(call);
                if (restartFailure is not null)
                {
                    return Task.FromException(restartFailure);
                }

                calls.Add("restart");
                return Task.CompletedTask;
            }

            return new EngineSessionHandle
            {
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Navigate = device ? (links ? OpenLink : null) : OpenUrl,
                // A pinned app opens no URL: openApp launches it (upstream's launchesPinnedApp).
                OpenApp = device ? (_, call) => Restart(call) : null,
                LaunchesPinnedApp = device,
                OpensLinks = device && links,
                Back = call =>
                {
                    operations?.Add(call);
                    if (back is null)
                    {
                        return Task.FromException(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "screen.back is not supported by this engine."
                            )
                        );
                    }

                    back();
                    return Task.CompletedTask;
                },
                Restart = Restart,
                Reset = call =>
                {
                    operations?.Add(call);
                    calls.Add("reset");
                    return Task.CompletedTask;
                },
            };
        }

        private Task OpenLink(EngineNavigateOptions options, EngineCall call)
        {
            operations?.Add(call);
            calls.Add("navigate " + options.Url);
            return Task.CompletedTask;
        }

        private Task OpenUrl(EngineNavigateOptions options, EngineCall call)
        {
            operations?.Add(call);
            // An engine with no address to open refuses before it does anything, as upstream's does.
            if (string.IsNullOrWhiteSpace(options.Url))
            {
                return Task.FromException(new ConfigurationException("APP_URL_REQUIRED", "no app.url configured"));
            }

            if (openFailure is not null)
            {
                return Task.FromException(openFailure(options.Url));
            }

            calls.Add("open " + options.Url);
            return Task.CompletedTask;
        }
    }
}
