// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Engine;

/// <summary>
/// Upstream's <c>describe('engine targets in config')</c> (<c>engine.test.ts</c>). Not ported: upstream's <c>rejects a non-handle engine value</c>.
/// C# types a target's engine as <see cref="IEngineDefinition"/>, so a raw object does not compile and nothing is left to check at run time.
/// </summary>
public sealed class EngineTargetsInConfigTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-engine-config");

    // Upstream's former it, over the manifest; it goes when DefineEngine does (#3735).
    [Fact]
    public void Rejects_an_engine_without_a_platform_or_with_an_empty_one_naming_the_engine()
    {
        foreach (var platform in new string?[] { " ", null })
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                EngineManifest.DefineEngine(
                    new EngineSpec
                    {
                        AppIdentity = (_, _) => "test-app",
                        Name = "x",
                        Version = "1",
                        Platform = platform,
                    }
                )
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains(
                "engine \"x\": platform must be a non-empty string",
                error.Message,
                StringComparison.Ordinal
            );
        }
    }

    // Partial: upstream also refuses a start that is a string; a C# Start is a delegate, so that one does not compile.
    [Fact]
    public void Partial_Rejects_an_engine_with_a_blank_platform_no_app_identity_or_a_start_that_is_not_a_function_naming_the_engine()
    {
        static Action Resolving(Engine<object> engine) =>
            () => ResolvedConfig.Resolve(E2EConfig.Parse("{}", Root).WithTarget("x", engine));
        static ConfigurationException Refused(Engine<object> engine) =>
            Assert.Throws<ConfigurationException>(Resolving(engine));

        var blank = Refused(ToyEngine(" ") with { Name = "x" });
        Assert.Equal(
            ("INVALID_CONFIG", "target \"x\" engine \"x\": platform must be a non-empty string"),
            (blank.Code, blank.Message)
        );
        var missing = Refused(ToyEngine("toy") with { Name = "x", AppIdentity = null! });
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("target \"x\" engine \"x\": AppIdentity must be a function", missing.Message);
        foreach (var identity in new[] { "  ", null })
        {
            var error = Refused(ToyEngine("toy") with { Name = "x", AppIdentity = (_, _) => identity! });
            Assert.Equal(
                ("INVALID_CONFIG", "target \"x\" engine \"x\": AppIdentity() must return a non-empty string"),
                (error.Code, error.Message)
            );
        }
    }

    [Fact]
    public void Resolves_an_engine_target_on_any_platform_without_an_app()
    {
        var config = E2EConfig.Parse("{}", Root).WithTarget("ios-simulator", ToyEngine("ios"));
        var target = ResolvedConfig.Resolve(config).Targets.Single(item => item.Name == "ios-simulator");
        Assert.Equal("toy", target.Engine?.Name);
        Assert.Equal("ios", target.Platform);
        Assert.Null(target.App.Url);
        Assert.Equal("test-app", target.AppIdentity);
        Assert.Equal("test", target.Environment);
        Assert.Empty(config.Targets.Single(item => item.Name == "ios-simulator").Needs);
    }

    [Fact]
    public void Accepts_a_video_mode_on_a_target_whose_engine_records_none_the_runner_grades_it_later()
    {
        var config = E2EConfig.Parse("""{ "targets": [{ "name": "ios", "platform": "ios", "video": "on" }] }""", Root);
        Assert.Equal(
            new ResolvedRecording(RecordingMode.On, RecordingSource.Target),
            config.Targets.Single(item => item.Name == "ios").Video
        );
    }

    /// <summary>
    /// Partial: upstream reads the options through <c>resolveConfig</c> (<c>config.agent</c>). The port resolves an agent with
    /// <see cref="ResolvedAgent.From"/>, and the config file cannot hold an executor, so the test builds one in code.
    /// </summary>
    [Fact]
    public void Partial_Accepts_agent_options_alongside_an_executor()
    {
        var executor = new CustomBrain();
        var agent = ResolvedAgent.From(
            "default",
            new AgentOptions
            {
                Executor = executor,
                MaxModelCalls = 40,
                Context = "device hints",
            }
        );
        Assert.Same(executor, agent.Executor);
        Assert.Equal(40, agent.MaxModelCalls);
        Assert.Equal("device hints", agent.Context);
    }

    private static Engine<object> ToyEngine(string platform) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "toy",
            Version = "1.0.0",
            Platform = platform,
        };

    private sealed class CustomBrain : IStepExecutor
    {
        public string Name => "custom-brain";

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "ok"));
    }
}
