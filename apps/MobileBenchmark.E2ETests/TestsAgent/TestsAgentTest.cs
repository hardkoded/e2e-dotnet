// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.TestsAgent;

/// <summary>
/// The base of the agentic suite: upstream's <c>apps/mobile-benchmark/e2e.agent.config.ts</c> over the same app and account as the
/// deterministic suite (<see cref="BenchmarkTest"/>). Every <c>act</c> and <c>assert</c> calls the model, so the suite is real-model.
/// The config is upstream's, in .NET keys: the model is the one the other real-model suites pin, and the context and the step
/// ceiling are upstream's. The targets are those of <c>e2e.config.json</c>. The replay cache lives in the project's <c>.e2e/cache</c>.
/// </summary>
[Category("RealModel")]
public abstract class TestsAgentTest : BenchmarkTest
{
    private static readonly Lazy<E2EConfig> AgentConfig = new(
        () =>
        {
            var root = E2EConfig.Discover();
            var config = JsonNode
                .Parse(File.ReadAllText(Path.Combine(root.ProjectRoot, "e2e.config.json")))!
                .AsObject();
            config["timeout"] = 300000;
            config["agents"] = JsonNode.Parse(
                """
                {
                  "default": {
                    "model": "claude-sonnet-5.5",
                    "provider": "copilot",
                    "maxSteps": 80,
                    "judgmentTimeout": 90000,
                    "context": "This is the e2e mobile benchmark: a list of self-contained scenarios observed through the accessibility tree of an iOS simulator or an Android emulator. A step plays out inside the scenario screen it starts on; the back button in the top bar leaves it, so never press it unless the step says so. The system may interrupt with sheets or permission dialogs: handle them as the step demands and resume."
                  }
                }
                """
            );
            return E2EConfig.Parse(config.ToJsonString(), root.ProjectRoot);
        },
        LazyThreadSafetyMode.PublicationOnly
    );

    protected override E2EConfig Config => AgentConfig.Value;

    /// <summary>Every agent step includes model round trips on top of device time, so the test timeout (the config's <c>timeout</c>) bounds it, as upstream's act has no deadline of its own.</summary>
    protected override TimeSpan StepTimeout => Config.Timeout;
}
