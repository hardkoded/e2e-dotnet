// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cli.Tests.Helpers;
using static E2E.Cli.Tests.Helpers.TelemetryReports;

namespace E2E.Cli.Tests.TelemetryEvents;

/// <summary><c>describe('telemetry events')</c> of upstream <c>tests/unit/telemetry-events.test.ts</c>.</summary>
public sealed class TelemetryEventsTests
{
    /// <summary>A run whose config never loaded, without flags.</summary>
    private static readonly RunContext Run = new("run", []);

    private static JsonObject RunProperties(Reports.Report report, RunContext? context = null) =>
        Events.RunCompletedEvent(report, context ?? Run).Properties;

    private static Reports.StepEvent EngineEvent(string name) =>
        new()
        {
            Kind = Reports.StepEventKind.Engine,
            StartedAt = ReportAt,
            DurationMs = 5,
            Status = Reports.StepEventStatus.Passed,
            Name = name,
        };

    /// <summary>A document whose one result has the given attempts.</summary>
    private static Reports.Report ReportWithAttempts(params Reports.ReportAttempt[] attempts) =>
        Document(run => run with { Results = [Result() with { Attempts = attempts }] });

    private static Reports.ReportStep Agent(string api) => Step(Reports.StepKind.Agent, api);

    private static string Json(JsonNode? node) => node?.ToJsonString() ?? "null";

    [Fact]
    public void The_session_event_carries_the_command_and_the_flag_names_only_and_how_it_ended_once_known()
    {
        var plain = Events.CliSessionEvent("cache ls", ["--config"]);
        Assert.Equal(Events.EventCliSession, plain.Name);
        Assert.Equal("""{"command":"cache ls","flags":["--config"]}""", plain.Properties.ToJsonString());
        Assert.Equal(
            """{"command":"run","flags":[],"exit_code":2,"error_code":"CONFIG_NOT_FOUND","duration_ms":42}""",
            Events.CliSessionEvent("run", [], new SessionEnd(2, "CONFIG_NOT_FOUND", 41.6)).Properties.ToJsonString()
        );
        var clean = Events.CliSessionEvent("run", [], new SessionEnd(0, null, -5)).Properties;
        Assert.Null(clean["error_code"]);
        Assert.Equal(0, (long)clean["duration_ms"]!);
    }

    [Fact]
    public void The_init_event_carries_the_result_and_the_option_ids_chosen()
    {
        var created = Events.InitCompletedEvent(
            new InitRunOutcome(
                0,
                InitResult.Scaffolded,
                Yes: false,
                ExistingConfig: false,
                Engine: "playwright",
                Gateway: "openai-compatible",
                Skill: true,
                Mcp: false,
                Example: "with-vite",
                Install: true,
                Ci: "github-actions"
            )
        );
        Assert.Equal(Events.EventInitCompleted, created.Name);
        Assert.Equal(
            """{"result":"scaffolded","yes":false,"example":"with-vite","existing_config":false,"engine":"playwright","gateway":"openai-compatible","skill":true,"mcp":false,"ci":"github-actions","install":true}""",
            created.Properties.ToJsonString()
        );
    }

    [Fact]
    public void The_upgrade_event_carries_the_result_e2e_versions_and_sibling_names_inside_the_scope()
    {
        var outcome = new UpgradeOutcome
        {
            Result = UpgradeResult.Upgraded,
            Tag = "nightly",
            FromVersion = "0.21.2",
            ToVersion = "0.21.3-nightly-20261019081103",
            Manager = "pnpm",
            Siblings = ["@e2e-dev/web", "@e2e-dev/kernel"],
            Moved = 3,
            Linked = 1,
        };
        var created = Events.UpgradeCompletedEvent(outcome);
        Assert.Equal(Events.EventUpgradeCompleted, created.Name);
        Assert.Equal(
            """{"result":"upgraded","target":"nightly","from_version":"0.21.2","to_version":"0.21.3-nightly-20261019081103","prerelease":true,"manager":"pnpm","siblings":["kernel","web"],"packages_moved":3,"packages_linked":1}""",
            created.Properties.ToJsonString()
        );

        // A tag e2e does not publish, a version that is not one, and a name outside the scope fold.
        var folded = Events
            .UpgradeCompletedEvent(
                outcome with
                {
                    Result = UpgradeResult.UnknownTarget,
                    Tag = "my-team/secret",
                    FromVersion = "workspace:*",
                    ToVersion = null,
                    Siblings = ["@acme/web"],
                }
            )
            .Properties;
        Assert.Equal("other", (string)folded["target"]!);
        Assert.Null(folded["from_version"]);
        Assert.Null(folded["to_version"]);
        Assert.Null(folded["prerelease"]);
        Assert.Equal("""["other"]""", Json(folded["siblings"]));
        var version = Events.UpgradeCompletedEvent(outcome with { Tag = null, ToVersion = "0.21.2" }).Properties;
        Assert.Equal("version", (string)version["target"]!);
        Assert.False((bool)version["prerelease"]!);

        // A dist-tag spelled like the version sentinel is still a tag, and not one e2e publishes.
        Assert.Equal(
            "other",
            (string)Events.UpgradeCompletedEvent(outcome with { Tag = "version" }).Properties["target"]!
        );

        // Build metadata after `+` is not a prerelease, hyphens and all.
        Assert.False(
            (bool)Events.UpgradeCompletedEvent(outcome with { ToVersion = "0.22.0+ci-build" }).Properties["prerelease"]!
        );
    }

    [Fact]
    public void The_run_event_is_the_reports_numbers_with_project_vocabulary_folded()
    {
        var created = Events.RunCompletedEvent(Sample(), Run with { Flags = ["--headed", "--workers"] });
        Assert.Equal(Events.EventRunCompleted, created.Name);
        Assert.Equal("2026-09-08T10:00:05.000Z", created.At);

        // The port's sample has no serial group, so the screen step and the code-only test it adds upstream are not here.
        Assert.Equal(
            """{"command":"run","status":"failed","exit_code":1,"duration_ms":4500,"flags":["--headed","--workers"],"tests_discovered":3,"tests_selected":2,"tests_executed":2,"tests_passed":1,"tests_failed":1,"tests_interrupted":0,"tests_flaky":0,"tests_skipped":0,"tests_failed_as_expected":0,"filters_run":0,"filters_timed_out":0,"filters_failed":0,"filters_skipped":false,"filters_changed_files":0,"tests_left_out_by_filters":0,"attempts_total":1,"tests_retried":0,"targets":2,"platforms":["vision-pro","web"],"engines":["homegrown@9.9.9","playwright@0.6.1"],"steps_total":4,"steps_agent":2,"steps_locator":1,"steps_assertion":1,"steps_screen":0,"steps_app":0,"steps_session":0,"steps_resource":0,"steps_step":0,"steps_agent_act":2,"steps_agent_assert":0,"steps_agent_extract":0,"steps_agent_waitfor":0,"tests_with_agent_steps":1,"tests_with_act":1,"agent_steps_replayed":1,"agent_steps_partial":0,"agent_steps_missed":1,"agent_steps_uncached":0,"agent_miss_reasons":{"no-entry":1},"agent_handoff_reasons":{},"tests_code_only":0,"tests_replayed":0,"tests_assisted":1,"tests_live":0,"agent_steps_vision":1,"agent_actions":{},"model_gateway":"anthropic","model_provider":"anthropic","model_id":"claude-sonnet-4-5","model_calls":4,"model_calls_act":4,"model_calls_assert":0,"model_calls_extract":0,"model_calls_waitfor":0,"model_tokens":2850,"model_cached_tokens":null,"estimated_cost_usd":0.01,"cost_source":"provider","artifact_bytes":4096,"errors":1,"primary_error_code":"APP_UNREACHABLE","error_codes":["APP_UNREACHABLE","LOCATOR_NOT_FOUND","OTHER"],"error_kinds":[]}""",
            created.Properties.ToJsonString()
        );
    }

    [Fact]
    public void Names_the_first_error_recorded_as_the_one_that_decided_the_status_the_run_then_the_attempt_then_a_step()
    {
        var stepError = Error("LOCATOR_NOT_FOUND");
        var attempt = Attempt() with
        {
            Status = Reports.AttemptStatus.Failed,
            Steps = [Step() with { Status = Reports.StepStatus.Failed, Error = stepError }],
        };
        static string? Code(Reports.Report report) => (string?)RunProperties(report)["primary_error_code"];
        Assert.Equal("TEST_TIMEOUT", Code(ReportWithAttempts(attempt with { Error = Error("TEST_TIMEOUT") })));
        Assert.Equal("LOCATOR_NOT_FOUND", Code(ReportWithAttempts(attempt)));
        Assert.Equal(
            "CLEANUP_TIMEOUT",
            Code(ReportWithAttempts(Attempt() with { SecondaryErrors = [Error("CLEANUP_TIMEOUT")] }))
        );
        Assert.Null(Code(ReportWithAttempts(Attempt())));
        var runLevel = Document(run =>
            run with
            {
                Errors = [Error("APP_UNREACHABLE")],
                Results = [Result() with { Attempts = [attempt] }],
            }
        );
        Assert.Equal("APP_UNREACHABLE", Code(runLevel));
    }

    [Fact]
    public void Files_an_engine_provider_or_plain_failure_under_a_kind_read_off_its_message_never_the_message_itself()
    {
        var report = ReportWithAttempts(
            Attempt() with
            {
                Status = Reports.AttemptStatus.Failed,
                SecondaryErrors =
                [
                    Error(
                        "ENGINE_FAILURE",
                        "launch failed: xcrun simctl boot 7F3A: unable to boot device in current state"
                    ),
                    Error("ENGINE_FAILURE", "browser launch failed: Chromium revision at /home/acme is not found"),
                    Error("ENGINE_FAILURE", "observe failed: navigation timed out after 30000 ms"),
                    Error("MODEL_PROVIDER_FAILED", "model provider failed: 429 Too Many Requests"),
                    Error("MODEL_PROVIDER_FAILED", "model provider failed: 503 Service Unavailable"),
                    Error("MODEL_PROVIDER_FAILED", "model provider failed: Unauthorized; check the API key"),
                    Error(
                        "MODEL_PROVIDER_FAILED",
                        "model provider failed: fetch failed: connect ECONNREFUSED 127.0.0.1:11434"
                    ),
                    Error("ERROR", "Cannot read properties of undefined (reading acme)"),
                    Error("WORKER_CRASH", "worker process exited during this test"),
                    Error("ASSERTION_FAILED", "expected acme timed out"),
                ],
            }
        );
        var created = Events.RunCompletedEvent(report, Run);
        Assert.Equal(
            """["ENGINE_FAILURE:browser","ENGINE_FAILURE:device","ENGINE_FAILURE:timeout","ERROR:other","MODEL_PROVIDER_FAILED:auth","MODEL_PROVIDER_FAILED:network","MODEL_PROVIDER_FAILED:overloaded","MODEL_PROVIDER_FAILED:rate-limit"]""",
            Json(created.Properties["error_kinds"])
        );
        var payload = Json(created.Properties);
        foreach (var text in new[] { "xcrun", "7F3A", "/home", "Chromium", "11434", "reading", "30000" })
        {
            Assert.DoesNotContain(text, payload, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Partial: upstream's <c>counts the tests that ran an agent step, and those that acted, across attempts and serial members</c>. The port has
    /// no serial groups, so only the attempts half is checked.
    /// </summary>
    [Fact]
    public void Counts_the_tests_that_ran_an_agent_step_and_those_that_acted_across_attempts()
    {
        var act = Agent("agent.act");
        var judge = Agent("agent.assert");
        var report = Document(run =>
            run with
            {
                Results =
                [
                    Result() with
                    {
                        Attempts = [Attempt() with { Steps = [Step()] }],
                    },
                    Result() with
                    {
                        Id = "result-2",
                        Attempts = [Attempt() with { Steps = [act] }, Attempt() with { Index = 1, Steps = [judge] }],
                    },
                ],
            }
        );
        var properties = RunProperties(report);
        Assert.Equal(2, (int)properties["steps_agent"]!);
        Assert.Equal(1, (int)properties["steps_agent_act"]!);
        Assert.Equal(1, (int)properties["steps_agent_assert"]!);
        Assert.Equal(0, (int)properties["steps_agent_extract"]!);
        Assert.Equal(0, (int)properties["steps_agent_waitfor"]!);
        Assert.Equal(1, (int)properties["tests_with_agent_steps"]!);
        Assert.Equal(1, (int)properties["tests_with_act"]!);
    }

    /// <summary>
    /// Partial: upstream's <c>puts each test in one cache tier across its attempts, so the tiers add up to the tests executed</c>. The port has
    /// no serial groups, so the serial members, and the tests they add to each tier, are not checked.
    /// </summary>
    [Fact]
    public void Puts_each_test_in_one_cache_tier_across_its_attempts()
    {
        var replayed = Agent("agent.act") with
        {
            Cache = new Reports.StepCacheRecord
            {
                Mode = Reports.CacheMode.SelfFinalized,
                ReplayedActions = 2,
                TotalActions = 2,
            },
        };
        var handedOff = Agent("agent.act") with
        {
            Cache = new Reports.StepCacheRecord
            {
                Mode = Reports.CacheMode.AgentConcluded,
                Reason = Reports.CacheMissReason.TargetNotFound,
                ReplayedActions = 1,
                TotalActions = 3,
            },
        };
        var missed = Agent("agent.act") with
        {
            Cache = new Reports.StepCacheRecord
            {
                Mode = Reports.CacheMode.Missed,
                Reason = Reports.CacheMissReason.Retry,
            },
        };
        var uncached = Agent("agent.act");
        var judge = Agent("agent.assert");
        Reports.ReportResult Test(string id, params Reports.ReportStep[][] attempts) =>
            Result() with
            {
                Id = id,
                Attempts = [.. attempts.Select((steps, index) => Attempt() with { Index = index, Steps = steps })],
            };
        var report = Document(run =>
            run with
            {
                Results =
                [
                    Test("code", [Step()]),
                    Test("replayed", [replayed, replayed]),
                    Test("judged", [replayed, judge]),
                    Test("handed-off", [handedOff]),
                    Test("retried", [replayed], [missed]),
                    Test("live", [uncached, judge]),
                    Result() with
                    {
                        Id = "unselected",
                        Selected = false,
                        Status = Reports.ResultStatus.Skipped,
                        Attempts = [],
                    },
                ],
                Summary = new Reports.ReportSummary
                {
                    Discovered = 7,
                    Selected = 6,
                    Executed = 6,
                    Passed = 6,
                },
            }
        );
        var properties = RunProperties(report);
        var tiers = new[] { "tests_code_only", "tests_replayed", "tests_assisted", "tests_live" }.Select(key =>
            (int)properties[key]!
        );
        Assert.Equal((int)properties["tests_executed"]!, tiers.Sum());
        Assert.Equal(1, (int)properties["tests_code_only"]!);
        Assert.Equal(1, (int)properties["tests_replayed"]!);
        Assert.Equal(3, (int)properties["tests_assisted"]!);
        Assert.Equal(1, (int)properties["tests_live"]!);
        Assert.Equal(1, (int)properties["agent_steps_uncached"]!);
        Assert.Equal("""{"retry":1}""", Json(properties["agent_miss_reasons"]));
        Assert.Equal("""{"target-not-found":1}""", Json(properties["agent_handoff_reasons"]));
    }

    [Fact]
    public void Counts_the_model_calls_by_agent_api()
    {
        var model = Sample().Run.Results[0].Attempts[0].Steps[0].Model!;
        var report = ReportWithAttempts(
            Attempt() with
            {
                Steps =
                [
                    Agent("agent.act") with
                    {
                        Model = model with { Calls = 3 },
                    },
                    Agent("agent.assert") with
                    {
                        Model = model with { Calls = 2 },
                    },
                    Agent("agent.assert") with
                    {
                        Model = model with { Calls = 1 },
                    },
                ],
            }
        );
        var properties = RunProperties(report);
        Assert.Equal(6, (int)properties["model_calls"]!);
        Assert.Equal(3, (int)properties["model_calls_act"]!);
        Assert.Equal(3, (int)properties["model_calls_assert"]!);
        Assert.Equal(0, (int)properties["model_calls_extract"]!);
        Assert.Equal(0, (int)properties["model_calls_waitfor"]!);
    }

    [Fact]
    public void Counts_the_agents_actions_by_the_runners_names_a_projects_tools_together_and_nothing_on_other_steps()
    {
        var report = ReportWithAttempts(
            Attempt() with
            {
                Steps =
                [
                    Agent("agent.act") with
                    {
                        Events =
                        [
                            EngineEvent("tap"),
                            EngineEvent("typeText"),
                            EngineEvent("tap"),
                            EngineEvent("turn") with
                            {
                                Kind = Reports.StepEventKind.Model,
                            },
                        ],
                    },
                    Agent("agent.act") with
                    {
                        Events =
                        [
                            EngineEvent("tool:acme_lookup"),
                            EngineEvent("tool:acme_reset"),
                            EngineEvent("scroll"),
                            EngineEvent("screenshot"),
                        ],
                    },
                    Step() with
                    {
                        Events = [EngineEvent("tap")],
                    },
                ],
            }
        );
        var created = Events.RunCompletedEvent(report, Run);
        Assert.Equal(
            """{"other":1,"scroll":1,"tap":2,"tool":2,"typeText":1}""",
            Json(created.Properties["agent_actions"])
        );
        Assert.DoesNotContain("acme", Json(created.Properties), StringComparison.Ordinal);
    }

    [Fact]
    public void Counts_the_filters_a_run_applied_the_change_they_judged_and_the_tests_their_records_left_out_never_names_reasons_paths_or_commits()
    {
        var report = Document(run =>
            run with
            {
                Results =
                [
                    Result(),
                    Result() with
                    {
                        Id = "r2",
                        TestId = "tests/a.e2e.ts::pays",
                        Selected = false,
                        Status = Reports.ResultStatus.Skipped,
                        Attempts = [],
                        Skip = new Reports.SkipInfo
                        {
                            Cause = Reports.SkipCause.Filtered,
                            Reason = "acme diff misses it",
                            Filter = "acme-areas",
                        },
                    },
                ],
                Filters =
                [
                    new Reports.ReportFilter
                    {
                        Name = "acme-areas",
                        Candidates = 3,
                        Excluded = 2,
                        Note = "acme note",
                    },
                    new Reports.ReportFilter
                    {
                        Name = "acme-zones",
                        Candidates = 1,
                        Excluded = 1,
                    },
                    new Reports.ReportFilter
                    {
                        Name = "acme-jev",
                        Candidates = 1,
                        Note = "did not finish within 5m, so it leaves nothing out",
                        Outcome = Reports.FilterOutcome.TimedOut,
                    },
                    new Reports.ReportFilter
                    {
                        Name = "acme-owners",
                        Candidates = 1,
                        Note = "failed, so it leaves nothing out: acme CODEOWNERS not found",
                        Outcome = Reports.FilterOutcome.Failed,
                    },
                    new Reports.ReportFilter
                    {
                        Name = "acme-pages",
                        Candidates = 1,
                        Note = "returned an invalid result, so it leaves nothing out: unknown key \"acme\"",
                        Outcome = Reports.FilterOutcome.Failed,
                    },
                ],
                Changes = new Reports.ReportChanges { Base = "acacacacacacacacacacacacacacacacacacacac", Files = 12 },
            }
        );
        var created = Events.RunCompletedEvent(report, Run);
        Assert.Equal(5, (int)created.Properties["filters_run"]!);
        Assert.Equal(1, (int)created.Properties["filters_timed_out"]!);
        Assert.Equal(2, (int)created.Properties["filters_failed"]!);
        Assert.False((bool)created.Properties["filters_skipped"]!);
        Assert.Equal(12, (int)created.Properties["filters_changed_files"]!);
        Assert.Equal(3, (int)created.Properties["tests_left_out_by_filters"]!);
        Assert.DoesNotMatch("acme|acac|a\\.e2e\\.ts", Json(created.Properties));

        var skippedReport = report with
        {
            Run = report.Run with
            {
                Changes = new Reports.ReportChanges
                {
                    Base = "acacacacacacacacacacacacacacacacacacacac",
                    Files = 0,
                    Skipped = "acme no files changed",
                },
            },
        };
        var skipped = Events.RunCompletedEvent(skippedReport, Run);
        Assert.True((bool)skipped.Properties["filters_skipped"]!);
        Assert.Equal(0, (int)skipped.Properties["filters_changed_files"]!);
        Assert.DoesNotMatch("acme|acac", Json(skipped.Properties));

        var lastFailed = report with
        {
            Run = report.Run with { Changes = new Reports.ReportChanges { Skipped = "--last-failed" } },
        };
        var lastFailedProperties = RunProperties(lastFailed);
        Assert.True((bool)lastFailedProperties["filters_skipped"]!);
        Assert.Equal(0, (int)lastFailedProperties["filters_changed_files"]!);
    }

    [Fact]
    public void Counts_the_units_that_needed_more_than_one_attempt() =>
        Assert.Equal(
            1,
            (int)
                RunProperties(
                    ReportWithAttempts(
                        Attempt() with
                        {
                            Status = Reports.AttemptStatus.Failed,
                        },
                        Attempt() with
                        {
                            Index = 1,
                        }
                    )
                )["tests_retried"]!
        );

    [Fact]
    public void Says_whether_the_provider_priced_the_calls()
    {
        Assert.Null(RunProperties(ReportWithAttempts(Attempt()))["cost_source"]);
        var model = Sample().Run.Results[0].Attempts[0].Steps[0].Model! with { EstimatedCostUsd = null };
        var unpriced = ReportWithAttempts(Attempt() with { Steps = [Agent("agent.act") with { Model = model }] });
        Assert.Equal("none", (string)RunProperties(unpriced)["cost_source"]!);
    }

    [Fact]
    public void Reports_a_missing_duration_as_null_even_when_both_timestamps_are_present()
    {
        var report = Sample();
        report = report with { Run = report.Run with { DurationMs = null } };
        Assert.Null(RunProperties(report)["duration_ms"]);
    }

    [Fact]
    public void Folds_an_engine_name_or_platform_that_is_not_a_plain_token_into_other()
    {
        var report = Sample();
        var homegrown = report.Run.Targets[1] with
        {
            Platform = "Vision Pro (beta)",
            Engine = report.Run.Targets[1].Engine with { Name = "acme/engine" },
        };
        report = report with { Run = report.Run with { Targets = [report.Run.Targets[0], homegrown] } };
        var properties = RunProperties(report);
        Assert.Equal("""["other","web"]""", Json(properties["platforms"]));
        Assert.Equal("""["other","playwright@0.6.1"]""", Json(properties["engines"]));
    }

    [Fact]
    public void Reports_the_gateway_the_vendor_and_the_id_of_a_gateway_served_model()
    {
        var report = WithFirstModel(Sample(), model =>
            model with
            {
                Provider = "openrouter",
                Model = "openai/gpt-5.4-mini",
            }
        );
        var properties = RunProperties(report);
        Assert.Equal("openrouter", (string)properties["model_gateway"]!);
        Assert.Equal("openai", (string)properties["model_provider"]!);
        Assert.Equal("gpt-5.4-mini", (string)properties["model_id"]!);
    }

    [Fact]
    public void Folds_a_fine_tuned_or_routed_model_id_into_other()
    {
        var report = WithFirstModel(Sample(), model => model with { Model = "accounts/acme/models/custom" });
        Assert.Equal("other", (string)RunProperties(report)["model_id"]!);
    }

    [Fact]
    public void Copies_no_title_file_origin_or_message_out_of_the_report()
    {
        var payload = Json(Events.RunCompletedEvent(Sample(), Run with { Flags = ["--headed"] }).Properties);
        foreach (var secret in SampleReportSecrets)
        {
            Assert.DoesNotContain(secret, payload, StringComparison.Ordinal);
        }
    }

    // Partial: upstream's `it` also checks `config_workers` (the port's config has no workers) and `config_filters: 2` (filters live on a run
    // fixture, not in the config), so it does not keep upstream's name. See the follow-up issues named in the PR.
    [Fact]
    public void Reports_the_config_features_a_run_used_by_count_and_option_id_never_a_name_the_project_chose_except_workers_and_filters()
    {
        var config = E2EConfig.Parse(
            """
            {
              "targets": [
                { "name": "acme-web", "platform": "web", "app": { "url": "https://acme.example/", "command": { "executable": "node", "args": ["acme-server.mjs"] } } },
                { "name": "acme-staging", "platform": "web", "app": { "url": "https://staging.acme.example/", "environment": "staging" }, "video": "retain-on-failure" }
              ],
              "retries": 1,
              "credentials": { "acmeAdmin": { "username": "admin@acme.example", "password": "acme-pw-value" } },
              "secrets": { "acmeToken": "acme-token-value" },
              "cache": { "strict": false },
              "reporters": ["ctrf"]
            }
            """,
            "/tmp/acme",
            _ => null
        );
        var event_ = Events.RunCompletedEvent(Sample(), Run with { Config = config });
        var properties = event_.Properties;
        Assert.Equal(1, (int)properties["config_retries"]!);
        Assert.Equal(1, (int)properties["config_agents"]!);
        Assert.False((bool)properties["config_custom_executor"]!);
        Assert.False((bool)properties["config_separate_judge"]!);
        Assert.Equal(0, (int)properties["config_project_tools"]!);
        Assert.Equal(1, (int)properties["config_credentials"]!);
        Assert.Equal(1, (int)properties["config_secrets"]!);
        Assert.Equal("read-write", (string)properties["config_cache_mode"]!);
        Assert.Equal("file", (string)properties["config_cache_store"]!);
        Assert.False((bool)properties["config_cache_strict"]!);
        Assert.Equal("""["ctrf"]""", Json(properties["config_reporters"]));
        Assert.Equal(0, (int)properties["config_custom_reporters"]!);
        Assert.False((bool)properties["config_artifact_store"]!);
        Assert.Equal("""["retain-on-failure"]""", Json(properties["config_trace_modes"]));
        Assert.Equal("""["off","retain-on-failure"]""", Json(properties["config_video_modes"]));
        Assert.Equal(1, (int)properties["config_app_commands"]!);
        Assert.Equal("""["production","staging"]""", Json(properties["config_environments"]));
        Assert.DoesNotContain("config_workers", properties.Select(entry => entry.Key));
        var payload = Json(event_.Properties);
        foreach (var name in new[] { "acme", "admin@", "token-value", "pw-value" })
        {
            Assert.DoesNotContain(name, payload, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("config_retries", RunProperties(Sample()).Select(entry => entry.Key));
    }

    [Fact]
    public void Counts_a_judge_as_separate_only_when_it_is_another_model_not_another_instance_of_the_same_one()
    {
        static bool Separate(IAgentModel model, IAgentModel judge) =>
            (bool)
                Events
                    .RunCompletedEvent(
                        Sample(),
                        Run with
                        {
                            Config = E2EConfig
                                .Parse("""{ "targets": [{ "platform": "web" }] }""", "/tmp/acme", _ => null)
                                .WithModel(model, judge),
                        }
                    )
                    .Properties["config_separate_judge"]!;

        Assert.False(Separate(new NamedModel("openai/gpt-5"), new NamedModel("openai/gpt-5")));
        Assert.True(Separate(new NamedModel("openai/gpt-5-mini"), new NamedModel("openai/gpt-5")));
    }

    private sealed class NamedModel(string name) : IAgentModel
    {
        public string Name { get; } = name;

        public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void Counts_what_an_exploration_was_given_and_found_never_its_goal_charters_or_findings()
    {
        var explore = new ReportExplore(
            "Explore the acme checkout",
            new ExploreBudgets(8, TimeSpan.FromMilliseconds(600_000)),
            ReportExploreEnded.StepLimit,
            [
                new ReportExploreStep(
                    1,
                    "Acme cart",
                    "Add an acme item",
                    ReportExploreStepStatus.Passed,
                    ReportAt,
                    TimeSpan.FromMilliseconds(10)
                ),
                new ReportExploreStep(
                    2,
                    "Acme pay",
                    "Pay",
                    ReportExploreStepStatus.Exhausted,
                    ReportAt,
                    TimeSpan.FromMilliseconds(10),
                    ErrorCode: "AGENT_BUDGET"
                ),
            ],
            [
                new ReportExploreFinding(
                    "f1",
                    1,
                    2,
                    ReportExploreFindingKind.Issue,
                    5,
                    "Acme cart empties",
                    "kept",
                    "lost",
                    ["acme"],
                    ReportAt
                ),
                new ReportExploreFinding(
                    "f2",
                    2,
                    null,
                    ReportExploreFindingKind.Warning,
                    2,
                    "Acme label",
                    "a",
                    "b",
                    [],
                    ReportAt,
                    Path: "/acme/pay"
                ),
            ],
            "The acme checkout loses the cart"
        );
        var report = Sample();
        report = report with { Run = report.Run with { Explore = explore } };
        var created = Events.RunCompletedEvent(report, Run with { Command = "explore" });
        var properties = created.Properties;
        Assert.Equal("explore", (string)properties["command"]!);
        Assert.Equal("step-limit", (string)properties["explore_ended"]!);
        Assert.Equal(8, (int)properties["explore_max_steps"]!);
        Assert.Equal(600_000, (long)properties["explore_timeout_ms"]!);
        Assert.Equal(2, (int)properties["explore_steps"]!);
        Assert.Equal(1, (int)properties["explore_steps_passed"]!);
        Assert.Equal(0, (int)properties["explore_steps_failed"]!);
        Assert.Equal(0, (int)properties["explore_steps_blocked"]!);
        Assert.Equal(1, (int)properties["explore_steps_exhausted"]!);
        Assert.True((bool)properties["explore_assessed"]!);
        Assert.Equal(1, (int)properties["explore_issues"]!);
        Assert.Equal(1, (int)properties["explore_warnings"]!);
        Assert.Equal("""{"1":0,"2":1,"3":0,"4":0,"5":1}""", Json(properties["explore_findings_by_severity"]));
        Assert.DoesNotMatch("(?i)acme|Pay|kept|lost", Json(properties));
        Assert.False(RunProperties(Sample()).ContainsKey("explore_ended"));
    }

    private static Reports.Report WithFirstModel(
        Reports.Report report,
        Func<Reports.StepModelInfo, Reports.StepModelInfo> change
    )
    {
        var attempt = report.Run.Results[0].Attempts[0];
        var steps = attempt.Steps.ToList();
        steps[0] = steps[0] with { Model = change(steps[0].Model!) };
        var result = report.Run.Results[0] with { Attempts = [attempt with { Steps = steps }] };
        return report with { Run = report.Run with { Results = [result] } };
    }
}
