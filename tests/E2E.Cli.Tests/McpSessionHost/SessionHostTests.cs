// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.McpSessionHost;

/// <summary>
/// The session host in-process on a fake engine: the headed flag reaches the engine, an idle session closes
/// itself, a session ends at its time limit, sessions open side by side up to the limit and hold their slot and
/// config until their attempt is gone, a shutdown cancels sessions still opening and waits for them, closes every session
/// when one close fails, and an <c>open_session</c> that fails after the attempt opened tears the attempt down and leaves
/// the host ready for the next one.
/// </summary>
public sealed class SessionHostTests : IAsyncLifetime
{
    private const string Url = "http://127.0.0.1:1";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-mcp-host-").FullName;
    private readonly List<string> _logs = [];
    private readonly List<SessionHost> _hosts = [];

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>
    /// A session that ended on its own, idle or at its time limit, is still closing when the test saw it gone: its attempt writes the
    /// run's report under the project directory after the engine is disposed. The close is waited for before the directory goes,
    /// because Windows refuses to delete a directory a file is still being written in. A close that outlasts the wait keeps the
    /// directory, so the timeout is the failure reported, not a delete under a writer still at work.
    /// </summary>
    public async Task DisposeAsync()
    {
        var closing = Task.WhenAll(_hosts.Select(host => host.CloseAllAsync("test over")));
        try
        {
            await closing.WaitAsync(Patience);
        }
        finally
        {
            foreach (var host in _hosts)
            {
                host.Dispose();
            }

            if (closing.IsCompleted)
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Boots_the_engine_headed_when_asked_and_headless_otherwise()
    {
        var headedValues = new List<bool>();
        var fake = new FakeEngine();
        var headed = Host(fake, headedValues, headed: true);
        Assert.Contains(
            "), headed;",
            await headed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()),
            StringComparison.Ordinal
        );
        await headed.CloseAsync("done");
        var headless = Host(fake, headedValues, headed: false);
        await headless.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        await headless.CloseAsync("done");
        Assert.Equal([true, false], headedValues);
        Assert.Equal(2, fake.AttemptsStarted);
        Assert.Equal(2, fake.Disposes);
    }

    [Fact]
    public async Task Lets_open_sessions_headed_override_the_servers_default_either_way_for_the_engine()
    {
        var headedValues = new List<bool>();
        var fake = new FakeEngine();
        var headless = Host(fake, headedValues, headed: false);
        Assert.Contains(
            "), headed;",
            await headless.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Headed = true }),
            StringComparison.Ordinal
        );
        await headless.CloseAsync("done");
        var headed = Host(fake, headedValues, headed: true);
        Assert.Contains(
            "), headless;",
            await headed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Headed = false }),
            StringComparison.Ordinal
        );
        await headed.CloseAsync("done");
        Assert.Equal([true, false], headedValues);
    }

    [Fact]
    public async Task Closes_an_idle_session_and_disposes_the_engine()
    {
        var fake = new FakeEngine();
        var idle = Host(fake, idle: TimeSpan.FromMilliseconds(100));
        await idle.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.True(idle.IsOpen);
        await UntilAsync(() => !idle.IsOpen);
        Assert.Contains(_logs, line => line.Contains("idle for", StringComparison.Ordinal));
        await UntilAsync(() => fake.Disposes == 1);
        Assert.Equal(1, fake.AttemptsStarted);
    }

    [Fact]
    public async Task Ends_a_session_at_its_time_limit_and_disposes_the_engine()
    {
        var fake = new FakeEngine();
        var short_ = Host(fake, lifetime: TimeSpan.FromMilliseconds(500));
        await short_.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        await UntilAsync(() => !short_.IsOpen);
        await UntilAsync(() => _logs.Any(line => line.Contains("reached its time limit", StringComparison.Ordinal)));
        await UntilAsync(() => fake.Disposes == 1);
    }

    [Fact]
    public async Task Closes_every_session_at_shutdown_when_one_close_fails_and_waits_for_the_others()
    {
        // The second session takes a while to close, so it is still closing when the first one fails.
        var engines = new List<FakeEngine>();
        var made = 0;
        var ends = 0;
        var failing = Host(
            new FakeEngine(),
            maxSessions: 2,
            create: () =>
                new FakeEngine { OnDispose = Interlocked.Increment(ref made) == 2 ? () => Task.Delay(300) : null },
            made: engines,
            onSessionEnd: () =>
            {
                if (Interlocked.Increment(ref ends) == 1)
                {
                    throw new InvalidOperationException("session end hook failed");
                }
            }
        );
        var first = SessionId(await failing.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var second = SessionId(await failing.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var summary = await failing.CloseAllAsync("server shutdown");
        Assert.Contains(
            $"Session {first} did not close cleanly (server shutdown): session end hook failed",
            summary,
            StringComparison.Ordinal
        );
        Assert.Contains($"Session {second} closed (server shutdown)", summary, StringComparison.Ordinal);
        Assert.Equal(2, ends);
        Assert.Equal(2, engines.Count);
        Assert.All(engines, engine =>
        {
            Assert.Equal(1, engine.AttemptsStarted);
            Assert.Equal(1, engine.Disposes);
        });
    }

    [Fact]
    public async Task Opens_sessions_side_by_side_up_to_the_limit_and_a_call_names_its_session_while_several_are_open()
    {
        var engines = new List<FakeEngine>();
        var pair = Host(new FakeEngine(), maxSessions: 2, create: () => new FakeEngine(), made: engines);
        var opened = await Task.WhenAll(
            pair.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()),
            pair.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        var first = SessionId(opened[0]);
        var second = SessionId(opened[1]);
        Assert.NotEqual(first, second);
        Assert.Contains(
            $"Pass session \"{first}\" to tools, call, and close_session.",
            opened[0],
            StringComparison.Ordinal
        );
        var full = await Assert.ThrowsAsync<ConfigurationException>(() =>
            pair.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("SESSION_OPEN", full.Code);
        var slots = string.Join(", ", new[] { first, second }.Select(id => $"{id} on \"web\""));
        Assert.Equal(
            $"no session slot is free (e2e mcp --max-sessions 2): {slots}; close_session one first",
            full.Message
        );
        var unnamed = Assert.Throws<ConfigurationException>(() => pair.Catalog(null, null));
        Assert.Equal("SESSION_REQUIRED", unnamed.Code);
        Assert.Contains(
            $"2 sessions are open; pass session to name one: {first} on \"web\", {second} on \"web\"",
            unnamed.Message,
            StringComparison.Ordinal
        );
        Assert.Contains($"Session {second} on target \"web\"", pair.Catalog(second, null), StringComparison.Ordinal);
        var unnamedClose = await Assert.ThrowsAsync<ConfigurationException>(() => pair.CloseAsync("done"));
        Assert.Equal("SESSION_REQUIRED", unnamedClose.Code);

        Assert.Contains(
            $"Session {first} closed (done)",
            await pair.CloseAsync("done", first),
            StringComparison.Ordinal
        );
        var ended = Assert.Throws<ConfigurationException>(() => pair.Catalog(first, null));
        Assert.Contains(
            $"session \"{first}\" ended: done; call open_session for a new one",
            ended.Message,
            StringComparison.Ordinal
        );
        Assert.Contains($"Session {second} on target \"web\"", pair.Catalog(null, null), StringComparison.Ordinal);
        Assert.Contains(
            $"Session {second} closed (server shutdown)",
            await pair.CloseAllAsync("server shutdown"),
            StringComparison.Ordinal
        );
        Assert.Null(await pair.CloseAllAsync("server shutdown"));
        Assert.Equal(2, engines.Count);
        Assert.All(engines, engine =>
        {
            Assert.Equal(1, engine.AttemptsStarted);
            Assert.Equal(1, engine.Disposes);
        });
    }

    [Fact]
    public async Task Counts_a_session_booting_its_first_screen_once_against_the_limit()
    {
        var navigating = new TaskCompletionSource();
        var held = new TaskCompletionSource();
        var calls = 0;
        var fake = new FakeEngine
        {
            OnNavigate = () =>
            {
                if (Interlocked.Increment(ref calls) > 1)
                {
                    return Task.CompletedTask;
                }

                navigating.SetResult();
                return held.Task;
            },
        };
        var pair = Host(fake, maxSessions: 2);
        var first = pair.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        await navigating.Task.WaitAsync(Patience);
        var second = SessionId(await pair.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        held.SetResult();
        var firstId = SessionId(await first);
        Assert.NotEqual(second, firstId);
        await pair.CloseAsync("done", firstId);
        await pair.CloseAsync("done", second);
    }

    [Fact]
    public async Task Holds_the_slot_and_the_config_of_a_closing_session_until_its_attempt_is_disposed()
    {
        var disposing = new TaskCompletionSource();
        var released = new TaskCompletionSource();
        var fake = new FakeEngine
        {
            OnDispose = () =>
            {
                disposing.TrySetResult();
                return released.Task;
            },
        };
        var single = Host(fake, maxSessions: 2);
        var id = SessionId(await single.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var closing = single.CloseAsync("done", id);
        await disposing.Task.WaitAsync(Patience);
        var again = single.CloseAsync("again", id);
        var catalog = Assert.Throws<ConfigurationException>(() => single.Catalog(id, null));
        Assert.Equal($"session \"{id}\" is closing (done)", catalog.Message);
        var other = await Assert.ThrowsAsync<ConfigurationException>(() =>
            single.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Config = "other.config.json" })
        );
        Assert.Equal("CONFIG_IN_USE", other.Code);
        var second = SessionId(await single.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var full = await Assert.ThrowsAsync<ConfigurationException>(() =>
            single.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("SESSION_OPEN", full.Code);
        released.SetResult();
        Assert.Contains($"Session {id} closed (done)", await closing, StringComparison.Ordinal);
        Assert.Equal(await closing, await again);
        Assert.Contains(
            "\n\nScreen: revision ",
            await single.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()),
            StringComparison.Ordinal
        );
        await single.CloseAsync("done", second);
        await single.CloseAsync("done");
    }

    [Fact]
    public async Task Refuses_a_session_on_another_config_while_one_is_open()
    {
        var mixed = Host(new FakeEngine(), maxSessions: 2);
        var first = SessionId(await mixed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var other = await Assert.ThrowsAsync<ConfigurationException>(() =>
            mixed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Config = "other.config.json" })
        );
        Assert.Equal("CONFIG_IN_USE", other.Code);
        Assert.Equal(
            $"session {first} is open on config {Path.Combine(_dir, "e2e.config.json")}; sessions open at once share one config, because credentials and secrets resolve process-wide; open this one the same way, or close every session on it first",
            other.Message
        );
        await mixed.CloseAsync("done");
        Assert.Contains(
            $"config {Path.Combine(_dir, "other.config.json")}",
            await mixed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Config = "other.config.json" }),
            StringComparison.Ordinal
        );
        await mixed.CloseAsync("done");
    }

    [Fact]
    public async Task Hands_the_app_of_a_session_opened_with_no_config_to_the_engines_init_whatever_its_keys()
    {
        // The port has no engine package loader, so the engine its factory call names is the host's CreateEngine: the seam that sees the app the engine's init receives.
        var targets = new List<TargetConfig>();
        var host = Host(new FakeEngine(), engineConfig: true, onTarget: targets.Add);
        var app = JsonDocument
            .Parse(
                """{"bundleId":"com.example.greeter","launchArguments":["--profile","a b"],"permissions":{"camera":"grant"}}"""
            )
            .RootElement;
        var engine = new EngineRef("@e2e-dev/mobile", null, JsonDocument.Parse("""{"platform":"ios"}""").RootElement);
        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Engine = engine, App = app });
        var received = Assert.Single(targets).App;
        Assert.Equal("com.example.greeter", received.BundleId);
        Assert.Equal(["--profile", "a b"], received.LaunchArguments);
        Assert.Equal(AppPermissionState.Grant, Assert.Single(received.Permissions!).Value);
        Assert.Equal("camera", Assert.Single(received.Permissions!).Key);
        await host.CloseAsync("done");
    }

    [Fact]
    public async Task Opens_sessions_on_a_named_engine_without_a_config_file_apart_from_sessions_on_one()
    {
        var asked = new List<E2E.Cli.Session.EngineSession>();
        var app = JsonDocument.Parse("""{"url":"http://127.0.0.1:1"}""").RootElement;
        var bare = Host(new FakeEngine(), maxSessions: 3, onEngineSession: asked.Add);
        var text = await bare.OpenAsync(
            new E2E.Cli.Session.OpenSessionOptions { Engine = new EngineRef("@e2e-dev/web"), App = app }
        );
        Assert.Contains(
            "), headless; no config file: one target on @e2e-dev/web, every other setting at its default.",
            text,
            StringComparison.Ordinal
        );
        Assert.Contains("http://127.0.0.1:1", text, StringComparison.Ordinal);
        Assert.Equal("@e2e-dev/web", Assert.Single(asked).Engine.Package);
        // Engine sessions hold no secrets, so a second one opens beside the first; a config's session does not.
        var second = SessionId(
            await bare.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Engine = new EngineRef("@e2e-dev/web") })
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            bare.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("CONFIG_IN_USE", refused.Code);
        Assert.Contains("is open on engine defaults, with no config file;", refused.Message, StringComparison.Ordinal);
        Assert.Null(asked[1].App);
        await bare.CloseAsync("done", second);
        await bare.CloseAsync("done");
    }

    [Theory]
    [InlineData("target", "target names part of a config file")]
    [InlineData("config", "config names part of a config file")]
    [InlineData("test", "test names part of a config file")]
    [InlineData("app", "app describes the session engine opens")]
    public async Task Refuses_an_engine_session_with_part_of_a_config_file_before_anything_loads(
        string argument,
        string message
    )
    {
        var fake = new FakeEngine();
        var options = argument switch
        {
            "target" => new E2E.Cli.Session.OpenSessionOptions
            {
                Engine = new EngineRef("@e2e-dev/web"),
                Target = "web",
            },
            "config" => new E2E.Cli.Session.OpenSessionOptions
            {
                Engine = new EngineRef("@e2e-dev/web"),
                Config = "e2e.config.json",
            },
            "test" => new E2E.Cli.Session.OpenSessionOptions { Engine = new EngineRef("@e2e-dev/web"), Test = "A.B.C" },
            _ => new E2E.Cli.Session.OpenSessionOptions
            {
                App = JsonDocument.Parse("""{"url":"http://127.0.0.1:1"}""").RootElement,
            },
        };
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => Host(fake).OpenAsync(options));
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains(message, refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, fake.AttemptsStarted);
    }

    [Fact]
    public async Task Refuses_a_session_on_another_config_before_reading_it()
    {
        var read = new List<string>();
        var mixed = Host(new FakeEngine(), maxSessions: 2, onLoad: path => read.Add(Path.GetFileName(path)));
        var first = SessionId(await mixed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var other = await Assert.ThrowsAsync<ConfigurationException>(() =>
            mixed.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Config = "other.config.json" })
        );
        Assert.Equal("CONFIG_IN_USE", other.Code);
        Assert.Contains(
            $"session {first} is open on config {Path.Combine(_dir, "e2e.config.json")}",
            other.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(["e2e.config.json"], read);
        await mixed.CloseAsync("done");
    }

    [Fact]
    public async Task Threads_per_call_cancellation_into_screenshot_file_writes_and_leaves_no_file_behind_when_cancelled()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var seenSignal = default(CancellationToken);
        var fake = new FakeEngine
        {
            Also = EngineCapabilities.Screenshot,
            OnScreenshot = async (_, context) =>
            {
                seenSignal = context.Signal;
                started.TrySetResult();
                await release.Task.WaitAsync(Patience);
                return Blob.FromBytes([1], "image/png");
            },
        };
        var coded = Host(fake);
        var id = SessionId(await coded.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        try
        {
            using var cancel = new CancellationTokenSource();
            var pending = coded.CallAsync(id, "screenshot", Json("""{"path":"shots/aborted.png"}"""), cancel.Token);
            await started.Task.WaitAsync(Patience);
            Assert.False(seenSignal.IsCancellationRequested);
            await cancel.CancelAsync();
            Assert.True(seenSignal.IsCancellationRequested);
            var result = await pending.WaitAsync(Patience);
            Assert.True(result.Result.IsError);
            Assert.Equal("CANCELLED", result.ErrorCode);
            release.TrySetResult();
            await coded.CallAsync(id, "observe", Json("{}"), CancellationToken.None).WaitAsync(Patience);
            Assert.False(File.Exists(Path.Combine(_dir, "shots/aborted.png")));
        }
        finally
        {
            release.TrySetResult();
            await coded.CloseAsync("done", id);
        }
    }

    [Fact]
    public async Task Cancels_a_session_still_opening_when_it_shuts_down_waits_for_it_and_admits_none_meanwhile()
    {
        var loading = new TaskCompletionSource();
        var fake = new FakeEngine();
        var shutting = Host(fake, loaded: loading.Task);
        var opening = shutting.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var shutDown = false;
        var closed = shutting
            .CloseAllAsync("server shutdown")
            .ContinueWith(
                task =>
                {
                    shutDown = true;
                    return task.Result;
                },
                TaskScheduler.Default
            );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            shutting.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("SESSION_OPEN", refused.Code);
        Assert.Equal("the server is shutting down; no session can open", refused.Message);
        await Task.Delay(50);
        Assert.False(shutDown);
        loading.SetResult();
        var cancelled = await Assert.ThrowsAsync<InfrastructureException>(() => opening);
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Null(await closed);
        Assert.False(shutting.IsOpen);
        Assert.Equal(0, fake.AttemptsStarted);
    }

    [Fact]
    public async Task Tears_down_an_attempt_whose_first_observation_failed_then_opens_the_next_one()
    {
        var broken = true;
        var fake = new FakeEngine
        {
            OnObserve = () =>
            {
                if (broken)
                {
                    throw new InvalidOperationException("screen unavailable");
                }
            },
        };
        var flaky = Host(fake);
        // The engine-to-session adapter reports the engine's plain exception as ENGINE_FAILURE, keeping it as the cause; the phase hands
        // it on as an agent error (upstream's toAgentError), the engine error as its cause.
        var agentFailure = await Assert.ThrowsAsync<AgentException>(() =>
            flaky.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        var failure = Assert.IsType<EngineException>(agentFailure.InnerException);
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
        Assert.Contains("screen unavailable", failure.Message, StringComparison.Ordinal);
        Assert.False(flaky.IsOpen);
        Assert.Equal(1, fake.AttemptsStarted);
        Assert.Equal(1, fake.Disposes);
        broken = false;
        Assert.Contains(
            "\n\nScreen: revision ",
            await flaky.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()),
            StringComparison.Ordinal
        );
        await flaky.CloseAsync("done");
        Assert.Equal(2, fake.AttemptsStarted);
        Assert.Equal(2, fake.Disposes);
    }

    [Fact]
    public async Task Opens_the_next_session_on_a_shared_engine_whose_last_teardown_failed()
    {
        var disposes = 0;
        var fake = new FakeEngine
        {
            OnDispose = () =>
                disposes++ == 0 ? throw new InvalidOperationException("dispose failed") : Task.CompletedTask,
        };
        var shared = Host(fake);
        await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Contains("dispose failed", await shared.CloseAsync("done"), StringComparison.Ordinal);
        Assert.Contains(
            "\n\nScreen: revision ",
            await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()),
            StringComparison.Ordinal
        );
        await shared.CloseAsync("done");
        Assert.Equal(2, fake.AttemptsStarted);
        // The fake counts only the disposals that succeeded, so the calls are counted here.
        Assert.Equal(2, disposes);
    }

    [Fact]
    public async Task Redacts_a_secret_an_engine_error_carries_from_the_cleanup_line_of_close_session_and_the_shutdown_summary()
    {
        var fake = new FakeEngine
        {
            OnDispose = () => throw new InvalidOperationException("end failed for admin:kiosk-pw"),
        };
        var leaky = Host(fake, secrets: "\"adminPassword\": \"kiosk-pw\"");
        var specs = E2E.Cli.Mcp.McpTools.McpToolSpecs(leaky).ToDictionary(spec => spec.Name);
        await specs["open_session"].Call(Json("{}"), CancellationToken.None);
        var closed = await specs["close_session"].Call(Json("{}"), CancellationToken.None);
        var text = Text(closed);
        Assert.Contains("Cleanup:", text, StringComparison.Ordinal);
        Assert.Contains("admin:<secret:adminPassword>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("kiosk-pw", text, StringComparison.Ordinal);
        await leaky.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var summary = await leaky.CloseAllAsync("server shutdown");
        Assert.Contains("admin:<secret:adminPassword>", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("kiosk-pw", summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_configs_secrets_from_an_open_session_failure_and_the_log_before_any_session_exists()
    {
        var fake = new FakeEngine
        {
            OnStart = () => throw new InvalidOperationException("boot failed with token open-fail-token-1"),
        };
        var leaky = Host(fake, secrets: "\"bootToken\": \"open-fail-token-1\"");
        var result = await E2E.Cli.Mcp.McpTools.McpToolSpecs(leaky)[0].Call(Json("{}"), CancellationToken.None);
        var text = Text(result);
        Assert.True(result.IsError);
        Assert.Contains("<secret:bootToken>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("open-fail-token-1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Catalogs_a_pointer_verb_only_for_the_action_kind_the_engine_declares()
    {
        var host = Host(new FakeEngine { Kinds = ["tap", "doubleTap", "hover", "dragTo"] });
        var opened = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var names = ServedCli.CatalogNames(opened);
        Assert.Equal(
            ["observe", "tap", "double_tap", "hover", "type", "press", "drag", "navigate", "locate", "test_lines"],
            names
        );
        Assert.Contains("- drag {target, to}: ", opened, StringComparison.Ordinal);
        var call = E2E.Cli.Mcp.McpTools.McpToolSpecs(host).Single(spec => spec.Name == "call");
        var pressed = await call.Call(
            Json("""{ "tool": "long_press", "args": { "target": "k-1" } }"""),
            CancellationToken.None
        );
        Assert.True(pressed.IsError);
        Assert.Contains("UNSUPPORTED_CAPABILITY", Text(pressed), StringComparison.Ordinal);
        Assert.Contains("declares no such action", Text(pressed), StringComparison.Ordinal);
        await host.CloseAsync("done");
    }

    [Fact]
    public async Task Catalogs_the_point_tools_after_the_screenshot_and_hover_at_and_drag_at_only_for_their_pointer_kinds()
    {
        var host = Host(new FakeEngine { Also = EngineCapabilities.Screenshot, Pointer = ["tap"] });
        var names = ServedCli.CatalogNames(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        // The fake engine lists the hover and drag node verbs, so hover_at and drag_at are offered too (they fall back to the node verbs).
        Assert.Equal(
            ["screenshot", "tap_at", "hover_at", "drag_at", "type_at", "press_at", "select_at"],
            names.SkipWhile(name => name != "screenshot").TakeWhile(name => name != "locate")
        );
        await host.CloseAsync("done");

        var pointing = Host(
            new FakeEngine { Also = EngineCapabilities.Screenshot, Pointer = ["tap", "hover", "dragTo"] }
        );
        var all = ServedCli.CatalogNames(await pointing.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        Assert.Equal(
            ["tap_at", "hover_at", "drag_at", "type_at", "press_at", "select_at"],
            all.Where(name => name.EndsWith("_at", StringComparison.Ordinal))
        );
        await pointing.CloseAsync("done");

        // Without a screenshot there is nothing to read a point from.
        var blind = Host(new FakeEngine { Pointer = ["tap"] });
        Assert.DoesNotContain(
            ServedCli.CatalogNames(await blind.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())),
            name => name.EndsWith("_at", StringComparison.Ordinal)
        );
        await blind.CloseAsync("done");
    }

    [Fact]
    public async Task Catalogs_only_the_verbs_the_engine_declares()
    {
        var host = Host(new FakeEngine());
        var opened = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var names = ServedCli.CatalogNames(opened);
        Assert.Equal(
            [
                "observe",
                "tap",
                "double_tap",
                "long_press",
                "right_click",
                "hover",
                "type",
                "press",
                "select",
                "check",
                "uncheck",
                "clear",
                "drag",
                "navigate",
                "locate",
                "test_lines",
            ],
            names
        );
        var call = E2E.Cli.Mcp.McpTools.McpToolSpecs(host).Single(spec => spec.Name == "call");
        var scrolled = await call.Call(
            Json("""{ "tool": "scroll", "args": { "direction": "down" } }"""),
            CancellationToken.None
        );
        Assert.True(scrolled.IsError);
        Assert.Contains("UNSUPPORTED_CAPABILITY", Text(scrolled), StringComparison.Ordinal);
        Assert.Contains("declares no such action", Text(scrolled), StringComparison.Ordinal);
        await host.CloseAsync("done");
    }

    // .NET-only: the catalog is the grammar the engine's declared action kinds unlock (upstream builds it from grammarTools, so it follows
    // declaredVerbs): fill unlocks type, check needs both check and uncheck, and the keyboard of the fake engine takes type and press without a target.
    [Fact]
    public async Task Catalogs_a_node_verb_only_for_the_action_kinds_the_engine_declares()
    {
        var host = Host(new FakeEngine { Kinds = ["tap", "fill", "press", "selectOption", "check"] });
        var names = ServedCli.CatalogNames(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        Assert.Equal(["observe", "tap", "type", "press", "select", "navigate", "locate", "test_lines"], names);
        await host.CloseAsync("done");

        var both = Host(new FakeEngine { Kinds = ["check", "uncheck", "clear", "doubleTap"] });
        Assert.Equal(
            ["observe", "double_tap", "type", "press", "check", "uncheck", "clear", "navigate", "locate", "test_lines"],
            ServedCli.CatalogNames(await both.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()))
        );
        await both.CloseAsync("done");

        var keyboard = Host(new FakeEngine { Kinds = [], Also = EngineCapabilities.Keyboard });
        var opened = await keyboard.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Equal(["observe", "type", "press", "navigate", "locate", "test_lines"], ServedCli.CatalogNames(opened));
        Assert.Contains("- type {text, replace?}: ", opened, StringComparison.Ordinal);
        Assert.Contains("- press {key, times?}: ", opened, StringComparison.Ordinal);
        await keyboard.CloseAsync("done");
    }

    [Fact]
    public async Task Launches_a_device_targets_pinned_app_before_the_first_observation()
    {
        var fake = new FakeEngine { Device = true };
        var device = Host(
            fake,
            config: """{ "targets": [{ "name": "device", "platform": "ios", "app": { "bundleId": "com.example.greeter" } }] }"""
        );
        var text = await device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Contains("App: com.example.greeter, launched fresh.", text, StringComparison.Ordinal);
        Assert.Matches(@"\n\nScreen: revision \S+, path /, \d+ nodes, not listed\..*\z", text);
        Assert.Equal(["restart", "observe"], fake.Operations.Take(2));
        await device.CloseAsync("done");
    }

    [Fact]
    public async Task Says_how_the_engine_opened_the_pinned_app_when_it_logged_that_not_that_it_launched_it_fresh()
    {
        var fake = new FakeEngine
        {
            Device = true,
            RestartLog = "attached to the copy of Greeter the user already runs (process 42)",
        };
        var device = Host(
            fake,
            config: """{ "targets": [{ "name": "device", "platform": "ios", "app": { "bundleId": "com.example.greeter" } }] }"""
        );
        var text = await device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Contains(
            "App: com.example.greeter; attached to the copy of Greeter the user already runs (process 42).\n",
            text,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("launched fresh", text, StringComparison.Ordinal);
        await device.CloseAsync("done");
    }

    [Fact]
    public async Task Redacts_a_configured_secret_in_the_targets_appIdentity_from_the_opening_text()
    {
        var fake = new FakeEngine { Device = true };
        var device = Host(
            fake,
            config: """{ "secrets": { "tenant": "identity-tenant-1" }, "targets": [{ "name": "device", "platform": "ios", "appIdentity": "greeter-identity-tenant-1", "app": { "bundleId": "com.example.greeter" } }] }"""
        );
        var text = await device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Contains("App: greeter-<secret:tenant>, launched fresh.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("identity-tenant-1", text, StringComparison.Ordinal);
        await device.CloseAsync("done");
    }

    /// <summary>Partial: upstream also reads the screen through <c>run_code</c>, which the port has not (CLAUDE.md, "No run_code").</summary>
    [Fact]
    public async Task Partial_refuses_locate_where_the_engine_blocks_only_the_agent_while_run_code_still_reads_the_screen()
    {
        var fake = new FakeEngine
        {
            OnLocate = origin =>
            {
                if (origin == OperationOrigin.Agent)
                {
                    throw new ConfigurationException("POLICY_DENIED", "the app hides this screen from the agent");
                }
            },
        };
        var blocked = Host(fake);
        var id = SessionId(await blocked.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var located = await blocked.CallAsync(id, "locate", Json("""{"role":"button"}"""), CancellationToken.None);
        Assert.Equal("POLICY_DENIED", located.ErrorCode);
        await blocked.CloseAsync("done", id);
    }

    /// <summary>.NET-only: upstream's tests do not cancel an <c>open_session</c> while the device launches its app.</summary>
    [Fact]
    public async Task Surfaces_a_cancel_during_the_launch_of_a_pinned_app_as_a_cancel_and_disposes_the_engine()
    {
        var launching = new TaskCompletionSource();
        var fake = new FakeEngine
        {
            Device = true,
            OnRestart = async token =>
            {
                launching.SetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
        };
        var device = Host(
            fake,
            config: """{ "targets": [{ "name": "device", "platform": "ios", "app": { "bundleId": "com.example.greeter" } }] }"""
        );
        using var request = new CancellationTokenSource();
        var opening = device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions(), request.Token);
        await launching.Task.WaitAsync(Patience);
        await request.CancelAsync();
        // The step is cut on the cancel, as upstream's execute cuts it with a TestError('CANCELLED'): a TestException, which is an E2EException.
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() => opening);
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.False(device.IsOpen);
        Assert.Equal(1, fake.Disposes);
    }

    /// <summary>.NET-only: no upstream <c>it</c> covers an engine that pins an app, which upstream's session catalog never meets.</summary>
    [Fact]
    public async Task Catalogs_no_navigate_for_an_engine_that_pins_an_app()
    {
        var host = Host(new FakeEngine { Also = EngineCapabilities.PinnedApp });
        var opened = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.DoesNotContain("navigate", ServedCli.CatalogNames(opened));
        await host.CloseAsync("done");
    }

    /// <summary>Upstream's <c>catalogs and runs the project tools of a custom engine target, with only the verbs it declares</c>.</summary>
    [Fact]
    public async Task Catalogs_and_runs_the_project_tools_of_a_custom_engine_target_with_only_the_verbs_it_declares()
    {
        var app = JsonSerializer.Serialize(Path.Combine(AppContext.BaseDirectory, "E2E.Tests.App.dll"));
        var host = Host(
            new FakeEngine
            {
                Device = true,
                PlatformName = "kiosk",
                ButtonName = "Start order",
            },
            config: $$"""
            { "targets": [{ "name": "web", "app": { "url": "http://localhost" } }],
              "agents": { "default": { "tools": {
                "seed_data": { "description": "Seed a tenant with demo data.", "mutates": true,
                  "inputSchema": { "type": "object", "properties": { "tenant": { "type": "string" } }, "required": ["tenant"], "additionalProperties": false },
                  "command": ["dotnet", {{app}}, "echo-input", "Seeded {tenant}."] },
                "shake": { "description": "Shake the phone.", "mutates": true, "platforms": ["ios"],
                  "command": ["dotnet", {{app}}, "print", "0", "shaken"] },
                "kiosk_reset": { "description": "Reset the kiosk.", "mutates": true, "platforms": ["kiosk"],
                  "command": ["dotnet", {{app}}, "print", "0", "kiosk reset"] }
              } } } }
            """,
            configure: (config, engine) =>
                config
                    .WithTarget(
                        new TargetConfig
                        {
                            Name = "kiosk",
                            Platform = engine.Engine.Platform,
                            App = new AppConfig(),
                        }
                    )
                    .WithTools(
                        new Dictionary<string, AgentTool>
                        {
                            ["count_nodes"] = new AgentTool(
                                "Count the nodes on screen.",
                                new JsonObject
                                {
                                    ["type"] = "object",
                                    ["properties"] = new JsonObject(),
                                    ["additionalProperties"] = false,
                                },
                                mutates: false,
                                async (_, context, cancellationToken) =>
                                {
                                    var observation = await context.ObserveAsync(null, cancellationToken);
                                    return observation.Text.Split('\n').Length.ToString(CultureInfo.InvariantCulture)
                                        + " nodes";
                                }
                            ),
                        }
                    )
        );
        var pathed = await Assert.ThrowsAsync<ConfigurationException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "kiosk", Path = "/menu" })
        );
        Assert.True(pathed.Code == "INVALID_ARGUMENT", pathed.Message);
        Assert.Contains("open_session: path opens a page", pathed.Message, StringComparison.Ordinal);
        Assert.False(host.IsOpen);
        var opened = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "kiosk" });
        var id = SessionId(opened);
        Assert.Contains("platform kiosk, engine kiosk", opened, StringComparison.Ordinal);
        Assert.Contains("- seed_data {tenant}: Seed a tenant with demo data.", opened, StringComparison.Ordinal);
        Assert.Contains("- count_nodes: Count the nodes on screen. [read-only]", opened, StringComparison.Ordinal);
        Assert.Contains(
            "button \"Start order\"",
            Text(await host.CallAsync(id, "observe", Json("{}"), CancellationToken.None)),
            StringComparison.Ordinal
        );
        var names = ServedCli.CatalogNames(opened);
        Assert.Contains("seed_data", names);
        Assert.Contains("count_nodes", names);
        Assert.Contains("kiosk_reset", names);
        Assert.DoesNotContain("shake", names);
        Assert.DoesNotContain("scroll", names);

        var seeded = await host.CallAsync(id, "seed_data", Json("""{"tenant":"acme"}"""), CancellationToken.None);
        Assert.NotEqual(true, seeded.IsError);
        Assert.Equal("Seeded acme.", Text(seeded));
        var counted = await host.CallAsync(id, "count_nodes", Json("{}"), CancellationToken.None);
        Assert.True(counted.IsError != true, Text(counted));
        Assert.Matches(new Regex(@"^\d+ nodes$", RegexOptions.None, TimeSpan.FromSeconds(5)), Text(counted));
        var reset = await host.CallAsync(id, "kiosk_reset", Json("{}"), CancellationToken.None);
        Assert.NotEqual(true, reset.IsError);
        Assert.Equal("kiosk reset", Text(reset));
        var foreign = await Assert.ThrowsAsync<ConfigurationException>(() =>
            host.CallAsync(id, "shake", Json("{}"), CancellationToken.None)
        );
        Assert.Equal("UNKNOWN_TOOL", foreign.Code);

        var observed = Text(await host.CallAsync(id, "observe", Json("{}"), CancellationToken.None));
        var node = Regex.Match(observed, @"#(\S+) button ""Start order""", RegexOptions.None, TimeSpan.FromSeconds(5));
        Assert.True(node.Success, observed);
        var tapped = Text(
            await host.CallAsync(id, "tap", Json($$"""{"target":"{{node.Groups[1].Value}}"}"""), CancellationToken.None)
        );
        Assert.Contains($"Tapped #{node.Groups[1].Value}.", tapped, StringComparison.Ordinal);
        Assert.Matches(
            new Regex(
                "Screen changes since revision|The screen did not change|No listed node changed",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            tapped
        );

        // The fake declares no viewport swipe, so scroll is a verb this target lacks.
        var scrolled = await Assert.ThrowsAsync<ConfigurationException>(() =>
            host.CallAsync(id, "scroll", Json("""{"direction":"down"}"""), CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", scrolled.Code);
        Assert.Contains("declares no such action", scrolled.Message, StringComparison.Ordinal);

        var closed = await host.CloseAsync("done", id);
        Assert.DoesNotContain("Cleanup:", closed, StringComparison.Ordinal);
    }

    /// <summary>Upstream's <c>renders project tool model output and preserves failed results over MCP</c> (<c>mcp-server.test.ts</c>).</summary>
    [Fact]
    public async Task Renders_project_tool_model_output_and_preserves_failed_results_over_MCP()
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
        var host = Host(
            new FakeEngine(),
            config: """{ "targets": [{ "name": "web", "app": { "url": "http://localhost" } }] }""",
            configure: (config, _) =>
                config.WithTools(
                    new Dictionary<string, AgentTool>
                    {
                        ["render_message"] = new AgentTool(
                            "Render a message for the model.",
                            schema,
                            mutates: false,
                            (_, _, _) => Task.FromResult<JsonNode?>("raw string"),
                            toModelOutput: (_, output) =>
                                new AgentToolModelOutput.Text("formatted: " + output!.GetValue<string>())
                        ),
                        ["render_failure"] = new AgentTool(
                            "Render a failed result for the model.",
                            new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["format"] = new JsonObject
                                    {
                                        ["type"] = "string",
                                        ["enum"] = new JsonArray("text", "json"),
                                    },
                                },
                                ["required"] = new JsonArray("format"),
                            },
                            mutates: false,
                            (_, _, _) => Task.FromResult<JsonNode?>(new JsonObject { ["reason"] = "not available" }),
                            toModelOutput: (input, output) =>
                                input["format"]!.GetValue<string>() == "text"
                                    ? new AgentToolModelOutput.Text(
                                        output!["reason"]!.GetValue<string>(),
                                        IsError: true
                                    )
                                    : new AgentToolModelOutput.Json(output, IsError: true)
                        ),
                    }
                )
        );
        var opened = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var id = SessionId(opened);

        var message = await host.CallAsync(id, "render_message", Json("{}"), CancellationToken.None);
        Assert.True(message.IsError != true, Text(message));
        Assert.Equal("formatted: raw string", Text(message));
        var failureText = await host.CallAsync(
            id,
            "render_failure",
            Json("""{"format":"text"}"""),
            CancellationToken.None
        );
        Assert.True(failureText.IsError);
        Assert.Equal("not available", Text(failureText));
        var failureJson = await host.CallAsync(
            id,
            "render_failure",
            Json("""{"format":"json"}"""),
            CancellationToken.None
        );
        Assert.True(failureJson.IsError);
        Assert.Equal("not available", JsonNode.Parse(Text(failureJson))!["reason"]!.GetValue<string>());
        await host.CloseAsync("done", id);
    }

    /// <summary>.NET-only: no upstream <c>it</c> covers a project tool of an MCP session that keeps a screenshot, which upstream's session context supports (<c>mcp-step-attachment.test.ts</c> covers only the attached path).</summary>
    [Fact]
    public async Task Serves_a_project_tool_that_attaches_a_screenshot()
    {
        var empty = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(),
            ["additionalProperties"] = false,
        };
        var host = Host(
            new FakeEngine(),
            config: """{ "targets": [{ "name": "web", "app": { "url": "http://localhost" } }] }""",
            configure: (config, _) =>
                config.WithTools(
                    new Dictionary<string, AgentTool>
                    {
                        ["capture_evidence"] = new AgentTool(
                            "Keep a screenshot as evidence.",
                            empty,
                            mutates: false,
                            async (_, context, cancellationToken) =>
                                await context.AttachScreenshotAsync(
                                    new ExecutorPixels([0x89, 0x50, 0x4E, 0x47], "image/png", 1, 1, 1, 0),
                                    "checkout evidence",
                                    cancellationToken
                                )
                        ),
                    }
                )
        );
        var id = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));

        var attached = Text(await host.CallAsync(id, "capture_evidence", Json("{}"), CancellationToken.None));
        Assert.Equal(id + ":artifact:0", attached);
        var saved = Directory.GetFiles(_dir, "checkout-evidence.png", SearchOption.AllDirectories);
        Assert.Single(saved);
        Assert.Contains(Path.Combine("mcp", id), saved[0], StringComparison.Ordinal);
        await host.CloseAsync("done", id);
    }

    [Fact]
    public async Task Redacts_URL_credentials_query_strings_and_fragments_when_open_session_fails_to_navigate()
    {
        var failing = Host(
            new FakeEngine
            {
                OnNavigate = () =>
                    throw new InvalidOperationException(
                        "net::ERR_ABORTED at /login?token=secret123#frag and https://user:hunter2@app.test/login?token=secret123#frag"
                    ),
            }
        );
        var opened = await failing.OpenAsync(
            new E2E.Cli.Session.OpenSessionOptions { Path = "/login?token=secret123#frag" }
        );
        var id = SessionId(opened);
        try
        {
            Assert.Contains("Opening /login failed:", opened, StringComparison.Ordinal);
            Assert.DoesNotMatch("hunter2|secret123|frag", opened);
        }
        finally
        {
            await failing.CloseAsync("done", id);
        }

        var initial = Host(
            new FakeEngine
            {
                OnNavigate = () =>
                    throw new InvalidOperationException(
                        "net::ERR_ABORTED at https://app.test/login?token=secret123#frag"
                    ),
            },
            config: """{ "targets": [{ "name": "web", "app": { "url": "https://app.test/login" } }] }"""
        );
        var initialOpened = await initial.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var initialId = SessionId(initialOpened);
        try
        {
            Assert.Contains("Opening https://app.test/login failed:", initialOpened, StringComparison.Ordinal);
            Assert.DoesNotMatch("secret123|frag", initialOpened);
        }
        finally
        {
            await initial.CloseAsync("done", initialId);
        }

        // Redirected URL extending the input query (with & or ;) and bracketed echoes must all be redacted.
        var redirected = Host(
            new FakeEngine
            {
                OnNavigate = () =>
                    throw new InvalidOperationException(
                        "net::ERR_ABORTED at https://app.test/login?token=abc&session=SECRET_SESSION and /login?token=abc;session=SECRET_SEMI and /login?token=abc&filter[x]=1&session=SECRET_BRACKET and (/login?token=abc&next=(a)&session=SECRET_PAREN) and [/login?token=abc]"
                    ),
            }
        );
        var redirOpened = await redirected.OpenAsync(
            new E2E.Cli.Session.OpenSessionOptions { Path = "/login?token=abc" }
        );
        var redirId = SessionId(redirOpened);
        try
        {
            Assert.DoesNotMatch("SECRET_SESSION|SECRET_SEMI|SECRET_BRACKET|SECRET_PAREN|token=abc", redirOpened);
        }
        finally
        {
            await redirected.CloseAsync("done", redirId);
        }

        // Without app.url the port refuses a path before the engine runs (INVALID_ARGUMENT, where upstream's engine refuses it as
        // APP_URL_REQUIRED), and the refusal never echoes the path, so whitespace-padded, spaced, and userinfo paths cannot leak.
        var noBase = Host(
            new FakeEngine(),
            config: """{ "targets": [{ "name": "web", "platform": "web", "app": {} }] }"""
        );
        foreach (
            var badPath in new[]
            {
                " /reset?token=secret999#frag ",
                "/cb?q=a b&token=secret999",
                " /user:secret999@sso.test/cb?code=xyz ",
            }
        )
        {
            var refusal = await Assert.ThrowsAsync<ConfigurationException>(() =>
                noBase.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Path = badPath })
            );
            Assert.Equal("INVALID_ARGUMENT", refusal.Code);
            Assert.DoesNotMatch("secret999|frag|code=xyz", refusal.Message);
        }
    }

    /// <summary>.NET-only: no upstream <c>it</c> covers the refusal of <c>open_session {path}</c> on a target that declares no <c>app.url</c>.</summary>
    [Fact]
    public async Task Refuses_an_open_session_path_on_a_target_that_declares_no_app_url()
    {
        var host = Host(
            new FakeEngine { Device = true },
            config: """{ "targets": [{ "name": "device", "platform": "ios", "app": { "bundleId": "com.example.greeter" } }] }"""
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Path = "/menu" })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains("declares no app.url", refused.Message, StringComparison.Ordinal);
        Assert.False(host.IsOpen);
    }

    /// <summary>.NET-only: upstream refuses a second session on one engine instance (<c>ENGINE_IN_USE</c>); the port refuses a second on one device.</summary>
    [Fact]
    public async Task Refuses_a_second_session_on_a_device_target_until_the_first_closes()
    {
        var device = Host(new FakeEngine { Also = EngineCapabilities.PinnedApp }, maxSessions: 2);
        var first = SessionId(await device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        var other = await Assert.ThrowsAsync<ConfigurationException>(() =>
            device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("ENGINE_IN_USE", other.Code);
        Assert.Contains($"session {first} is driving it", other.Message, StringComparison.Ordinal);
        await device.CloseAsync("done", first);
        await device.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        await device.CloseAsync("done");
    }

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Text(ModelContextProtocol.Protocol.CallToolResult result) =>
        string.Join(
            '\n',
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(part => part.Text)
        );

    [Fact]
    public async Task Records_only_between_start_recording_and_stop_recording_and_saves_a_recording_still_running_at_close()
    {
        var fake = new FakeEngine { Also = EngineCapabilities.Video | EngineCapabilities.Screenshot };
        var recording = Host(fake);
        var opened = await recording.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Matches(
            new Regex(
                @"^- start_recording \{name\?\}: Start recording a video of the app, for a person to watch: .*\.$",
                RegexOptions.Multiline,
                TimeSpan.FromSeconds(5)
            ),
            opened
        );
        Assert.Matches(
            new Regex(
                @"^- stop_recording: Stop the running recording and save it: .*\.$",
                RegexOptions.Multiline,
                TimeSpan.FromSeconds(5)
            ),
            opened
        );
        Assert.DoesNotContain("startVideo", fake.Operations);
        var id = SessionId(opened);
        var recordings = Path.Combine(_dir, ".e2e", "videos", id);

        var started = Text(
            await recording.CallAsync(id, "start_recording", Json("""{"name":"demo"}"""), CancellationToken.None)
        );
        Assert.Contains("Recording 1 \"demo\" started.", started, StringComparison.Ordinal);
        var stopped = Text(await recording.CallAsync(id, "stop_recording", Json("{}"), CancellationToken.None));
        Assert.Matches(
            new Regex(
                @"^Recording 1 ""demo"" stopped after \d+\.\d s\.\n- (\S+)$",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            stopped
        );
        Assert.EndsWith("- " + Path.Combine(recordings, "1-demo.webm"), stopped, StringComparison.Ordinal);
        var nothing = Text(await recording.CallAsync(id, "stop_recording", Json("{}"), CancellationToken.None));
        Assert.Equal("Nothing is recording; start_recording starts a recording.", nothing);
        var badName = await recording.CallAsync(
            id,
            "start_recording",
            Json("""{"name":"../escape"}"""),
            CancellationToken.None
        );
        Assert.True(badName.IsError);
        Assert.Matches(
            new Regex(@"^INVALID_ARGUMENT: call start_recording: name: ", RegexOptions.None, TimeSpan.FromSeconds(5)),
            Text(badName)
        );

        await recording.CallAsync(id, "start_recording", Json("{}"), CancellationToken.None);
        var closed = await recording.CloseAsync("done");
        Assert.Matches(
            new Regex(
                @"^Session \S+ closed \(done\); \d+ tool calls ran\.\nRecording 2 stopped after \d+\.\d s\.\n- \S+$",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            ),
            closed
        );
        Assert.EndsWith("- " + Path.Combine(recordings, "2.webm"), closed, StringComparison.Ordinal);
        Assert.Equal(
            ["1-demo.webm", "2.webm"],
            Directory
                .GetFiles(recordings)
                .Select(file => Path.GetFileName(file))
                .Order(StringComparer.Ordinal)
                .ToArray()
        );
    }

    [Fact]
    public async Task Lists_no_recording_tools_when_the_engine_records_no_video()
    {
        var plain = Host(new FakeEngine());
        var opened = await plain.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.DoesNotContain("start_recording", opened, StringComparison.Ordinal);
        var closed = await plain.CloseAsync("done");
        Assert.DoesNotContain("Recording", closed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stops_the_server_a_hung_start_left_running_when_the_request_is_cancelled_and_starts_it_again_for_the_next_one()
    {
        var port = FreePort();
        using var client = new HttpClient();
        var cancelling = AppHost(
            maxSessions: 4,
            new ServerOptions
            {
                Executable = TestApp(),
                Args = ["serve-logged", port.ToString(CultureInfo.InvariantCulture)],
                Port = port,
                ReadyPath = "/never-ready",
                StartupTimeout = TimeSpan.FromSeconds(600),
                InheritEnv = ["DOTNET_ROOT"],
            }
        );

        foreach (var starts in new[] { "app\n", "app\napp\n" })
        {
            using var request = new CancellationTokenSource();
            var opening = cancelling.OpenAsync(new E2E.Cli.Session.OpenSessionOptions(), request.Token);
            await UntilAsync(async () =>
            {
                try
                {
                    using var response = await client.GetAsync($"http://127.0.0.1:{port}");
                    return response.IsSuccessStatusCode;
                }
                catch (HttpRequestException)
                {
                    return false;
                }
            });
            Assert.Equal(starts, StartupLog());
            await request.CancelAsync();
            Assert.Equal(
                EngineErrorCodes.Cancelled,
                (await Assert.ThrowsAsync<InfrastructureException>(() => opening)).Code
            );
            Assert.False(await ListeningAsync(port));
            Assert.False(cancelling.IsOpen);
        }
    }

    [Fact]
    public async Task Logs_a_warning_with_recent_output_when_a_shared_server_exits_and_restarts_it_for_the_sessions_opened_after()
    {
        var port = FreePort();
        var shared = AppHost(
            maxSessions: 2,
            new ServerOptions
            {
                Executable = TestApp(),
                Args = ["serve-crash", port.ToString(CultureInfo.InvariantCulture)],
                Port = port,
                Log = "app.log",
                InheritEnv = ["DOTNET_ROOT"],
            }
        );
        var first = SessionId(await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
        try
        {
            Assert.Contains($"info: service: service \"app\": listening at http://127.0.0.1:{port}/", Logged());
            var crash = Path.Combine(_dir, "crash");
            await File.WriteAllTextAsync(crash, "");
            const string Exited =
                "warning: service: service \"app\": the server exited with code 1 after becoming ready";
            await UntilAsync(() => Logged().Any(line => line.StartsWith(Exited, StringComparison.Ordinal)));
            Assert.Contains(
                "fatal: boom from shared app",
                Logged().First(line => line.StartsWith(Exited, StringComparison.Ordinal)),
                StringComparison.Ordinal
            );
            File.Delete(crash);
            var second = SessionId(await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
            Assert.Equal("app\napp\n", StartupLog());
            await shared.CloseAsync("done", first);
            var third = SessionId(await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));
            Assert.Equal("app\napp\n", StartupLog());
            await shared.CloseAsync("done", second);
            using (var client = new HttpClient())
            {
                Assert.Equal("ok", await client.GetStringAsync($"http://127.0.0.1:{port}"));
            }

            await shared.CloseAsync("done", third);
            Assert.False(await ListeningAsync(port));
        }
        finally
        {
            await shared.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_processes_a_shared_server_leaves_behind_when_it_exits_before_the_next_session_starts_it_again()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var port = FreePort();
        var shared = AppHost(
            maxSessions: 2,
            new ServerOptions
            {
                Executable = TestApp(),
                Args = ["serve-launcher", port.ToString(CultureInfo.InvariantCulture)],
                Port = port,
                InheritEnv = ["DOTNET_ROOT"],
            }
        );
        await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        try
        {
            var exit = Path.Combine(_dir, "exit-leader");
            await File.WriteAllTextAsync(exit, "");
            await UntilAsync(() =>
                Logged()
                    .Any(line =>
                        line.Contains("the server exited with code 0 after becoming ready", StringComparison.Ordinal)
                    )
            );
            File.Delete(exit);
            await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
            Assert.Equal("app\napp\n", StartupLog());
        }
        finally
        {
            await shared.CloseAllAsync("done");
        }

        await UntilAsync(async () => !await ListeningAsync(port));
    }

    [Fact]
    public async Task Fails_open_session_instead_of_mixing_a_service_that_failed_while_the_session_started_with_its_replacement()
    {
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Action<Exception>>();
        var running = 0;
        var shared = Host(
            new FakeEngine(),
            create: () => new FakeEngine(),
            config: """{ "cache": "off", "targets": [{ "name": "web", "platform": "web", "app": { "url": "http://127.0.0.1:1" }, "needs": { "backend": true, "seed": true, "frontend": true } }] }""",
            configure: (parsed, _) =>
            {
                var backend = Define.DefineService(context => Backend(context), autoStart: false);
                var seed = Define.DefineService(
                    _ => Seed(),
                    autoStart: false,
                    needs: new Dictionary<string, Service> { ["backend"] = backend }
                );
                var frontend = Define.DefineService(
                    _ => Frontend(),
                    autoStart: false,
                    needs: new Dictionary<string, Service> { ["backend"] = backend, ["seed"] = seed }
                );
                return parsed
                    .WithService("backend", backend)
                    .WithService("seed", seed)
                    .WithService("frontend", frontend);
            }
        );

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        Assert.Contains(
            "service \"backend\" stopped while the session started its services: service \"backend\" failed: the seed dropped the database",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(2, failures.Count);
        await UntilAsync(() => Volatile.Read(ref running) == 0);

        await shared.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        Assert.Equal(3, failures.Count);
        await shared.CloseAsync("done");

        async IAsyncEnumerable<object> Backend(ServiceStartContext context)
        {
            failures.Enqueue(context.Fail);
            Interlocked.Increment(ref running);
            try
            {
                await Task.Yield();
                yield return new { Generation = failures.Count };
            }
            finally
            {
                Interlocked.Decrement(ref running);
            }
        }

        async IAsyncEnumerable<object> Seed()
        {
            if (failures.Count == 1)
            {
                Assert.True(failures.TryPeek(out var fail));
                fail(new InvalidOperationException("the seed dropped the database"));
            }

            await Task.Yield();
            yield return new object();
        }

        static async IAsyncEnumerable<object> Frontend()
        {
            await Task.Yield();
            yield return new object();
        }
    }

    private static string TestApp() =>
        Path.Combine(AppContext.BaseDirectory, "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    // Upstream's `needsApp`: a config whose target opens the URL of the `app` server.
    private SessionHost AppHost(int maxSessions, ServerOptions app) =>
        Host(
            new FakeEngine(),
            maxSessions: maxSessions,
            create: () => new FakeEngine(),
            config: """{ "cache": "off", "targets": [{ "name": "web", "platform": "web", "app": { "service": "app" } }] }""",
            configure: (parsed, _) => parsed.WithService("app", Define.Server(app))
        );

    private string StartupLog() => File.ReadAllText(Path.Combine(_dir, "startup.log"));

    private List<string> Logged()
    {
        lock (_logs)
        {
            return [.. _logs];
        }
    }

    private static async Task<bool> ListeningAsync(int port)
    {
        using var client = new System.Net.Sockets.TcpClient();
        try
        {
            await client.ConnectAsync(System.Net.IPAddress.Loopback, port);
            return true;
        }
        catch (System.Net.Sockets.SocketException)
        {
            return false;
        }
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition did not hold in time");
            await Task.Delay(20);
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static string SessionId(string text) =>
        Regex.Match(text, @"^Session (\S+) open", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition did not hold in time");
            await Task.Delay(20);
        }
    }

    /// <summary>A host whose configs take their engine from <paramref name="engine"/>, one config file at a time.</summary>
    private SessionHost Host(
        FakeEngine engine,
        List<bool>? headedValues = null,
        bool headed = false,
        TimeSpan? idle = null,
        TimeSpan? lifetime = null,
        int maxSessions = 4,
        Task? loaded = null,
        Action<string>? onLoad = null,
        string secrets = "",
        Func<FakeEngine>? create = null,
        List<FakeEngine>? made = null,
        string? config = null,
        Action<E2E.Cli.Session.EngineSession>? onEngineSession = null,
        bool engineConfig = false,
        Action<TargetConfig>? onTarget = null,
        Func<E2EConfig, FakeEngine, E2EConfig>? configure = null,
        Action? onSessionEnd = null
    )
    {
        var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = requested => Path.Combine(_dir, requested ?? "e2e.config.json"),
                LoadConfig = async path =>
                {
                    if (loaded is not null)
                    {
                        await loaded;
                    }

                    onLoad?.Invoke(path);
                    var parsed = E2EConfig.Parse(config ?? FixtureProject.Config(Url, secrets), _dir);
                    return configure is null ? parsed : configure(parsed, engine);
                },
                LoadEngineConfig = session =>
                {
                    onEngineSession?.Invoke(session);
                    if (engineConfig)
                    {
                        return Task.FromResult(E2E.Cli.Session.Config.LoadEngineConfig(_dir, null, session));
                    }

                    return Task.FromResult(E2EConfig.Parse(config ?? FixtureProject.Config(Url, secrets), _dir));
                },
                CreateEngineDefinition = (target, value) =>
                {
                    onTarget?.Invoke(target);
                    headedValues?.Add(value);
                    if (create is null)
                    {
                        return engine.Engine;
                    }

                    var next = create();
                    made?.Add(next);
                    return next.Engine;
                },
                Headed = headed,
                MaxSessions = maxSessions,
                Idle = idle ?? SessionHost.SessionIdle,
                Ttl = lifetime ?? SessionHost.SessionTtl,
                Log = (level, message) =>
                {
                    lock (_logs)
                    {
                        _logs.Add(level + ": " + message);
                    }
                },
                OnSessionEnd = onSessionEnd,
            }
        );
        _hosts.Add(host);
        return host;
    }
}
