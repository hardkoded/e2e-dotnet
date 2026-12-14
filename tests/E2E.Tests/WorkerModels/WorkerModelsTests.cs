// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Models = E2E.WorkerModels;

namespace E2E.Tests.WorkerModels;

/// <summary>
/// The "WorkerModels" describe of <c>worker-models.test.ts</c>. The port's <see cref="IAgentModel"/> is already upstream's adapter, so
/// "shares one adapter" reads as "hands the same model instance back". Upstream resolves agents through <c>resolveConfig</c> and
/// <c>stubEngine</c>; the port resolves each entry with <see cref="ResolvedAgent.From"/>, which is the part of resolution the tests read.
/// </summary>
public sealed class WorkerModelsTests
{
    private static StubModel Model(string id) => new(id);

    private static Dictionary<string, ResolvedAgent> Agents(Dictionary<string, AgentOptions> raw) =>
        raw.ToDictionary(pair => pair.Key, pair => ResolvedAgent.From(pair.Key, pair.Value), StringComparer.Ordinal);

    [Fact]
    public void Shares_one_adapter_between_agents_that_hold_the_same_model_instance_and_builds_another_for_a_different_one()
    {
        var shared = Model("openai/gpt-5.6-luna-fast");
        var resolved = Agents(
            new()
            {
                ["default"] = new AgentOptions { Model = shared },
                ["buyer"] = new AgentOptions { Model = shared, Context = "a buyer" },
                ["thorough"] = new AgentOptions { Model = Model("anthropic/claude-opus-5") },
                // The same id constructed twice is two instances, and two transports as far as the runner can tell.
                ["twin"] = new AgentOptions { Model = Model("openai/gpt-5.6-luna-fast") },
            }
        );
        var models = new Models(_ => { });
        var adapter = models.Build(resolved["default"].Model, "default");
        Assert.Same(adapter, models.Build(resolved["buyer"].Model, "buyer"));
        Assert.NotSame(adapter, models.Build(resolved["thorough"].Model, "thorough"));
        Assert.NotSame(adapter, models.Build(resolved["twin"].Model, "twin"));
    }

    [Fact]
    public void Preflights_each_agent_once_exempts_a_custom_executor_without_a_model_and_reports_a_missing_model_to_the_run_once_then_rethrows_it()
    {
        var failures = new List<string>();
        var models = new Models(error => failures.Add(error.Code));
        var resolved = Agents(
            new()
            {
                ["default"] = new AgentOptions { Model = Model("openai/gpt-5.6-luna-fast") },
                ["brain"] = new AgentOptions { Executor = new BrainExecutor() },
                ["modelless"] = new AgentOptions { Context = "no model anywhere" },
            }
        );
        models.Preflight(resolved["default"], "default");
        models.Preflight(resolved["default"], "default");
        models.Preflight(resolved["brain"], "brain");
        Assert.Empty(failures);
        // The built-in agent without a model fails once to the run, and every later preflight rethrows the same failure.
        var missing = Assert.Throws<AgentException>(() => models.Preflight(resolved["modelless"], "modelless"));
        Assert.Equal(
            "the agent requires a model, and agents.modelless has none: set Model on it to an IAgentModel, or model and provider in e2e.config.json",
            missing.Message
        );
        Assert.Throws<AgentException>(() => models.Preflight(resolved["modelless"], "modelless"));
        Assert.Throws<AgentException>(() => models.Preflight(resolved["default"], "default"));
        Assert.Equal(["MODEL_UNAVAILABLE"], failures);
    }

    [Fact]
    public void Reports_a_model_the_provider_refused_once_and_every_later_preflight_rethrows_it()
    {
        var failures = new List<string>();
        var models = new Models(error => failures.Add(error.Message));
        var resolved = Agents(
            new() { ["default"] = new AgentOptions { Model = Model("github-copilot/claude-haiku-4.5") } }
        );
        models.Preflight(resolved["default"], "default");
        models.UnservedModel(
            new AgentException("MODEL_UNAVAILABLE", "GitHub Copilot does not serve claude-haiku-4.5 to this account")
        );
        // A second worker-local report changes nothing: the run already has the failure.
        models.UnservedModel(new AgentException("MODEL_UNAVAILABLE", "again"));
        Assert.Equal(["GitHub Copilot does not serve claude-haiku-4.5 to this account"], failures);
        var rethrown = Assert.Throws<AgentException>(() => models.Preflight(resolved["default"], "default"));
        Assert.Contains(
            "GitHub Copilot does not serve claude-haiku-4.5 to this account",
            rethrown.Message,
            StringComparison.Ordinal
        );
    }

    private sealed class StubModel(string name) : IAgentModel
    {
        public string Name => name;

        public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("not called");
    }

    private sealed class BrainExecutor : IStepExecutor
    {
        public string Name => "brain";

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("not called");
    }
}
