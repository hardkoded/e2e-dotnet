// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Mcp;

namespace E2E.Cli.Tests.TelemetryEvents;

/// <summary><c>describe('the MCP session event')</c> of upstream <c>tests/unit/telemetry-events.test.ts</c>.</summary>
public sealed class TheMcpSessionEventTests
{
    private static McpSessionSummary Summary(Func<McpSessionSummary, McpSessionSummary>? overrides = null)
    {
        var summary = new McpSessionSummary
        {
            Outcome = "closed",
            EndedBy = SessionEndedBy.Agent,
            Platform = "web",
            Engine = new SessionEngine("web", "0.11.1"),
            Headed = true,
            Attached = true,
            DurationMs = 1234.4,
            Concurrent = 1,
            ToolCalls = new Dictionary<string, int>
            {
                ["tap"] = 3,
                ["observe"] = 2,
                ["acme_reset"] = 1,
            },
            ProjectToolCalls = 2,
            FailedCalls = 2,
            ErrorCodes = new Dictionary<string, int> { ["LOCATOR_NOT_FOUND"] = 1, ["acme.failure"] = 1 },
        };
        return overrides is null ? summary : overrides(summary);
    }

    [Fact]
    public void Carries_the_client_the_target_how_it_ended_and_the_calls_by_the_runners_tool_names()
    {
        var created = Events.McpSessionEvent(Summary(), new McpClient("claude-code", "2.1.0"));
        Assert.Equal(Events.EventMcpSession, created.Name);
        Assert.Equal(
            """{"client":"claude-code","client_version":"2.1.0","outcome":"closed","ended_by":"agent","error_code":null,"platform":"web","engine":"web@0.11.1","headed":true,"attached":true,"duration_ms":1234,"sessions_open":1,"calls_total":8,"calls_failed":2,"calls":{"observe":2,"other":1,"tap":3,"tool":2},"error_codes":{"LOCATOR_NOT_FOUND":1,"OTHER":1}}""",
            created.Properties.ToJsonString()
        );
    }

    [Fact]
    public void Folds_a_client_named_like_a_path_or_a_sentence_and_reports_a_failed_open_by_its_code()
    {
        var created = Events.McpSessionEvent(
            Summary(summary =>
                summary with
                {
                    Outcome = "open-failed",
                    EndedBy = null,
                    OpenErrorCode = "APP_UNREACHABLE",
                    Platform = null,
                    Engine = null,
                    ToolCalls = new Dictionary<string, int>(),
                    ProjectToolCalls = 0,
                    FailedCalls = 0,
                    ErrorCodes = new Dictionary<string, int>(),
                }
            ),
            new McpClient("Acme Internal Agent (/home/acme)", "https://acme.example")
        );
        var properties = created.Properties;
        Assert.Equal("other", (string)properties["client"]!);
        Assert.Equal("other", (string)properties["client_version"]!);
        Assert.Equal("open-failed", (string)properties["outcome"]!);
        Assert.Null(properties["ended_by"]);
        Assert.Equal("APP_UNREACHABLE", (string)properties["error_code"]!);
        Assert.Null(properties["platform"]);
        Assert.Null(properties["engine"]);
        Assert.Equal(0, (int)properties["calls_total"]!);
        Assert.Equal("{}", properties["calls"]!.ToJsonString());
        Assert.DoesNotContain("acme", created.Properties.ToJsonString(), StringComparison.Ordinal);
        var anonymous = Events.McpSessionEvent(Summary(), null).Properties;
        Assert.Null(anonymous["client"]);
        Assert.Null(anonymous["client_version"]);
    }

    [Fact]
    public void Counts_the_sessions_own_tools_under_their_names()
    {
        var calls = new Dictionary<string, int>
        {
            ["locate"] = 2,
            ["run_code"] = 3,
            ["test_lines"] = 1,
            ["start_recording"] = 1,
            ["stop_recording"] = 1,
        };
        var created = Events.McpSessionEvent(
            Summary(summary => summary with { ToolCalls = calls, ProjectToolCalls = 0 }),
            null
        );
        Assert.Equal(
            """{"locate":2,"run_code":3,"start_recording":1,"stop_recording":1,"test_lines":1}""",
            created.Properties["calls"]!.ToJsonString()
        );
    }
}
