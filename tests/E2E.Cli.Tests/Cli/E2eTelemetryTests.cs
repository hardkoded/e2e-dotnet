// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Tests.Helpers;
using TelemetryClient = global::E2E.Cli.Telemetry;

namespace E2E.Cli.Tests.Cli;

/// <summary>
/// <c>describe('e2e telemetry')</c> of upstream <c>tests/unit/cli.test.ts</c>. The port has no <c>e2e run</c>, <c>e2e list</c>, or
/// <c>e2e upgrade</c>, and no <c>--version</c>, so the its that use them run on the commands the port has, and each says so.
/// </summary>
[Collection(E2eTelemetryTests.Name)]
public sealed class E2eTelemetryTests : IDisposable
{
    /// <summary>
    /// .NET-only: the run events are the process's, so a test that reads the report path of the run's end event runs alone, after the tests that
    /// run explorations in parallel. Upstream's mocked runner returns the report itself.
    /// </summary>
    public const string Name = "E2eTelemetry";

    private readonly TelemetryHarness _harness = new();

    private readonly string _configHome;

    private readonly StringBuilder _stdout = new();

    private readonly StringBuilder _stderr = new();

    public E2eTelemetryTests() => _configHome = _harness.TempDir();

    public void Dispose() => _harness.Dispose();

    private string Stdout => _stdout.ToString();

    private string Stderr => _stderr.ToString();

    private string PreferencesFile => Path.Combine(_configHome, "e2e", "telemetry.json");

    /// <summary>The suite-wide opt-out is lifted; debug mode prints instead of sending.</summary>
    private TelemetryClient NewTelemetry(params (string Name, string Value)[] env) =>
        new(
            new TelemetryOptions
            {
                Version = "1.2.3",
                Env = TelemetryHarness.EnvOf([("E2E_TELEMETRY_DEBUG", "1"), ("XDG_CONFIG_HOME", _configHome), .. env]),
                Cwd = _harness.TempDir(),
                ConfigDir = Path.Combine(_configHome, "e2e"),
                Write = text => _stderr.Append(text),
                ProjectId = _ => Task.FromResult<string?>(null),
            }
        );

    private async Task<int> InvokeAsync(TelemetryClient telemetry, params string[] args)
    {
        using var stdout = new StringWriter(_stdout);
        using var stderr = new StringWriter(_stderr);
        return await Program.RunWithTelemetryAsync(
            args,
            stdout,
            stderr,
            TextReader.Null,
            interactive: false,
            CancellationToken.None,
            _harness.TempDir(),
            telemetry
        );
    }

    /// <summary>Every <c>[telemetry] {...}</c> line the debug mode printed to stderr.</summary>
    private List<JsonObject> PrintedEvents() =>
        [
            .. Stderr
                .Split('\n')
                .Where(line => line.StartsWith("[telemetry] ", StringComparison.Ordinal))
                .Select(line => JsonNode.Parse(line["[telemetry] ".Length..])!.AsObject()),
        ];

    private static JsonObject PropertiesOf(JsonObject printed) => printed["properties"]!.AsObject();

    [Fact]
    public async Task Disable_saves_the_choice_status_names_it_and_enable_restores_it()
    {
        var telemetry = NewTelemetry();
        Assert.Equal(0, await InvokeAsync(telemetry, "telemetry", "disable"));
        Assert.Contains(
            $"telemetry disabled; saved to {PreferencesFile}\n",
            Stdout.Replace("\r\n", "\n"),
            StringComparison.Ordinal
        );
        Assert.Contains("Status: disabled (switched off with e2e telemetry disable)", Stdout, StringComparison.Ordinal);
        Assert.Contains("No usage data is sent from this machine.", Stdout, StringComparison.Ordinal);
        Assert.False((bool)JsonNode.Parse(File.ReadAllText(PreferencesFile))!["enabled"]!);

        _stdout.Clear();
        Assert.Equal(0, await InvokeAsync(NewTelemetry(), "telemetry"));
        Assert.Contains("Status: disabled (switched off with e2e telemetry disable)", Stdout, StringComparison.Ordinal);

        _stdout.Clear();
        Assert.Equal(0, await InvokeAsync(NewTelemetry(), "telemetry", "enable"));
        Assert.Contains($"telemetry enabled; saved to {PreferencesFile}", Stdout, StringComparison.Ordinal);
        Assert.Contains("Status: enabled", Stdout, StringComparison.Ordinal);
        Assert.True((bool)JsonNode.Parse(File.ReadAllText(PreferencesFile))!["enabled"]!);
    }

    [Fact]
    public async Task An_environment_opt_out_wins_over_the_saved_choice()
    {
        var code = await InvokeAsync(NewTelemetry(("E2E_TELEMETRY_DISABLED", "1")), "telemetry", "enable");
        Assert.Contains("Status: disabled (E2E_TELEMETRY_DISABLED is set)", Stdout, StringComparison.Ordinal);
        Assert.Empty(PrintedEvents());
        Assert.Equal(0, code);
    }

    /// <summary>Partial: upstream runs <c>e2e list</c>, which the port does not have; this one runs <c>e2e guide</c>.</summary>
    [Fact]
    public async Task Prints_the_notice_once_before_the_first_command_and_a_session_event_per_command()
    {
        await InvokeAsync(NewTelemetry(), "guide");
        await InvokeAsync(NewTelemetry(), "guide", "--tag", "smoke");
        var notices = Stderr.Split("e2e collects anonymous usage telemetry").Length - 1;
        Assert.Equal(1, notices);
        Assert.Contains("e2e telemetry disable", Stderr, StringComparison.Ordinal);
        var events = PrintedEvents();
        Assert.Equal(["e2e_cli_session", "e2e_cli_session"], events.Select(item => (string)item["event"]!));
        Assert.Equal("guide", (string)PropertiesOf(events[0])["command"]!);
        Assert.Empty(PropertiesOf(events[0])["flags"]!.AsArray());
        Assert.Equal(["--tag"], PropertiesOf(events[1])["flags"]!.AsArray().Select(flag => (string)flag!));
        Assert.DoesNotContain("smoke", events[0].ToJsonString() + events[1].ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("e2e", (string)PropertiesOf(events[0])["$lib"]!);
        Assert.Matches(@"\A[a-f0-9]{32}\z", (string)PropertiesOf(events[0])["distinct_id"]!);
    }

    [Fact]
    public async Task Does_not_print_the_notice_before_e2e_telemetry_itself()
    {
        await InvokeAsync(NewTelemetry(), "telemetry");
        Assert.DoesNotContain("e2e collects anonymous usage telemetry", Stderr, StringComparison.Ordinal);
        Assert.Equal(["telemetry"], PrintedEvents().Select(item => (string)PropertiesOf(item)["command"]!));
    }

    [Fact]
    public async Task Does_not_print_the_notice_before_e2e_init_and_still_prints_it_before_the_next_command()
    {
        await InvokeAsync(NewTelemetry(), "init", _harness.TempDir(), "--yes", "--no-install");
        Assert.DoesNotContain("e2e collects anonymous usage telemetry", Stderr, StringComparison.Ordinal);
        Assert.Equal(
            ["init"],
            PrintedEvents()
                .Where(item => (string)item["event"]! == "e2e_cli_session")
                .Select(item => (string)PropertiesOf(item)["command"]!)
        );
        await InvokeAsync(NewTelemetry(), "guide");
        Assert.Contains("e2e collects anonymous usage telemetry", Stderr, StringComparison.Ordinal);
    }

    /// <summary>
    /// Partial: upstream runs <c>e2e run</c> with a mocked runner. The port runs <c>e2e explore</c> with an exploration that writes the sample
    /// report and ends the run, so the command reads the report path from the run's end event.
    /// </summary>
    [Fact]
    public async Task Records_the_run_event_from_the_report_the_exploration_wrote_with_the_flag_names_only()
    {
        var telemetry = NewTelemetry();
        var reportPath = Path.Combine(_harness.TempDir(), "report.json");
        File.WriteAllText(reportPath, JsonSerializer.Serialize(TelemetryReports.Sample(), ReportSerializer.Options));
        Task<ExploreOutcome> Explore(ExploreOptions options, CancellationToken cancellationToken)
        {
            RunEvents.Emit(
                new E2E.Reports.RunFinishedEvent
                {
                    Status = ReportRunStatus.Failed,
                    ExitCode = 1,
                    ReportPath = reportPath,
                }
            );
            return Task.FromResult(
                new ExploreOutcome(
                    RunStatus.Failed,
                    1,
                    null,
                    new ReportExplore(
                        "goal",
                        new ExploreBudgets(4, TimeSpan.FromMinutes(5)),
                        ReportExploreEnded.Finished,
                        [],
                        []
                    )
                )
            );
        }

        string[] args = ["--max-steps", "3", "--headed", "Explore secret"];
        telemetry.Session("explore", Program.UsedFlags(args));
        using var stdout = new StringWriter();
        using var stderr = new StringWriter(_stderr);
        var code = await ExploreCommand.RunAsync(
            args,
            stdout,
            stderr,
            false,
            Explore,
            CancellationToken.None,
            _harness.TempDir(),
            telemetry
        );
        telemetry.EndSession(code);
        await telemetry.FlushAsync();

        var events = PrintedEvents();
        Assert.Equal(["e2e_cli_session", "e2e_run_completed"], events.Select(item => (string)item["event"]!));
        var run = PropertiesOf(events[1]);
        Assert.Equal(["--max-steps", "--headed"], run["flags"]!.AsArray().Select(flag => (string)flag!));
        Assert.Equal("failed", (string)run["status"]!);
        Assert.Equal(2, (int)run["tests_executed"]!);
        Assert.Equal("""["homegrown@9.9.9","playwright@0.6.1"]""", run["engines"]!.ToJsonString());
        var payload = events[1].ToJsonString();
        foreach (var secret in TelemetryReports.SampleReportSecrets)
        {
            Assert.DoesNotContain(secret, payload, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("\"3\"", payload, StringComparison.Ordinal);
        Assert.Equal(1, code);
    }

    /// <summary>
    /// Partial: upstream runs <c>e2e list</c> and <c>e2e run</c> with a mocked runner. The port runs <c>e2e guide</c>, and an exploration that
    /// throws a config error.
    /// </summary>
    [Fact]
    public async Task Ends_the_session_event_with_the_exit_code_and_the_failure_code_when_the_command_threw()
    {
        await InvokeAsync(NewTelemetry(), "guide");
        var listed = PrintedEvents()[0];
        Assert.Equal(0, (int)PropertiesOf(listed)["exit_code"]!);
        Assert.Null(PropertiesOf(listed)["error_code"]);
        Assert.True(PropertiesOf(listed)["duration_ms"]!.GetValueKind() == JsonValueKind.Number);

        _stderr.Clear();
        var telemetry = NewTelemetry();
        Task<ExploreOutcome> Throws(ExploreOptions options, CancellationToken cancellationToken) =>
            throw new E2EException("CONFIG_NOT_FOUND", "no e2e.config.json in /secret/place");
        telemetry.Session("explore");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter(_stderr);
        var code = await ExploreCommand.RunAsync(
            [],
            stdout,
            stderr,
            false,
            Throws,
            CancellationToken.None,
            _harness.TempDir(),
            telemetry
        );
        telemetry.EndSession(code);
        await telemetry.FlushAsync();
        var failed = Assert.Single(PrintedEvents());
        Assert.Equal("e2e_cli_session", (string)failed["event"]!);
        Assert.Equal(code, (int)PropertiesOf(failed)["exit_code"]!);
        Assert.Equal("CONFIG_NOT_FOUND", (string)PropertiesOf(failed)["error_code"]!);
        Assert.DoesNotContain("secret", failed.ToJsonString(), StringComparison.Ordinal);
        Assert.NotEqual(0, code);
    }

    /// <summary>
    /// Partial: upstream rejects <c>run --workers many</c> with commander, and names the session without the flags, which commander had not
    /// parsed. The port rejects <c>explore --max-steps many</c> in its own parser, after the session names the flags given.
    /// </summary>
    [Fact]
    public async Task Names_a_usage_error_the_CLI_rejected_as_a_session_of_the_command_it_was_aimed_at()
    {
        var code = await InvokeAsync(NewTelemetry(), "explore", "--max-steps", "many");
        var events = PrintedEvents();
        var rejected = Assert.Single(events);
        Assert.Equal("explore", (string)PropertiesOf(rejected)["command"]!);
        Assert.Equal(["--max-steps"], PropertiesOf(rejected)["flags"]!.AsArray().Select(flag => (string)flag!));
        Assert.Equal(2, (int)PropertiesOf(rejected)["exit_code"]!);
        Assert.Equal("CLI_USAGE", (string)PropertiesOf(rejected)["error_code"]!);
        Assert.DoesNotContain("many", rejected.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(2, code);

        _stderr.Clear();
        await InvokeAsync(NewTelemetry(), "cache", "ls", "--nope");
        var nested = Assert.Single(PrintedEvents());
        Assert.Equal("cache ls", (string)PropertiesOf(nested)["command"]!);
        Assert.Equal("CLI_USAGE", (string)PropertiesOf(nested)["error_code"]!);
    }

    /// <summary>Partial: the port has no <c>--version</c>, and no per-command help for <c>login</c>, <c>logout</c>, and <c>models</c>, so <c>login --help</c> is not checked; <c>help &lt;command&gt;</c> prints the overview.</summary>
    [Fact]
    public async Task Records_no_session_for_help_help_command()
    {
        foreach (
            var args in new[] { new[] { "--help" }, ["explore", "--help"], ["cache", "ls", "-h"], ["help", "explore"] }
        )
        {
            Assert.Equal(0, await InvokeAsync(NewTelemetry(), args));
        }

        Assert.Empty(PrintedEvents());
    }

    [Fact]
    public async Task Records_the_init_flag_names_never_their_values_and_only_the_half_of_install_no_install_given()
    {
        await InvokeAsync(
            NewTelemetry(),
            "init",
            _harness.TempDir(),
            "--yes",
            "--gateway",
            "openai-compatible",
            "--endpoint",
            "https://llm.secret.example/v1",
            "--skills",
            ".claude/skills",
            "--no-install"
        );
        var session = PrintedEvents()[0];
        Assert.Equal(
            ["--yes", "--gateway", "--endpoint", "--skills", "--no-install"],
            PropertiesOf(session)["flags"]!.AsArray().Select(flag => (string)flag!)
        );
        var all = string.Concat(PrintedEvents().Select(item => item.ToJsonString()));
        Assert.DoesNotContain("secret", all, StringComparison.Ordinal);
        Assert.DoesNotContain(".claude", all, StringComparison.Ordinal);
    }

    /// <summary>Partial: upstream mocks <c>init</c> to return a cancelled outcome. The port runs it without a terminal or <c>--yes</c>, which ends as <c>not-interactive</c>.</summary>
    [Fact]
    public async Task Records_the_init_event_from_the_outcome_init_returns_without_a_terminal()
    {
        await InvokeAsync(NewTelemetry(), "init", Path.Combine(_harness.TempDir(), "secret-app"));
        var events = PrintedEvents();
        Assert.Equal(["e2e_cli_session", "e2e_init_completed"], events.Select(item => (string)item["event"]!));
        var init = PropertiesOf(events[1]);
        Assert.Equal("not-interactive", (string)init["result"]!);
        Assert.Null(init["gateway"]);
        Assert.False((bool)init["skill"]!);
        Assert.DoesNotContain(
            "secret-app",
            string.Concat(events.Select(item => item.ToJsonString())),
            StringComparison.Ordinal
        );
    }
}

[CollectionDefinition(E2eTelemetryTests.Name, DisableParallelization = true)]
public sealed class E2eTelemetryCollection;
