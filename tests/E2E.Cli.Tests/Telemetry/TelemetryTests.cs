// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using E2E.Cli.Tests.Helpers;
using E2E.Tests;
using static E2E.Cli.Tests.Helpers.TelemetryHarness;
using Store = global::E2E.Cli.TelemetryStore;
using TelemetryClient = global::E2E.Cli.Telemetry;

namespace E2E.Cli.Tests.Telemetry;

/// <summary><c>describe('Telemetry')</c> of upstream <c>tests/unit/telemetry.test.ts</c>.</summary>
public sealed class TelemetryTests : IDisposable
{
    private static readonly RunContext Run = new("run", []);

    private readonly TelemetryHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    private static string StoreFile(string configDir) => Store.PreferencesPath(configDir);

    private static JsonObject Properties(SentBatch call, int index = 0) => call.Batch[index]["properties"]!.AsObject();

    private static string[] EventNames(SentBatch call) => [.. call.Batch.Select(item => (string)item["event"]!)];

    [Fact]
    public async Task Is_off_in_a_source_checkout_of_the_repository_no_notice_no_events_and_the_reason_names_it()
    {
        var created = _harness.Create(checkout: true);
        Assert.False(created.Telemetry.Enabled);
        Assert.Equal(TelemetryDisabledBy.Checkout, created.Telemetry.DisabledBy);
        created.Telemetry.Notice();
        created.Telemetry.Session("run");
        created.Telemetry.EndSession(0);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Output);
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public async Task Is_on_by_default_prints_the_notice_once_and_sends_one_batch_with_identity_and_environment()
    {
        var cwd = _harness.TempDir();
        GitRepo.InitRepo(cwd);
        var created = _harness.Create(cwd: cwd);
        Assert.True(created.Telemetry.Enabled);
        Assert.Null(created.Telemetry.DisabledBy);

        created.Telemetry.Notice();
        created.Telemetry.Notice();
        var notice = Assert.Single(created.Output);
        Assert.Contains("e2e collects anonymous usage telemetry", notice);
        Assert.Contains("e2e telemetry disable", notice);
        Assert.Contains("E2E_TELEMETRY_DISABLED=1", notice);
        Assert.Contains("/telemetry", notice);
        Assert.True(Store.Open(created.ConfigDir)!.WasNotified(TelemetryClient.NoticeVersion));

        created.Telemetry.Session("run", ["--headed"]);
        await created.Telemetry.FlushAsync();

        var call = Assert.Single(created.Sent!.Calls);
        Assert.Equal(PostHog.Host + "/batch/", call.Url);
        Assert.Equal(PostHog.ProjectKey, call.ApiKey);
        var item = Assert.Single(call.Batch);
        Assert.Equal(Events.EventCliSession, (string)item["event"]!);
        Assert.True(DateTimeOffset.TryParse((string)item["timestamp"]!, CultureInfo.InvariantCulture, out _));
        var properties = Properties(call);
        Assert.Equal("run", (string)properties["command"]!);
        Assert.Equal(["--headed"], properties["flags"]!.AsArray().Select(flag => (string)flag!));
        Assert.Equal(Store.Open(created.ConfigDir)!.AnonymousId, (string)properties["distinct_id"]!);
        Assert.Equal(created.Telemetry.SessionId, (string)properties["session_id"]!);
        Assert.Matches(@"\A[a-f0-9]{64}\z", (string)properties["project_id"]!);
        Assert.Equal("e2e", (string)properties["$lib"]!);
        Assert.Equal("1.2.3", (string)properties["$lib_version"]!);
        Assert.Equal("1.2.3", (string)properties["e2e_version"]!);
        Assert.False((bool)properties["$process_person_profile"]!);
        Assert.True((bool)properties["$geoip_disable"]!);
        Assert.False((bool)properties["ci"]!);
        Assert.Null(properties["ci_name"]);
        Assert.Null(properties["fleet"]);
        Assert.Null(properties["coding_agent"]);
        Assert.Equal(
            OperatingSystem.IsWindows() ? "win32"
                : OperatingSystem.IsMacOS() ? "darwin"
                : "linux",
            (string)properties["os"]!
        );
        Assert.Equal(RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(), (string)properties["arch"]!);

        // The port reports its own runtime where upstream reports node_version, runtime, and runtime_version.
        Assert.Equal("dotnet", (string)properties["runtime"]!);
        Assert.Equal(Environment.Version.ToString(), (string)properties["runtime_version"]!);
        Assert.Null(properties["sandbox"]);
        Assert.True((bool)properties["first_run"]!);
        Assert.Equal(0, (int)properties["days_since_first_run"]!);
        Assert.IsType<int>((int)properties["cpu_count"]!);
        Assert.IsType<int>((int)properties["memory_gb"]!);
        Assert.False(string.IsNullOrEmpty((string)properties["package_manager"]!));
    }

    [Fact]
    public async Task Tells_a_returning_machine_from_a_first_run_and_counts_the_days_since()
    {
        var configDir = _harness.TempDir();
        var first = _harness.Create(configDir: configDir);
        first.Telemetry.Session("list", []);
        await first.Telemetry.FlushAsync();
        Assert.True((bool)Properties(first.Sent!.Calls[0])["first_run"]!);

        var file = StoreFile(configDir);
        var saved = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        saved["createdAt"] = DateTimeOffset.UtcNow.AddDays(-3.5).ToString("o", CultureInfo.InvariantCulture);
        File.WriteAllText(file, saved.ToJsonString());
        var later = _harness.Create(configDir: configDir);
        later.Telemetry.Session("list", []);
        await later.Telemetry.FlushAsync();
        var properties = Properties(later.Sent!.Calls[0]);
        Assert.False((bool)properties["first_run"]!);
        Assert.Equal(3, (int)properties["days_since_first_run"]!);
        Assert.Equal((string)saved["anonymousId"]!, (string)properties["distinct_id"]!);
    }

    [Fact]
    public async Task Batches_every_event_of_an_invocation_into_one_request_and_then_has_nothing_left()
    {
        var created = _harness.Create();
        created.Telemetry.Session("run", []);
        created.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        await created.Telemetry.FlushAsync();
        var call = Assert.Single(created.Sent!.Calls);
        Assert.Equal([Events.EventCliSession, Events.EventRunCompleted], EventNames(call));

        // The run event is stamped with the report's own finish time.
        Assert.Equal("2026-09-08T10:00:05.000Z", (string)call.Batch[1]["timestamp"]!);

        await created.Telemetry.FlushAsync();
        Assert.Single(created.Sent.Calls);
    }

    [Fact]
    public async Task Sends_what_a_long_lived_command_queued_before_it_ends_and_leaves_the_session_event_to_the_flush()
    {
        var created = _harness.Create();
        created.Telemetry.Session("mcp", []);
        created.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        var sending = created.Telemetry.SendQueuedAsync();
        created.Telemetry.EndSession(0);
        await created.Telemetry.FlushAsync();
        await sending;
        Assert.Equal(
            [
                [Events.EventRunCompleted],
                [Events.EventCliSession],
            ],
            created.Sent!.Calls.Select(EventNames).ToArray()
        );

        // Same invocation, same session id, so the two requests group.
        Assert.Equal(
            (string)Properties(created.Sent.Calls[0])["session_id"]!,
            (string)Properties(created.Sent.Calls[1])["session_id"]!
        );
    }

    [Fact]
    public async Task Stops_sending_what_a_long_lived_command_queues_once_another_process_saved_an_opt_out()
    {
        var configDir = _harness.TempDir();
        var running = _harness.Create(configDir: configDir);
        running.Telemetry.Session("mcp", []);
        running.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        await running.Telemetry.SendQueuedAsync();
        _harness.Create(configDir: configDir).Telemetry.SetEnabled(false);
        running.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        await running.Telemetry.SendQueuedAsync();
        await running.Telemetry.FlushAsync();
        Assert.Single(running.Sent!.Calls);
    }

    [Fact]
    public async Task Sends_the_session_first_named_as_the_CLI_last_named_it()
    {
        var created = _harness.Create();
        created.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        created.Telemetry.Session("run");
        created.Telemetry.Session("run", ["--tag"]);
        await created.Telemetry.FlushAsync();
        var call = Assert.Single(created.Sent!.Calls);
        Assert.Equal([Events.EventCliSession, Events.EventRunCompleted], EventNames(call));
        Assert.Equal(["--tag"], Properties(call)["flags"]!.AsArray().Select(flag => (string)flag!));
        Assert.False(Properties(call).ContainsKey("exit_code"));
    }

    [Fact]
    public async Task Stamps_how_the_invocation_ended_on_the_session_event_alone()
    {
        var created = _harness.Create();
        created.Telemetry.Session("run");
        created.Telemetry.Record(Events.RunCompletedEvent(TelemetryReports.Sample(), Run));
        created.Telemetry.EndSession(0);
        await created.Telemetry.FlushAsync();
        var call = Assert.Single(created.Sent!.Calls);
        var session = Properties(call, 0);
        var run = Properties(call, 1);
        Assert.Equal(0, (int)session["exit_code"]!);
        Assert.Null(session["error_code"]);
        Assert.True((long)session["duration_ms"]! >= 0);

        // The run event keeps the report's exit code and never a session field.
        Assert.Equal(1, (int)run["exit_code"]!);
        Assert.False(run.ContainsKey("error_code"));
    }

    [Fact]
    public async Task Names_the_first_failure_as_the_one_that_ended_the_command_folded_like_every_code()
    {
        var created = _harness.Create();
        created.Telemetry.Session("run");
        created.Telemetry.FailSession("CONFIG_NOT_FOUND");
        created.Telemetry.FailSession("INVALID_CONFIG");
        created.Telemetry.EndSession(2);
        await created.Telemetry.FlushAsync();
        Assert.Equal("CONFIG_NOT_FOUND", (string)Properties(created.Sent!.Calls[0])["error_code"]!);

        var folded = _harness.Create();
        folded.Telemetry.Session("run");
        folded.Telemetry.FailSession("not-a-runner-code");
        folded.Telemetry.EndSession(1);
        await folded.Telemetry.FlushAsync();
        Assert.Equal("OTHER", (string)Properties(folded.Sent!.Calls[0])["error_code"]!);
    }

    [Fact]
    public async Task Sends_nothing_for_an_invocation_that_never_reached_a_command()
    {
        var created = _harness.Create();
        created.Telemetry.EndSession(2);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public async Task Sends_nothing_for_a_session_the_CLI_discarded()
    {
        var created = _harness.Create();
        created.Telemetry.Session("run");
        created.Telemetry.DiscardSession();
        created.Telemetry.EndSession(0);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public async Task Sends_no_project_id_outside_git()
    {
        var created = _harness.Create(cwd: _harness.TempDir());
        created.Telemetry.Session("list", []);
        await created.Telemetry.FlushAsync();
        Assert.Null(Properties(created.Sent!.Calls[0])["project_id"]);
    }

    [Theory]
    [InlineData("E2E_TELEMETRY_DISABLED", "1", "E2ETelemetryDisabled")]
    [InlineData("DO_NOT_TRACK", "true", "DoNotTrack")]
    public async Task Sends_nothing_and_prints_no_notice_when_a_variable_is_set(
        string variable,
        string value,
        string reason
    )
    {
        var created = _harness.Create(env: EnvOf((variable, value)));
        Assert.Equal(Enum.Parse<TelemetryDisabledBy>(reason), created.Telemetry.DisabledBy);
        Assert.False(created.Telemetry.Enabled);
        created.Telemetry.Notice();
        created.Telemetry.Session("run", []);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Output);
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public void Reads_a_variable_set_to_0_or_false_as_unset()
    {
        Assert.True(_harness.Create(env: EnvOf(("E2E_TELEMETRY_DISABLED", "0"))).Telemetry.Enabled);
        Assert.True(_harness.Create(env: EnvOf(("DO_NOT_TRACK", "false"))).Telemetry.Enabled);
        Assert.True(_harness.Create(env: EnvOf(("E2E_TELEMETRY_DISABLED", " "))).Telemetry.Enabled);
    }

    [Fact]
    public async Task Honors_a_saved_opt_out_across_instances_and_lets_the_user_opt_back_in()
    {
        var configDir = _harness.TempDir();
        var first = _harness.Create(configDir: configDir);
        Assert.Equal(StoreFile(configDir), first.Telemetry.SetEnabled(false));
        Assert.Equal(TelemetryDisabledBy.Preference, first.Telemetry.DisabledBy);

        var second = _harness.Create(configDir: configDir);
        Assert.Equal(TelemetryDisabledBy.Preference, second.Telemetry.DisabledBy);
        second.Telemetry.Notice();
        second.Telemetry.Session("run", []);
        await second.Telemetry.FlushAsync();
        Assert.Empty(second.Output);
        Assert.Empty(second.Sent!.Calls);

        Assert.Equal(StoreFile(configDir), second.Telemetry.SetEnabled(true));
        Assert.Null(second.Telemetry.DisabledBy);
    }

    [Fact]
    public async Task Drops_an_event_recorded_before_the_opt_out_landed()
    {
        var created = _harness.Create();
        created.Telemetry.Session("telemetry", []);
        created.Telemetry.SetEnabled(false);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public async Task Drops_the_batch_when_another_process_saved_an_opt_out_while_the_command_ran()
    {
        var configDir = _harness.TempDir();
        var running = _harness.Create(configDir: configDir);
        running.Telemetry.Session("run", []);
        var other = _harness.Create(configDir: configDir);
        Assert.Equal(StoreFile(configDir), other.Telemetry.SetEnabled(false));
        await running.Telemetry.FlushAsync();
        Assert.Empty(running.Sent!.Calls);
    }

    [Fact]
    public async Task Treats_an_unwritable_preferences_directory_as_off()
    {
        var created = _harness.Create(configDir: _harness.UnwritableDir());
        Assert.Equal(TelemetryDisabledBy.Store, created.Telemetry.DisabledBy);
        Assert.Null(created.Telemetry.SetEnabled(true));
        created.Telemetry.Notice();
        created.Telemetry.Session("run", []);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Output);
        Assert.Empty(created.Sent!.Calls);
    }

    [Fact]
    public async Task Attributes_CI_runs_to_the_vendor_writes_no_preferences_and_prints_no_notice()
    {
        var created = _harness.Create(env: EnvOf(("CI", "true"), ("GITHUB_ACTIONS", "true")));
        created.Telemetry.Notice();
        created.Telemetry.Session("run", ["--reporter"]);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Output);
        Assert.False(File.Exists(StoreFile(created.ConfigDir)));
        var properties = Properties(created.Sent!.Calls[0]);
        Assert.Equal("ci:github-actions", (string)properties["distinct_id"]!);
        Assert.True((bool)properties["ci"]!);
        Assert.Equal("github-actions", (string)properties["ci_name"]!);
        Assert.Null(properties["project_id"]);
    }

    [Fact]
    public async Task Attributes_a_coding_agent_shell_that_sets_CI_without_a_vendor_to_the_machine()
    {
        var created = _harness.Create(env: EnvOf(("CI", "1"), ("CLAUDECODE", "1")));
        created.Telemetry.Session("run", []);
        await created.Telemetry.FlushAsync();
        var saved = JsonNode.Parse(File.ReadAllText(StoreFile(created.ConfigDir)))!;
        var properties = Properties(created.Sent!.Calls[0]);
        Assert.Equal((string)saved["anonymousId"]!, (string)properties["distinct_id"]!);
        Assert.True((bool)properties["ci"]!);
        Assert.Equal("unknown", (string)properties["ci_name"]!);
        Assert.Equal("claude-code", (string)properties["coding_agent"]!);
    }

    [Fact]
    public async Task Attributes_a_fleet_to_its_name_writes_no_preferences_and_prints_no_notice()
    {
        var created = _harness.Create(env: EnvOf(("E2E_TELEMETRY_FLEET", "acme-cloud")));
        Assert.True(created.Telemetry.Enabled);
        created.Telemetry.Notice();
        created.Telemetry.Session("run", ["--reporter"]);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Output);
        Assert.False(File.Exists(StoreFile(created.ConfigDir)));
        var properties = Properties(created.Sent!.Calls[0]);
        Assert.Equal("fleet:acme-cloud", (string)properties["distinct_id"]!);
        Assert.Equal("acme-cloud", (string)properties["fleet"]!);
        Assert.False((bool)properties["ci"]!);
        Assert.Null(properties["first_run"]);
        Assert.Null(properties["days_since_first_run"]);
        Assert.Null(properties["project_id"]);
    }

    [Fact]
    public async Task A_fleet_name_wins_over_a_CI_vendor_and_folds_when_it_is_not_a_plain_token()
    {
        var created = _harness.Create(
            env: EnvOf(
                ("E2E_TELEMETRY_FLEET", "runner-7.internal.acme.example/eu"),
                ("CI", "1"),
                ("GITHUB_ACTIONS", "1")
            )
        );
        created.Telemetry.Session("run", []);
        await created.Telemetry.FlushAsync();
        var properties = Properties(created.Sent!.Calls[0]);
        Assert.Equal("fleet:other", (string)properties["distinct_id"]!);
        Assert.Equal("other", (string)properties["fleet"]!);
        Assert.Equal("github-actions", (string)properties["ci_name"]!);
    }

    [Fact]
    public void Reads_the_fleet_name_as_a_plain_token_and_a_blank_variable_as_unset()
    {
        Assert.Null(TelemetryEnvironment.FleetName(EnvOf(("E2E_TELEMETRY_FLEET", " "))));
        Assert.Equal(
            "Cloud_Sandbox.v2",
            TelemetryEnvironment.FleetName(EnvOf(("E2E_TELEMETRY_FLEET", "Cloud_Sandbox.v2")))
        );
        Assert.Equal("fleet:acme", TelemetryEnvironment.StatedIdentity(EnvOf(("E2E_TELEMETRY_FLEET", "acme"))));
        Assert.Equal("ci:unknown", TelemetryEnvironment.StatedIdentity(EnvOf(("CI", "1"))));
        Assert.Equal("ci:eas", TelemetryEnvironment.StatedIdentity(EnvOf(("CI", "true"), ("EAS_BUILD", "true"))));

        // A coding agent that sets CI on a laptop names no vendor: the machine stays the unit.
        Assert.Null(TelemetryEnvironment.StatedIdentity(EnvOf(("CI", "1"), ("CLAUDECODE", "1"))));
        Assert.Equal(
            "ci:github-actions",
            TelemetryEnvironment.StatedIdentity(EnvOf(("CI", "1"), ("CLAUDECODE", "1"), ("GITHUB_ACTIONS", "true")))
        );
        Assert.Equal(
            "ci:github-actions",
            TelemetryEnvironment.StatedIdentity(EnvOf(("CI", "true"), ("GITHUB_ACTIONS", "true")))
        );

        // A vendor marker without CI is a shell on a runner, not a run: the machine stays the unit.
        Assert.Null(TelemetryEnvironment.StatedIdentity(EnvOf(("GITHUB_ACTIONS", "true"))));
        Assert.Null(TelemetryEnvironment.StatedIdentity(EnvOf()));
    }

    [Fact]
    public async Task Still_honors_an_opt_out_inside_a_fleet()
    {
        var created = _harness.Create(env: EnvOf(("E2E_TELEMETRY_FLEET", "acme"), ("E2E_TELEMETRY_DISABLED", "1")));
        Assert.Equal(TelemetryDisabledBy.E2ETelemetryDisabled, created.Telemetry.DisabledBy);
        created.Telemetry.Session("run", []);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Sent!.Calls);
    }

    /// <summary>
    /// Partial: upstream's <c>names the sandbox the kernel announces and the runtime the CLI runs under</c>. The port has no Bun or Deno
    /// runtime to name, so only the sandbox half is checked.
    /// </summary>
    [Fact]
    public void Names_the_sandbox_the_kernel_announces()
    {
        var sandboxed = TelemetryEnvironment.Collect(
            EnvOf(),
            "1.2.3",
            ("6.18.36-cloudflare-firecracker-2026.6.17", "10.0.1")
        );
        Assert.Equal("firecracker", (string)sandboxed["sandbox"]!);
        Assert.Equal("dotnet", (string)sandboxed["runtime"]!);
        Assert.Equal("10.0.1", (string)sandboxed["runtime_version"]!);
        Assert.Null(TelemetryEnvironment.Collect(EnvOf(), "1.2.3", ("25.6.0", "10.0.1"))["sandbox"]);
    }

    [Fact]
    public async Task Prints_every_event_under_E2E_TELEMETRY_DEBUG_and_sends_nothing()
    {
        var created = _harness.Create(env: EnvOf(("E2E_TELEMETRY_DEBUG", "1")));
        Assert.True(created.Telemetry.Debug);
        created.Telemetry.Session("cache ls", []);
        await created.Telemetry.FlushAsync();
        Assert.Empty(created.Sent!.Calls);
        var line = Assert.Single(created.Output, text => text.StartsWith("[telemetry] ", StringComparison.Ordinal));
        var printed = JsonNode.Parse(line["[telemetry] ".Length..])!;
        Assert.Equal(Events.EventCliSession, (string)printed["event"]!);
        Assert.Equal("cache ls", (string)printed["properties"]!["command"]!);
    }

    [Fact]
    public async Task Gives_up_at_the_flush_deadline_and_swallows_transport_failures()
    {
        var slow = _harness.Create(handler: new HangingHandler());
        slow.Telemetry.Session("run", []);
        var started = DateTime.UtcNow;
        await slow.Telemetry.FlushAsync(TimeSpan.FromMilliseconds(50));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMilliseconds(1500));

        var throwing = _harness.Create(handler: new ThrowingHandler());
        throwing.Telemetry.Session("run", []);
        await throwing.Telemetry.FlushAsync();

        var rejected = new RecordingHandler(500);
        var refused = _harness.Create(handler: rejected);
        refused.Telemetry.Session("run", []);
        await refused.Telemetry.FlushAsync();
        Assert.Single(rejected.Calls);
    }

    [Fact]
    public async Task Holds_the_project_lookup_to_the_same_deadline_as_the_request()
    {
        var stuck = _harness.Create(projectId: _ => new TaskCompletionSource<string?>().Task);
        stuck.Telemetry.Session("run", []);
        var started = DateTime.UtcNow;
        await stuck.Telemetry.FlushAsync(TimeSpan.FromMilliseconds(50));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromMilliseconds(1500));

        // The lookup used the whole budget, so the request had none left: a lost batch, not a late command.
        Assert.Empty(stuck.Sent!.Calls);

        var prompt = _harness.Create(projectId: _ => Task.FromResult<string?>(new string('f', 64)));
        prompt.Telemetry.Session("run", []);
        await prompt.Telemetry.FlushAsync();
        Assert.Equal(new string('f', 64), (string)Properties(prompt.Sent!.Calls[0])["project_id"]!);
    }
}
