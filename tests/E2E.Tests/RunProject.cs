// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>A throwaway project directory: where a run keeps its cache and results. Upstream's <c>FixtureProject</c> (<c>tests/helpers/run-project.ts</c>).</summary>
internal sealed class FixtureProject(string dir)
{
    public string Dir { get; } = dir;

    public void Cleanup()
    {
        if (Directory.Exists(Dir))
        {
            Directory.Delete(Dir, recursive: true);
        }
    }
}

/// <summary>What <see cref="RunProject.RunExistingAsync"/> runs. Upstream's <c>RunProjectOptions</c>, with the tests in memory (a test file's source is a closure) and the engine a config file cannot hold.</summary>
internal sealed record RunProjectOptions
{
    /// <summary>The fixture's tests: upstream's fixture test file, as bodies over the session.</summary>
    public required IReadOnlyList<InMemoryTest> Tests { get; init; }

    /// <summary>The engine every test runs on.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>The engine handle every test runs on, served as it is. Set this, <see cref="Engine"/> or <see cref="EngineDefinition"/>.</summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>The engine definitions of configured targets, by target name.</summary>
    public IReadOnlyDictionary<string, Engine<object>>? DeclaredEngines { get; init; }

    /// <summary>The v2 engine every test runs on, started and opened as it is. Set this, <see cref="Engine"/> or <see cref="EngineHandle"/>.</summary>
    public IEngineDefinition? EngineDefinition { get; init; }

    /// <summary>The engine each configured target runs on, by target name, for a config that declares several targets.</summary>
    public IReadOnlyDictionary<string, InMemoryTargetEngine>? TargetEngines { get; init; }

    /// <summary>The fixtures and isolation the engine declares (upstream's fake engine <c>fixtures</c> and <c>isolation</c> options).</summary>
    public InMemoryEngineFixtures? EngineFixtures { get; init; }

    /// <summary>Overrides of the fixture config, as the config's JSON.</summary>
    public string? Config { get; init; }

    /// <summary>The agents given in code, by name.</summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>Where artifacts go over the results directory: upstream's <c>config.artifacts.store</c>, which is code.</summary>
    public IArtifactStore? ArtifactStore { get; init; }

    /// <summary>The app's URL; the run resolves against it as the fixture app's.</summary>
    public string BaseUrl { get; init; } = "https://counter.test";

    /// <summary>Upstream's <c>runOptions.env</c>: the run environment, in place of the fixture's (<c>CI</c> unset).</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>Upstream's <c>runOptions.output</c>.</summary>
    public string? Output { get; init; }

    /// <summary>Upstream's <c>runOptions.noCache</c>.</summary>
    public bool NoCache { get; init; }

    /// <summary>Upstream's <c>runOptions.cacheDir</c>.</summary>
    public string? CacheDir { get; init; }

    /// <summary>Upstream's <c>runOptions.strictCache</c>.</summary>
    public bool StrictCache { get; init; }

    /// <summary>Upstream's <c>runOptions.maxFailures</c>.</summary>
    public int? MaxFailures { get; init; }

    /// <summary>Upstream's <c>runOptions.repeatEach</c>.</summary>
    public int? RepeatEach { get; init; }

    /// <summary>The <c>--action-timeout</c> flag, in milliseconds.</summary>
    public double? ActionTimeout { get; init; }

    /// <summary>The <c>--assertion-timeout</c> flag, in milliseconds.</summary>
    public double? AssertionTimeout { get; init; }

    /// <summary>The services given in code, by name (upstream's <c>config.services</c>).</summary>
    public IReadOnlyDictionary<string, Service>? Services { get; init; }

    /// <summary>The secrets computed at fill time, by name (upstream's <c>config.secrets</c> functions).</summary>
    public IReadOnlyDictionary<string, SecretProvider>? SecretProviders { get; init; }

    /// <summary>Upstream's <c>runOptions.interruptSignal</c>.</summary>
    public CancellationToken InterruptSignal { get; init; }

    /// <summary>Upstream's <c>runOptions.forceSignal</c>.</summary>
    public CancellationToken ForceSignal { get; init; }
}

/// <summary>Creates throwaway fixture projects and runs them through the runner. Upstream's <c>tests/helpers/run-project.ts</c>.</summary>
internal static class RunProject
{
    /// <summary>The virtual file the fixture's tests are registered in.</summary>
    public const string SuiteFile = "tests/act.e2e";

    public static FixtureProject CreateProject()
    {
        var dir = Path.Combine(Path.GetTempPath(), "e2e-run-project", Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
        return new FixtureProject(dir);
    }

    /// <summary>
    /// Runs an existing project directory. Repeated runs share on-disk state, which is what cache tests need: the second run must see what the
    /// first wrote. The run's environment is the fixture's (outside CI) unless <see cref="RunProjectOptions.Env"/> sets one.
    /// </summary>
    public static Task<RunOutcome> RunExistingAsync(
        FixtureProject project,
        RunProjectOptions options,
        CancellationToken cancellationToken = default
    )
    {
        var config = options.Config is { } extra ? extra : "{}";
        return Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Dir,
                RawConfig = ConfigWithTarget(config, options.BaseUrl),
                Tests = new InMemoryTests(SuiteFile, options.Tests),
                Env = options.Env ?? new Dictionary<string, string?> { ["CI"] = "" },
                Output = options.Output,
                NoCache = options.NoCache,
                CacheDir = options.CacheDir,
                StrictCache = options.StrictCache,
                MaxFailures = options.MaxFailures,
                RepeatEach = options.RepeatEach,
                ActionTimeout = options.ActionTimeout,
                AssertionTimeout = options.AssertionTimeout,
                Engine = options.Engine,
                EngineHandle = options.EngineHandle,
                DeclaredEngines = options.DeclaredEngines,
                EngineDefinition = options.EngineDefinition,
                EngineFixtures = options.EngineFixtures,
                TargetEngines = options.TargetEngines,
                Agents = options.Agents,
                ArtifactStore = options.ArtifactStore,
                Services = options.Services,
                SecretProviders = options.SecretProviders,
                InterruptSignal = options.InterruptSignal,
                ForceSignal = options.ForceSignal,
            },
            cancellationToken
        );
    }

    /// <summary>Every text file under <paramref name="directory"/>, with its path, as <c>contentsUnder</c> reads a run's written files (images and videos are left out).</summary>
    public static IReadOnlyList<(string File, string Content)> ContentsUnder(string directory) =>
        Directory.Exists(directory)
            ?
            [
                .. Directory
                    .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                    .Where(file =>
                        !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        && !file.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(file => (file.Replace('\\', '/'), File.ReadAllText(file))),
            ]
            : [];

    /// <summary>
    /// Finds one result by test title. A miss names the titles the run did produce and its run-level errors, since an empty run usually means
    /// collection failed and the error says which. Upstream's <c>resultByTitle</c>.
    /// </summary>
    public static E2E.Reports.ReportResult ResultByTitle(RunOutcome outcome, string title)
    {
        return outcome.Report.Run.Results.FirstOrDefault(candidate =>
            candidate.TitlePath is [.., var last] && last == title
        )
            ?? throw new InvalidOperationException(
                $"no result titled \"{title}\"; got: {string.Join(", ", outcome.Report.Run.Results.Select(result => string.Join(' ', result.TitlePath)))}; run errors: {string.Join("; ", outcome.Report.Run.Errors.Select(error => error.Message))}"
            );
    }

    // The fixture config's target is the web target on the fixture app, as upstream's defaultTargets is.
    private static string ConfigWithTarget(string json, string baseUrl)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        if (!node.ContainsKey("targets") && !node.ContainsKey("target"))
        {
            node["targets"] = new System.Text.Json.Nodes.JsonArray(
                new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = "web",
                    ["app"] = new System.Text.Json.Nodes.JsonObject { ["url"] = baseUrl },
                }
            );
        }

        return node.ToJsonString();
    }
}
