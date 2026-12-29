// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

public sealed class ConfigTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-config-root");

    [Fact]
    public void WithExecutor_carries_a_code_executor_on_the_agent_the_file_cannot_name_one_for()
    {
        var config = Parse("""{ "agents": { "default": {}, "fast": {} } }""");
        var executor = new NamedExecutor("custom-brain");

        var run = config.WithExecutor(executor);
        var fast = config.WithExecutor(executor, "fast");

        Assert.Same(executor, run.Agents["default"].CreateOptions().Executor);
        Assert.Null(run.Agents["fast"].CreateOptions().Executor);
        Assert.Same(executor, fast.Agents["fast"].CreateOptions().Executor);
        Assert.Null(config.Agents["default"].CreateOptions().Executor);
    }

    [Fact]
    public void WithExecutor_refuses_an_unnamed_executor_an_unknown_agent_and_a_system_beside_it()
    {
        var config = Parse("""{ "agents": { "default": { "system": "be brief" } } }""");

        var beside = Assert.Throws<ConfigurationException>(() => config.WithExecutor(new NamedExecutor("x")));
        Assert.Contains("agents.default.system", beside.Message);
        Assert.Contains("replaces it", beside.Message);

        var plain = Parse("""{ "agents": { "default": {} } }""");
        Assert.Contains(
            "must be a StepExecutor",
            Assert.Throws<ConfigurationException>(() => plain.WithExecutor(new NamedExecutor(" "))).Message
        );
        Assert.Contains(
            "\"nope\" is not in the config",
            Assert.Throws<ConfigurationException>(() => plain.WithExecutor(new NamedExecutor("x"), "nope")).Message
        );
    }

    private sealed class NamedExecutor(string name) : IStepExecutor
    {
        public string Name => name;

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "ok"));
    }

    [Fact]
    public void Parses_the_upstream_shape()
    {
        var config = Parse(
            """
            {
              "targets": [{ "name": "site", "platform": "web", "app": { "url": "http://127.0.0.1:4173" } }],
              "timeout": 90000,
              "launchTimeout": 20000,
              "actionTimeout": 7000,
              "assertionTimeout": 3000,
              "cleanupTimeout": 4000,
              "retries": 2,
              "agents": { "default": { "model": "gpt-4.1-mini", "baseUrl": "http://localhost:11434/v1", "apiKeyEnv": "LOCAL_KEY", "maxModelCalls": 8 } },
              "cache": { "mode": "read-only", "dir": "recordings", "strict": true },
              "secrets": { "stripe-key": "sk_test_123456" }
            }
            """
        );

        Assert.Equal("site", config.Target.Name);
        Assert.Equal("http://127.0.0.1:4173/", config.Target.App.Url);
        Assert.Equal(TimeSpan.FromSeconds(90), config.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(20), config.LaunchTimeout);
        Assert.Equal(TimeSpan.FromSeconds(7), config.ActionTimeout);
        Assert.Equal(TimeSpan.FromSeconds(3), config.AssertionTimeout);
        Assert.Equal(TimeSpan.FromSeconds(4), config.CleanupTimeout);
        Assert.Equal(2, config.Retries);
        Assert.Equal("gpt-4.1-mini", config.Agent.Model);
        Assert.Equal("http://localhost:11434/v1", config.Agent.BaseUrl);
        Assert.Equal("LOCAL_KEY", config.Agent.ApiKeyEnv);
        Assert.Equal(8, config.Agent.MaxModelCalls);
        Assert.Equal(CacheMode.ReadOnly, config.Cache.Mode);
        Assert.Equal(Path.Combine(Root, "recordings"), config.Cache.Directory);
        Assert.True(config.Cache.Strict);
        Assert.Equal("<secret:stripe-key>", config.Secrets.Get("stripe-key").ToString());
        Assert.IsType<OpenAiCompatibleModel>(config.Agent.CreateModel());
    }

    [Fact]
    public void Reads_named_agents_with_every_ported_key()
    {
        var config = Parse(
            """
            {
              "agents": {
                "default": { "model": "gpt-4.1-mini" },
                "careful": {
                  "model": "gpt-4.1",
                  "judge": "o4-mini",
                  "system": "Check each field before you submit.",
                  "context": "The billing page is under Settings.",
                  "maxSteps": 10,
                  "maxModelCalls": 12,
                  "judgmentTimeout": 45000,
                  "providerOptions": { "openai": { "reasoning_effort": "low" } }
                }
              }
            }
            """
        );

        var careful = config.Agents["careful"];
        Assert.Equal("gpt-4.1", careful.Model);
        Assert.Equal("o4-mini", careful.Judge);
        Assert.Equal("Check each field before you submit.", careful.System);
        Assert.Equal("The billing page is under Settings.", careful.Context);
        Assert.Equal(10, careful.MaxSteps);
        Assert.Equal(12, careful.MaxModelCalls);
        Assert.Equal(TimeSpan.FromSeconds(45), careful.JudgmentTimeout);
        Assert.Equal("low", careful.ProviderOptions!["openai"].GetProperty("reasoning_effort").GetString());
        Assert.Equal("o4-mini", careful.CreateJudge()!.Name);
        var options = careful.CreateOptions();
        Assert.Equal("gpt-4.1", options.Model!.Name);
        Assert.Equal("o4-mini", options.Judge!.Name);

        // No agent inherits another's values.
        Assert.Null(config.Agent.Judge);
        Assert.Null(config.Agent.CreateJudge());
        Assert.Null(config.Agent.MaxSteps);
        Assert.Equal(E2EDefaults.JudgmentTimeout, config.Agent.JudgmentTimeout);
    }

    [Fact]
    public void Defaults_match_upstream()
    {
        var config = Parse("{}");

        Assert.Equal("web", config.Target.Platform);
        Assert.Null(config.Target.App.Url);
        Assert.Equal(TimeSpan.FromSeconds(120), config.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(60), config.LaunchTimeout);
        Assert.Equal(TimeSpan.FromSeconds(30), config.ActionTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), config.AssertionTimeout);
        Assert.Equal(TimeSpan.Zero, config.ToPass.Timeout);
        Assert.Equal([100, 250, 500, 1000], config.ToPass.Intervals!.Select(pause => (int)pause.TotalMilliseconds));
        Assert.Equal([100, 250, 500, 1000], config.PollIntervals.Select(pause => (int)pause.TotalMilliseconds));
        Assert.Equal(TimeSpan.FromSeconds(30), config.CleanupTimeout);
        Assert.Equal(0, config.Retries);
        Assert.Null(config.Agent.CreateModel());
        Assert.Null(config.Agent.MaxSteps);
        Assert.Null(config.Agent.MaxModelCalls);
        Assert.Equal(TimeSpan.FromSeconds(30), config.Agent.JudgmentTimeout);
        Assert.Equal(CacheMode.ReadWrite, config.Cache.Mode);
        Assert.Equal(Path.Combine(Root, ".e2e", "cache"), config.Cache.Directory);
        Assert.False(config.Cache.Strict);
        Assert.False(config.Ci);
    }

    [Fact]
    public void Ci_reads_the_cache_and_retries_once_unless_configured()
    {
        var ci = Env(("CI", "true"));
        var defaults = Parse("{}", ci);
        Assert.True(defaults.Ci);
        Assert.Equal(CacheMode.ReadOnly, defaults.Cache.Mode);
        Assert.Equal(1, defaults.Retries);

        var cacheWithoutMode = Parse("""{ "cache": { "strict": true } }""", ci);
        Assert.Equal(CacheMode.ReadOnly, cacheWithoutMode.Cache.Mode);

        var explicitConfig = Parse("""{ "cache": { "mode": "read-write" }, "retries": 0 }""", ci);
        Assert.Equal(CacheMode.ReadWrite, explicitConfig.Cache.Mode);
        Assert.Equal(0, explicitConfig.Retries);

        Assert.False(Parse("{}", Env(("CI", "false"))).Ci);
        Assert.False(Parse("{}", Env(("CI", "0"))).Ci);
    }

    [Theory]
    [InlineData("""{ "timeot": 1000 }""", "unknown config key \"timeot\"; did you mean \"timeout\"?")]
    [InlineData(
        """{ "app": { "url": "http://x" } }""",
        "unknown config key \"app\"; the app under test is declared on its target"
    )]
    [InlineData("""{ "agent": { "model": "m" } }""", "unknown config key \"agent\"; agents are named")]
    [InlineData(
        """{ "timeouts": { "testMs": 1 } }""",
        "unknown config key \"timeouts\"; timeouts are top-level milliseconds"
    )]
    [InlineData("""{ "workers": 2 }""", "config key \"workers\" is not supported by the .NET port")]
    [InlineData("""{ "cache": { "mod": "off" } }""", "unknown cache config key \"mod\"; did you mean \"mode\"?")]
    [InlineData("""{ "cache": { "mode": "on" } }""", "cache.mode must be \"off\", \"read-only\", or \"read-write\"")]
    [InlineData("""{ "cache": { "strict": "yes" } }""", "cache.strict must be a boolean")]
    [InlineData("""{ "targets": [] }""", "targets must be a non-empty array")]
    [InlineData(
        """{ "targets": [{ "app": { "url": "https://x", "port": 1 } }] }""",
        "target \"web\" app has unknown key \"port\""
    )]
    [InlineData("""{ "targets": [{ "platform": "tvos" }] }""", "targets[0].platform \"tvos\" is not supported")]
    [InlineData(
        """{ "targets": [{ "platform": "ios", "app": { "url": "https://x" } }] }""",
        "target \"ios\" app has unknown key \"url\""
    )]
    [InlineData(
        """{ "targets": [{ "platform": "android", "app": { "appPath": "" } }] }""",
        "targets[0].app.appPath must be a non-empty string"
    )]
    [InlineData(
        """{ "agents": { "default": { "modle": "m" } } }""",
        "unknown agents.default key \"modle\"; did you mean \"model\"?"
    )]
    [InlineData(
        """{ "agents": { "default": { "maxInputTokens": 0 } } }""",
        "agents.default.maxInputTokens must be an integer from 1 through 1000000"
    )]
    [InlineData(
        """{ "agents": { "default": { "maxObservationBytes": 1023 } } }""",
        "agents.default.maxObservationBytes must be an integer from 1024 through 16777216"
    )]
    [InlineData(
        """{ "agents": { "default": { "tools": 5 } } }""",
        "agents.default.tools must be an object of tools by name"
    )]
    [InlineData(
        """{ "agents": { "default": { "tools": { "t": { "mutates": false, "command": ["x"] } } } } }""",
        "agents.default.tools.t.description must be a non-empty string"
    )]
    [InlineData(
        """{ "agents": { "default": { "tools": { "t": { "description": "d", "mutates": false, "command": [] } } } } }""",
        "agents.default.tools.t.command must be a non-empty array of strings: the program, then its arguments"
    )]
    [InlineData(
        """{ "agents": { "default": { "tools": { "t": { "description": "d", "command": ["x"] } } } } }""",
        "agents.default.tools.t.mutates must be true or false: whether running the tool can change the application"
    )]
    [InlineData(
        """{ "agents": { "default": { "tools": { "t": { "description": "d", "mutates": false, "command": ["x"], "run": 1 } } } } }""",
        "agents.default.tools.t has an unknown key \"run\""
    )]
    [InlineData(
        """{ "agents": { "default": { "executor": {} } } }""",
        "agents.default.executor must be a non-empty string"
    )]
    [InlineData(
        """{ "agents": { "default": { "executor": "decision" } } }""",
        "agents.default.executor must be one of \"claude-code\", \"codex\": the config file names a coding agent, and any other executor is code, so set AgentOptions.Executor, or call E2EConfig.WithExecutor"
    )]
    [InlineData(
        """{ "agents": { "default": { "maxSteps": 101 } } }""",
        "agents.default.maxSteps must be an integer from 1 through 100"
    )]
    [InlineData(
        """{ "agents": { "fast": { "maxModelCalls": 0 } } }""",
        "agents.fast.maxModelCalls must be an integer from 1 through 100"
    )]
    [InlineData(
        """{ "agents": { "default": { "judgmentTimeout": 0 } } }""",
        "agents.default.judgmentTimeout must be a positive safe integer of milliseconds, got 0"
    )]
    [InlineData("""{ "agents": { "default": { "system": 3 } } }""", "agents.default.system must be a string")]
    [InlineData(
        """{ "agents": { "default": { "providerOptions": { "openai": 1 } } } }""",
        "agents.default.providerOptions.openai must be an object of provider options"
    )]
    [InlineData("""{ "timeout": 0 }""", "timeout must be a positive safe integer of milliseconds, got 0")]
    [InlineData("""{ "retries": 11 }""", "retries must be an integer from 0 through 10")]
    [InlineData("""{ "secrets": { "pin": "12345" } }""", "secret \"pin\" must be at least 6 characters")]
    [InlineData("""{ "secrets": { "token": null } }""", "secret \"token\" has no value; set E2E_SECRET_TOKEN")]
    [InlineData(
        """{ "secrets": { "api-key": "aaaaaa", "api_key": "bbbbbb" } }""",
        "share the override variable E2E_SECRET_API_KEY"
    )]
    [InlineData("""[]""", "the config must be a JSON object")]
    public void Rejects_an_invalid_config(string json, string message)
    {
        var error = Assert.Throws<ConfigurationException>(() => Parse(json));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_device_target_names_its_app_by_bundle_id_and_build_path()
    {
        var config = Parse(
            """{ "targets": [{ "platform": "android", "app": { "bundleId": "dev.x.app", "appPath": "build/app.apk" } }] }"""
        );

        Assert.Equal("android", config.Target.Platform);
        Assert.Equal("dev.x.app", config.Target.App.BundleId);
        Assert.Equal("build/app.apk", config.Target.App.AppPath);
        Assert.Null(config.Target.App.Url);
    }

    /// <summary>.NET-only: upstream has no windows platform.</summary>
    [Fact]
    public void A_windows_target_names_its_app_by_process_name_and_executable()
    {
        var config = Parse(
            """{ "targets": [{ "platform": "windows", "app": { "bundleId": "Desk", "appPath": "bin/Desk.exe" } }] }"""
        );

        Assert.Equal("windows", config.Target.Platform);
        Assert.Equal("windows", config.Target.Name);
        Assert.Equal("Desk", config.Target.App.BundleId);
        Assert.Equal("bin/Desk.exe", config.Target.App.AppPath);
        Assert.Null(config.Target.App.Url);
    }

    /// <summary>.NET-only: upstream's config holds an engine handle, <c>desktop()</c>; the port's names the <c>macos</c> platform.</summary>
    [Fact]
    public void A_macos_target_names_its_app_by_bundle_id_or_app_bundle_and_takes_launch_arguments()
    {
        var config = Parse(
            """{ "targets": [{ "platform": "macos", "app": { "bundleId": "com.example.app", "appPath": "build/Example.app", "launchArguments": { "AppleLocale": "fr_FR" } } }] }"""
        );

        Assert.Equal("macos", config.Target.Platform);
        Assert.Equal("macos", config.Target.Name);
        Assert.Equal("com.example.app", config.Target.App.BundleId);
        Assert.Equal("build/Example.app", config.Target.App.AppPath);
        Assert.NotNull(config.Target.App.LaunchArgumentValues);
        Assert.Null(config.Target.App.Url);
    }

    [Fact]
    public void Secrets_read_the_override_variable_first()
    {
        var config = Parse(
            """{ "secrets": { "stripe-key": "from-config", "token": null } }""",
            Env(("E2E_SECRET_STRIPE_KEY", "from-environment"), ("E2E_SECRET_TOKEN", "token-value"))
        );

        Assert.Equal("E2E_SECRET_STRIPE_KEY", E2E.Secrets.EnvironmentVariable("stripe-key"));
        Assert.Equal("E2E_SECRET_A_B_C", E2E.Secrets.EnvironmentVariable("a.b c"));
        Assert.Equal(["stripe-key", "token"], config.Secrets.Names.Order(StringComparer.Ordinal).ToArray());
        var error = Assert.Throws<TestException>(() => config.Secrets.Get("missing").Referent());
        Assert.Equal("SECRET_UNAVAILABLE", error.Code);
    }

    [Fact]
    public void Find_walks_up_from_each_start_directory()
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-config", Guid.NewGuid().ToString("n"));
        var nested = Path.Combine(root, "bin", "Debug", "net10.0");
        Directory.CreateDirectory(nested);
        try
        {
            Assert.Null(E2EConfig.Find(nested));
            var path = Path.Combine(root, E2EConfig.FileName);
            File.WriteAllText(
                path,
                """{ "targets": [{ "app": { "url": "https://app.test" } }], "cache": { "dir": "cache" } }"""
            );

            Assert.Equal(path, E2EConfig.Find(Path.Combine(root, "missing-first"), nested));
            var config = E2EConfig.Load(path, Env());
            Assert.Equal(path, config.ConfigPath);
            Assert.Equal(root, config.ProjectRoot);
            Assert.Equal("https://app.test/", config.Target.App.Url);
            Assert.Equal(Path.Combine(root, "cache"), config.Cache.Directory);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Read_only_mode_replays_without_writing()
    {
        var directory = TempCache();
        var calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadOnly, strict: false, "Upgrade to Pro", () =>
                calls++
            )
        )
        {
            await UpgradeAsync(session);
            session.Complete();
        }

        Assert.True(calls > 0);
        Assert.False(Directory.Exists(directory));

        await using (
            var session = await StartAsync(directory, CacheMode.ReadWrite, strict: false, "Upgrade to Pro", () => { })
        )
        {
            await UpgradeAsync(session);
            session.Complete();
        }

        var recorded = Directory.GetFiles(directory).Length;
        calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadOnly, strict: false, "Upgrade to Pro", () =>
                calls++
            )
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
            Assert.Equal(1, session.Replayed);
            session.Complete(new TestException("TEST_FAILED", "a read-only failure deletes nothing"));
        }

        Assert.Equal(0, calls);
        Assert.Equal(recorded, Directory.GetFiles(directory).Length);
    }

    [Fact]
    public async Task Strict_mode_fails_a_stale_recording()
    {
        var directory = TempCache();
        // A strict run never writes, so the recording comes from a lenient one.
        await using (
            var session = await StartAsync(directory, CacheMode.ReadWrite, strict: false, "Upgrade to Pro", () => { })
        )
        {
            await UpgradeAsync(session);
            session.Complete();
        }

        var calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadWrite, strict: true, "Upgrade now", () => calls++)
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync("upgrade the workspace to the Pro plan")
            );
            Assert.Equal("REPLAY_STALE", error.Code);
            session.Complete(error);
        }

        Assert.Equal(0, calls);
        Assert.NotEmpty(Directory.GetFiles(directory));
    }

    [Theory]
    [InlineData("tester.army", "https://tester.army/")]
    [InlineData("localhost:3000/app", "http://localhost:3000/app")]
    public void Normalizes_the_app_URL(string url, string expected)
    {
        Assert.Equal(
            expected,
            Parse(
                """{ "targets": [{ "app": { "url": "%URL%" } }] }""".Replace("%URL%", url, StringComparison.Ordinal)
            ).Target.App.Url
        );
    }

    [Theory]
    [InlineData("http://example.test", "plain HTTP is allowed only for loopback hosts")]
    [InlineData("https://user:pw@example.test", "app URL must not contain userinfo")]
    [InlineData("ftp://example.test", "app URL must be http(s), or a file: URL of a file on this machine")]
    public void Rejects_an_invalid_app_URL(string url, string message)
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            Parse("""{ "targets": [{ "app": { "url": "%URL%" } }] }""".Replace("%URL%", url, StringComparison.Ordinal))
        );
        Assert.Equal("INVALID_APP_URL", error.Code);
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public async Task Rejects_a_base_URL_override_that_the_config_would_reject()
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                        new E2E.Tests.EngineContract.RunnerEngineContractTests.HangingEngine()
                    ),
                    TestTitle = "base url",
                    BaseUrl = "http://example.test",
                }
            )
        );
        Assert.Equal("INVALID_APP_URL", error.Code);
    }

    [Fact]
    public void Resolves_testAssembly_from_the_config_directory()
    {
        Assert.Equal(
            Path.GetFullPath("bin/Tests.dll", Root),
            Parse("""{ "testAssembly": "bin/Tests.dll" }""").TestAssembly
        );
        Assert.Null(Parse("{}").TestAssembly);
    }

    [Fact]
    public void Rejects_an_empty_testAssembly()
    {
        var error = Assert.Throws<ConfigurationException>(() => Parse("""{ "testAssembly": "" }"""));

        Assert.Contains("testAssembly must be a non-empty string", error.Message, StringComparison.Ordinal);
    }

    private static E2EConfig Parse(string json, Func<string, string?>? environment = null)
    {
        return E2EConfig.Parse(json, Root, environment ?? Env());
    }

    private static Func<string, string?> Env(params (string Name, string Value)[] values)
    {
        var map = values.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);
        return name => map.GetValueOrDefault(name);
    }

    internal static async Task UpgradeAsync(E2ESession session)
    {
        await session.Screen.NavigateAsync("/settings/billing");
        await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
    }

    internal static Task<E2ESession> StartAsync(
        string directory,
        CacheMode mode,
        bool strict,
        string button,
        Action onAct,
        string title = "billing > upgrades",
        string? context = null,
        int attempt = 1,
        string? targetName = null
    )
    {
        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(BillingWorld.Create(button)),
                Model = new ScriptedModel(request =>
                {
                    var text = string.Join('\n', request.Messages.Select(message => message.Content));
                    if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
                    {
                        return text.Contains("Prorated", StringComparison.Ordinal)
                            ? ModelResponses.Done("passed", "The invoice is prorated.")
                            : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
                    }

                    onAct();
                    return text.Contains("Tapped", StringComparison.Ordinal)
                        ? request.System.Contains("Return verify", StringComparison.Ordinal)
                            ? ModelResponses.Call(
                                VerdictTool.Name,
                                new
                                {
                                    status = "passed",
                                    summary = "Upgraded to Pro.",
                                    verify = new[]
                                    {
                                        new
                                        {
                                            role = "status",
                                            name = "Pro",
                                            check = "visible",
                                        },
                                    },
                                }
                            )
                            : ModelResponses.Done("passed", "Upgraded to Pro.")
                        : ModelResponses.Tap("button", button);
                }),
                BaseUrl = "https://billing.test",
                Cache = new FileStepCache(directory),
                CacheMode = mode,
                CacheStrict = strict,
                Attempt = attempt,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                TestTitle = title,
                AgentContext = context,
                TargetName = targetName,
            }
        );
    }

    internal static string TempCache() =>
        Path.Combine(Path.GetTempPath(), "e2e-config-cache", Guid.NewGuid().ToString("n"));
}
