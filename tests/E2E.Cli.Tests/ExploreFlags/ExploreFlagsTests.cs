// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Tests.Helpers;
using E2E.Reports;

namespace E2E.Cli.Tests.ExploreFlags;

/// <summary>
/// .NET-only: the flags of <c>e2e explore</c>, its exit codes, and the accounts it reads from the environment. Upstream's
/// commander parses its flags and its tests cover <c>run</c>'s; the port parses its own, so these have no upstream <c>it</c>.
/// </summary>
[Collection(ExploreEnvironment.Name)]
public sealed class ExploreFlagsTests
{
    private static readonly ExploreBudgets Budgets = new(4, TimeSpan.FromMinutes(5));

    private static ExploreOutcome Passed() =>
        new(
            RunStatus.Passed,
            0,
            null,
            new ReportExplore("Explore the app and find bugs", Budgets, ReportExploreEnded.Finished, [], [])
        );

    private static FakeExplore Fake(ExploreOutcome? outcome = null) => new([], outcome ?? Passed());

    [Fact]
    public async Task Passes_every_flag_and_the_goal_to_the_exploration()
    {
        var fake = Fake();
        var (code, _, _) = await fake.InvokeAsync(
            "Explore checkout",
            "--config",
            "cfg/e2e.config.json",
            "--target=web",
            "--agent",
            "ux",
            "--max-steps",
            "4",
            "--timeout=240000",
            "--headed",
            "--output",
            "out"
        );

        Assert.Equal(0, code);
        var options = Assert.IsType<ExploreOptions>(fake.Options);
        Assert.Equal("Explore checkout", options.Goal);
        Assert.Equal("cfg/e2e.config.json", options.ConfigPath);
        Assert.Equal("web", options.Target);
        Assert.Equal("ux", options.Agent);
        Assert.Equal(4, options.MaxSteps);
        Assert.Equal(TimeSpan.FromMinutes(4), options.Timeout);
        Assert.True(options.Headed);
        Assert.Equal("out", options.Output);
    }

    [Fact]
    public async Task Leaves_everything_to_the_defaults_with_no_flags()
    {
        var fake = Fake();
        var (code, _, _) = await fake.InvokeAsync();

        Assert.Equal(0, code);
        var options = Assert.IsType<ExploreOptions>(fake.Options);
        Assert.Null(options.Goal);
        Assert.Null(options.MaxSteps);
        Assert.Null(options.Timeout);
        Assert.False(options.Headed);
    }

    [Theory]
    [InlineData(
        "--max-steps",
        "0",
        "option '--max-steps <n>' argument '0' is invalid. must be an integer from 1 through 100"
    )]
    [InlineData(
        "--max-steps",
        "101",
        "option '--max-steps <n>' argument '101' is invalid. must be an integer from 1 through 100"
    )]
    [InlineData(
        "--max-steps",
        "two",
        "option '--max-steps <n>' argument 'two' is invalid. must be an integer from 1 through 100"
    )]
    [InlineData(
        "--timeout",
        "179999",
        "option '--timeout <ms>' argument '179999' is invalid. must be an integer from 180000 through 7200000"
    )]
    [InlineData(
        "--timeout",
        "7200001",
        "option '--timeout <ms>' argument '7200001' is invalid. must be an integer from 180000 through 7200000"
    )]
    [InlineData("--target", null, "option '--target <id>' argument missing")]
    [InlineData("--headed=yes", null, "option '--headed' takes no argument")]
    [InlineData("--nope", null, "unknown option '--nope'")]
    public async Task Refuses_a_bad_flag_with_exit_code_2_and_never_explores(string flag, string? value, string message)
    {
        var fake = Fake();
        var (code, stdout, stderr) = await fake.InvokeAsync(value is null ? [flag] : [flag, value]);

        Assert.Equal(2, code);
        Assert.Null(fake.Options);
        Assert.Equal("", stdout);
        Assert.Equal("error: " + message + "\n", stderr);
    }

    [Fact]
    public async Task Refuses_a_second_goal()
    {
        var fake = Fake();
        var (code, _, stderr) = await fake.InvokeAsync("one", "two");

        Assert.Equal(2, code);
        Assert.Null(fake.Options);
        Assert.Contains(
            "too many arguments for 'explore'. Expected 1 argument but got 2.",
            stderr,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("--session")]
    [InlineData("--reporter")]
    public async Task Refuses_the_flags_the_port_has_no_feature_for(string flag)
    {
        var fake = Fake();
        var (code, _, stderr) = await fake.InvokeAsync(flag, "x");

        Assert.Equal(2, code);
        Assert.Null(fake.Options);
        Assert.Contains("option '" + flag + "' is not supported by the .NET port", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Passes_the_debug_and_ai_trace_switches_and_the_trace_and_video_modes_to_the_exploration()
    {
        var fake = Fake();
        var (code, _, stderr) = await fake.InvokeAsync(
            "--debug",
            "--ai-trace",
            "--trace=on-all-retries",
            "--video",
            "retain-on-failure"
        );

        Assert.Equal(0, code);
        Assert.Equal("", stderr);
        var options = Assert.IsType<ExploreOptions>(fake.Options);
        Assert.True(options.Debug);
        Assert.True(options.AiTrace);
        Assert.Equal(RecordingMode.OnAllRetries, options.Trace);
        Assert.Equal(RecordingMode.RetainOnFailure, options.Video);
    }

    [Fact]
    public async Task Reads_a_bare_trace_or_video_flag_as_on_and_leaves_them_unset_without_one()
    {
        var bare = Fake();
        await bare.InvokeAsync("--trace", "--video");
        Assert.Equal(RecordingMode.On, bare.Options!.Trace);
        Assert.Equal(RecordingMode.On, bare.Options.Video);

        var none = Fake();
        await none.InvokeAsync("Explore checkout");
        Assert.False(none.Options!.Debug);
        Assert.False(none.Options.AiTrace);
        Assert.Null(none.Options.Trace);
        Assert.Null(none.Options.Video);

        // Another option after the flag is not its value.
        var before = Fake();
        await before.InvokeAsync("--video", "--headed", "Explore checkout");
        Assert.Equal(RecordingMode.On, before.Options!.Video);
        Assert.True(before.Options.Headed);
        Assert.Equal("Explore checkout", before.Options.Goal);
    }

    [Theory]
    [InlineData("--trace", "Explore checkout", "write --trace=<mode>, or put test files before --trace")]
    [InlineData(
        "--video=sometimes",
        null,
        "expected a mode (off, on, retain-on-failure, on-first-retry, on-all-retries), got \"sometimes\""
    )]
    [InlineData(
        "--trace=all",
        null,
        "\"all\" is the old spelling of --trace on; the modes are off, on, retain-on-failure, on-first-retry, on-all-retries"
    )]
    [InlineData("--trace=retries", null, "\"retries\" is the old spelling of --trace on-all-retries")]
    public async Task Refuses_a_trace_or_video_value_that_is_not_a_mode_with_the_way_to_write_one(
        string flag,
        string? next,
        string message
    )
    {
        var fake = Fake();
        var (code, _, stderr) = await fake.InvokeAsync(next is null ? [flag] : [flag, next]);

        Assert.Equal(2, code);
        Assert.Null(fake.Options);
        Assert.Contains(message, stderr, StringComparison.Ordinal);
        Assert.StartsWith(
            "error: option '" + flag.Split('=')[0] + " [mode]' argument '",
            stderr,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("--debug=1")]
    [InlineData("--ai-trace=yes")]
    public async Task Refuses_a_value_given_to_a_switch(string flag)
    {
        var fake = Fake();
        var (code, _, stderr) = await fake.InvokeAsync(flag);

        Assert.Equal(2, code);
        Assert.Equal("error: option '" + flag.Split('=')[0] + "' takes no argument\n", stderr);
    }

    [Fact]
    public async Task Prints_the_usage_for_help_without_exploring()
    {
        var fake = Fake();
        var (code, stdout, _) = await fake.InvokeAsync("--max-steps", "4", "--help");

        Assert.Equal(0, code);
        Assert.Null(fake.Options);
        Assert.StartsWith("Usage: e2e explore [options] [goal]", stdout, StringComparison.Ordinal);
        Assert.Contains("exploration steps at most, 1 through 100 (default: 8)", stdout, StringComparison.Ordinal);
        Assert.Contains(
            "wall clock in milliseconds, 180000 through 7200000 (default: 600000)",
            stdout,
            StringComparison.Ordinal
        );
        Assert.Contains("--trace [mode]", stdout, StringComparison.Ordinal);
        Assert.Contains(
            "Modes: off, on, retain-on-failure, on-first-retry, on-all-retries (also E2E_VIDEO)",
            stdout,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "Not supported by the .NET port: --session, --reporter (it refuses these), and",
            stdout,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Exits_with_the_outcomes_code(int exitCode)
    {
        var outcome = new ExploreOutcome(
            RunStatus.Failed,
            exitCode,
            new TestException("TEST_FAILED", "no"),
            Passed().Explore
        );
        var (code, _, _) = await Fake(outcome).InvokeAsync();

        Assert.Equal(exitCode, code);
    }

    [Fact]
    public async Task Prints_an_error_thrown_before_the_run_with_its_code_and_the_exit_code_of_its_class()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var code = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            interactive: false,
            (_, _) => throw new ConfigurationException("INVALID_CONFIG", "unknown agent \"x\""),
            CancellationToken.None
        );

        Assert.Equal(2, code);
        Assert.Equal("error INVALID_CONFIG: unknown agent \"x\"", stderr.ToString().TrimEnd());
        Assert.Equal("", stdout.ToString());
    }

    [Fact]
    public async Task Closes_the_run_it_opened_when_the_exploration_fails_after_the_run_started()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var code = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            interactive: false,
            (_, _) =>
            {
                RunEvents.Emit(
                    new RunStartedEvent
                    {
                        RunId = "run-1",
                        ProjectId = "p",
                        ProjectRoot = "/p",
                        ArtifactsRoot = "/p/.e2e",
                        Runner = new global::E2E.Reports.ReportRunner { Version = "0.0.0" },
                        Environment = new global::E2E.Reports.MachineInfo("linux 6.0.0", "x64", ".NET 10.0.0"),
                        Targets = ["web"],
                    }
                );
                throw new EngineException("ENGINE_FAILURE", "the browser did not start");
            },
            CancellationToken.None
        );

        Assert.Equal(3, code);
        Assert.Equal("error ENGINE_FAILURE: the browser did not start", stderr.ToString().TrimEnd());
        Assert.Contains(" RUN ", stdout.ToString(), StringComparison.Ordinal);
        Assert.Contains("Duration", stdout.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exits_130_when_interrupted()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var code = await ExploreCommand.RunAsync(
            [],
            new StringWriter(),
            new StringWriter(),
            interactive: false,
            (_, token) => Task.FromCanceled<ExploreOutcome>(token),
            cancel.Token
        );

        Assert.Equal(130, code);
    }

    [Fact]
    public async Task Exits_130_when_interrupted_while_the_host_opens()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        var stderr = new StringWriter();
        var code = await ExploreCommand.RunAsync(
            [],
            new StringWriter(),
            stderr,
            interactive: false,
            (_, _) =>
                Task.FromException<ExploreOutcome>(
                    new EngineException(EngineErrorCodes.Cancelled, "opening a host was cancelled")
                ),
            cancel.Token
        );

        Assert.Equal(130, code);
        Assert.Equal("", stderr.ToString());
    }

    [Fact]
    public async Task Runs_the_configs_reporters_for_the_exploration()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-explore-1626-").FullName;
        try
        {
            File.WriteAllText(
                Path.Combine(dir, "e2e.config.json"),
                """{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }], "reporters": ["E2E.Cli.Tests.ExploreFlags.RecordingReporter"] }"""
            );
            RecordingReporter.Seen.Clear();
            var fake = new FakeExplore(
                [new ExploreProgress.Started("Explore the app and find bugs", Budgets)],
                Passed()
            );
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = await ExploreCommand.RunAsync(
                [],
                stdout,
                stderr,
                interactive: false,
                fake.RunAsync,
                CancellationToken.None,
                dir
            );

            Assert.Equal(0, code);
            Assert.Contains("RunStartedEvent", RecordingReporter.Seen);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Keeps_CONFIG_NOT_FOUND_without_a_terminal_and_with_config()
    {
        // The .git directory stops config discovery here, whatever the temp directory's parents hold.
        var dir = Directory.CreateTempSubdirectory("e2e-explore-881-").FullName;
        Directory.CreateDirectory(Path.Combine(dir, ".git"));
        try
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = await Program.RunAsync(
                ["explore"],
                stdout,
                stderr,
                TextReader.Null,
                interactive: false,
                CancellationToken.None,
                dir
            );

            Assert.Equal(2, code);
            Assert.Contains("CONFIG_NOT_FOUND", stderr.ToString(), StringComparison.Ordinal);
            Assert.Contains(
                "no e2e.config.json found in " + dir + " or its parent directories",
                stderr.ToString(),
                StringComparison.Ordinal
            );

            var missing = "missing.config.json";
            using var stderrWithConfig = new StringWriter();
            code = await Program.RunAsync(
                ["explore", "--config", missing],
                stdout,
                stderrWithConfig,
                TextReader.Null,
                interactive: true,
                CancellationToken.None,
                dir
            );

            Assert.Equal(2, code);
            Assert.Contains(
                "CONFIG_NOT_FOUND: config file not found: "
                    + Path.GetFullPath(missing, dir)
                    + " ("
                    + missing
                    + " resolved against the working directory "
                    + dir
                    + ")",
                stderrWithConfig.ToString(),
                StringComparison.Ordinal
            );
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Gives_the_agent_each_account_in_the_environment()
    {
        using var _ = Env("E2E_USER_EXPLORE_TEST_USERNAME", "alice@example.com");
        using var __ = Env("E2E_USER_EXPLORE_TEST_PASSWORD", "hunter2-secret-pw");
        var fake = Fake();

        await fake.InvokeAsync();

        var account = Assert.Contains("explore_test", fake.Options!.Credentials!);
        Assert.Equal("alice@example.com", account.Username);
    }

    [Fact]
    public async Task Bounds_a_very_long_field_before_it_reaches_the_terminal()
    {
        var title = new string('x', 100_000);
        var finding = new ReportExploreFinding(
            "f-1",
            0,
            null,
            ReportExploreFindingKind.Warning,
            1,
            title,
            "e",
            "a",
            [],
            DateTimeOffset.UnixEpoch
        );
        var fake = new FakeExplore(
            [new ExploreProgress.Started("Explore", Budgets), new ExploreProgress.FindingReported(finding)],
            new ExploreOutcome(RunStatus.Passed, 0, null, Passed().Explore)
        );

        var (_, stdout, _) = await fake.InvokeAsync();

        Assert.True(stdout.Split('\n').Max(line => line.Length) <= 8_192 + 40);
    }

    // .NET-only: the environment scan skips a name whose variables belong to a configured credential, which the config already carries.
    [Fact]
    public void Leaves_a_configured_credential_to_the_config_when_scanning_the_environment()
    {
        using var _ = Env("E2E_USER_EXPLORE_COVERED_USERNAME", "dana@example.com");
        using var __ = Env("E2E_USER_EXPLORE_COVERED_PASSWORD", "covered-secret-pw");
        using var ___ = Env("E2E_USER_EXPLORE_OTHER_USERNAME", "erin@example.com");
        using var ____ = Env("E2E_USER_EXPLORE_OTHER_PASSWORD", "other-secret-pw");

        string[] mine = ["explore_covered", "explore_other"];
        Assert.Equal(
            mine,
            ExploreCommand.ScanCredentials().Select(account => account.Name).Where(mine.Contains).ToArray()
        );
        Assert.Equal(
            ["explore_other"],
            ExploreCommand
                .ScanCredentials(["explore-covered"])
                .Select(account => account.Name)
                .Where(mine.Contains)
                .ToArray()
        );
    }

    // .NET-only: a config that does not load is the run's error, not an account problem the environment scan finds first.
    [Fact]
    public async Task Leaves_a_config_that_does_not_load_to_the_run_instead_of_scanning_the_environment()
    {
        using var _ = Env("E2E_USER_EXPLORE_BADCONFIG_USERNAME", "frank@example.com");
        var dir = Directory.CreateTempSubdirectory("e2e-explore-647-").FullName;
        try
        {
            File.WriteAllText(
                Path.Combine(dir, "e2e.config.json"),
                """{ "credentials": { "ada": "not-an-object" } }"""
            );
            var fake = Fake();

            await ExploreCommand.RunAsync(
                [],
                new StringWriter(),
                new StringWriter(),
                interactive: false,
                fake.RunAsync,
                CancellationToken.None,
                dir
            );

            Assert.NotNull(fake.Options);
            Assert.Empty(fake.Options.Credentials!);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Refuses_an_account_without_a_password_with_exit_code_2()
    {
        using var _ = Env("E2E_USER_EXPLORE_HALF_USERNAME", "bob@example.com");
        var fake = Fake();

        var (code, _, stderr) = await fake.InvokeAsync();

        Assert.Equal(2, code);
        Assert.Null(fake.Options);
        Assert.Contains(
            "error AUTH_CREDENTIAL_UNAVAILABLE: Credential 'explore_half' is not configured.",
            stderr,
            StringComparison.Ordinal
        );
    }

    private static EnvScope Env(string name, string value) => new(name, value);

    private sealed class EnvScope : IDisposable
    {
        private readonly string _name;

        public EnvScope(string name, string value)
        {
            _name = name;
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, null);
    }
}

/// <summary>A reporter a config names by type, to see which events reach the config's reporters.</summary>
public sealed class RecordingReporter : Reporter
{
    public static System.Collections.Concurrent.ConcurrentBag<string> Seen { get; } = [];

    public override string Name => "recording";

    public override void OnEvent(RunEvent runEvent) => Seen.Add(runEvent.Fact.GetType().Name);
}
