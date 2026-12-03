// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>Ports <c>describe('a key the agent repeats where its text is cut')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AKeyTheAgentRepeatsWhereItsTextIsCutTests : PresetsTestBase
{
    private async Task<string> FailureOfAsync(Dictionary<string, string> env)
    {
        var agent = Scripted(Project(), new[] { Pass }, env: env);
        return await StepFailureAsync(agent.Executor, "agent.jsonl");
    }

    private async Task<AgentException> NoVerdictAsync(object turn)
    {
        var agent = Scripted(Project(), new[] { new[] { turn } });
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        return await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));
    }

    [Fact]
    public async Task Redacts_a_key_longer_than_what_is_kept_of_a_line_written_to_stderr_in_two_pieces()
    {
        var key = $"eyJ-test-long-token-{string.Concat(Enumerable.Repeat("k7", 1500))}";
        Stub("VERCEL_OIDC_TOKEN", key);
        var half = key.Length / 2;

        var failure = await FailureOfAsync(
            new()
            {
                ["ACP_STARTUP_STDERR"] = $"an earlier line\nfatal: {key[..half]}",
                ["ACP_STARTUP_STDERR_REST"] = $"{key[half..]} rejected\n",
            }
        );

        Assert.Contains(
            "the agent exited (code 3): fatal: <secret:VERCEL_OIDC_TOKEN> rejected",
            failure,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("earlier line", failure, StringComparison.Ordinal);
        Assert.DoesNotContain("k7k7k7k7", failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_a_key_in_the_reply_of_a_turn_with_no_verdict_before_cutting_the_reply_short()
    {
        const string key = "sk-test-reply-4be19c07a6d2f358";
        Stub("OPENAI_API_KEY", key);
        // The key starts 10 characters before the cut at 300, so cutting first would keep its head.
        var reply = $"first line\n{new string('x', 290)}{key} and more\n  ";

        var error = await NoVerdictAsync(new { say = reply });

        Assert.Equal("STEP_NO_CONCLUSION", error.Code);
        Assert.Contains(
            $"The agent ended its turn (end_turn) without complete_step: {new string('x', 290)}<secret:OP",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("sk-test-re", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_a_key_in_what_the_agent_wrote_to_stderr_before_keeping_the_end_of_it_when_the_agent_exits()
    {
        const string key = "sk-test-stderr-7c3a05e9d1b64f82";
        Stub("OPENAI_API_KEY", key);
        // The key starts 10 characters before the last 2000 of the line, so keeping the end first would keep its tail.
        Assert.Equal(17, $"fatal: {key[..10]}".Length);

        var failure = await FailureOfAsync(
            new() { ["ACP_STARTUP_STDERR"] = $"fatal: {key}{new string('y', 2000 - (key.Length - 10))}\n" }
        );

        Assert.Contains("the agent exited (code 3): ", failure, StringComparison.Ordinal);
        Assert.Contains($"OPENAI_API_KEY>{new string('y', 50)}", failure, StringComparison.Ordinal);
        Assert.DoesNotContain(key[10..], failure, StringComparison.Ordinal);
        // Only the end of a long line is kept.
        Assert.DoesNotContain("fatal:", failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decodes_stderr_as_one_UTF_8_stream_when_a_character_spans_writes()
    {
        const string key = "synthetic-token-café-test-value";
        Stub("OPENAI_API_KEY", key);
        var bytes = Encoding.UTF8.GetBytes($"fatal: {key} rejected\n");
        var split = Array.IndexOf(bytes, (byte)0xC3) + 1;

        var failure = await FailureOfAsync(
            new()
            {
                ["ACP_STDERR_BYTES"] = "1",
                ["ACP_STARTUP_STDERR"] = Encoding.Latin1.GetString(bytes, 0, split),
                ["ACP_STARTUP_STDERR_REST"] = Encoding.Latin1.GetString(bytes, split, bytes.Length - split),
            }
        );

        Assert.Contains("fatal: <secret:OPENAI_API_KEY> rejected", failure, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-token-caf", failure, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_a_secret_that_spans_lines_before_taking_the_last_line_of_the_reply()
    {
        const string key = "sk-test-two-line-key\nsecond-line-of-the-key-9d3f";
        Secrecy.RegisterProviderKey("agent.two-line-key", key);

        var error = await NoVerdictAsync(new { say = $"the provider quoted {key}" });

        Assert.Contains(
            "The agent ended its turn (end_turn) without complete_step: the provider quoted <secret:agent.two-line-key>",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Says_only_that_the_turn_ended_when_the_agent_said_nothing()
    {
        var agent = Scripted(Project(), new[] { Array.Empty<object>() });
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        var error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("add a todo"));

        Assert.Contains(
            "The agent ended its turn (end_turn) without complete_step",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("complete_step:", error.Message, StringComparison.Ordinal);
    }
}
