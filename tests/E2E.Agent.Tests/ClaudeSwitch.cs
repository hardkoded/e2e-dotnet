// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Acp;
using E2E.NUnit;

namespace E2E.Agent.Tests;

/// <summary>
/// The base of the tests that can run on Claude Code and its own login, with <c>E2E_TESTS_AGENT=claude</c>, instead of the model in
/// <c>e2e.config.json</c>. Claude Code then drives each step and answers each judgment, so the run does not check the built-in agent's
/// loop. Without the variable, nothing changes.
/// </summary>
public abstract class ClaudeSwitchTest : E2ETest
{
    private static readonly Lazy<IStepExecutor> Claude = new(() =>
        AcpExecutor.ClaudeCode(
            new AcpAgentOptions { Model = Environment.GetEnvironmentVariable("ACP_MODEL") ?? "sonnet" }
        )
    );

    protected static bool OnClaude =>
        Environment.GetEnvironmentVariable("E2E_TESTS_AGENT") switch
        {
            null or "" => false,
            "claude" => true,
            var other => throw new InvalidOperationException(
                $"E2E_TESTS_AGENT is \"{other}\"; the only value is \"claude\"."
            ),
        };

    protected override IStepExecutor? AgentExecutor => OnClaude ? Claude.Value : null;

    // No configured model, so the judgments go to the executor too and nothing needs a GitHub Copilot login.
    protected override IAgentModel? CreateModel() => OnClaude ? null : base.CreateModel();

    protected override IAgentModel? CreateJudge() => OnClaude ? null : base.CreateJudge();

    // The cache key names no model, so one mode would replay what the other recorded.
    protected override CacheMode CacheMode => OnClaude ? CacheMode.Off : base.CacheMode;

    // Claude Code takes longer for a step than the built-in agent.
    protected override TimeSpan StepTimeout => OnClaude ? TimeSpan.FromMinutes(3) : base.StepTimeout;
}
