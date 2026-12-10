// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Cli;

/// <summary>The model choice <c>init</c> writes: which gateway, the model id when one was picked, and for an OpenAI-compatible one, where.</summary>
/// <param name="Gateway">The <see cref="GatewayPreset.Id"/>.</param>
/// <param name="Endpoint">The base URL of an OpenAI-compatible gateway.</param>
/// <param name="Model">The model id picked or given with <c>--model</c>; the gateway's default when null.</param>
internal sealed record ScaffoldModel(string Gateway, string? Endpoint = null, string? Model = null);

/// <summary>One test file the scaffold writes, as <c>&lt;Name&gt;.cs</c> (upstream's <c>ScaffoldTest</c>, which writes <c>tests/&lt;name&gt;.e2e.ts</c>).</summary>
/// <param name="Name">The file's name without its extension.</param>
/// <param name="Content">The file's text.</param>
internal sealed record ScaffoldTest(string Name, string Content);

/// <summary>What <see cref="Scaffold.CreateScaffold"/> composes: the packages, the text of <c>e2e.config.json</c>, and the example tests.</summary>
/// <param name="Dependencies">The package references to add to the test project, with their version ranges.</param>
/// <param name="Config">The config file's text.</param>
/// <param name="Tests">The example test files.</param>
/// <param name="NeedsAppUrl">Whether the example drives a URL the user's app must answer.</param>
/// <param name="StartsApp">Whether the config starts the app, which a fresh CI machine needs.</param>
internal sealed record ScaffoldResult(
    IReadOnlyList<KeyValuePair<string, string>> Dependencies,
    string Config,
    IReadOnlyList<ScaffoldTest> Tests,
    bool NeedsAppUrl,
    bool StartsApp
);

/// <summary>A detected app the web target starts with the project's package manager (upstream's <c>ScaffoldApp</c>).</summary>
/// <param name="App">The app init found.</param>
/// <param name="Manager">The package manager: <c>npm</c>, <c>pnpm</c>, <c>yarn</c>, or <c>bun</c>.</param>
internal sealed record ScaffoldApp(FrameworkApp App, string Manager);

/// <summary>
/// Upstream's <c>cli/init/scaffold.ts</c>. It writes <c>e2e.config.json</c> where upstream writes <c>e2e.config.ts</c>, a C#
/// example test where it writes <c>tests/example.e2e.ts</c>, and the package references of a <c>.csproj</c> where it writes
/// the dependencies of a <c>package.json</c>.
/// </summary>
internal static class Scaffold
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The agents block. The model is named by its provider, written in full, so a reader sees where every model call goes
    /// without knowing any e2e default; there is none.
    /// </summary>
    private static JsonObject AgentConfig(ScaffoldModel model)
    {
        var preset = Gateways.GetGatewayPreset(model.Gateway);
        if (preset.Executor is not null)
        {
            // A coding agent brings its own prompt, which the config refuses `system` beside.
            return new JsonObject { ["default"] = new JsonObject { ["executor"] = preset.Executor } };
        }

        var agent = new JsonObject { ["provider"] = preset.Provider, ["model"] = model.Model ?? preset.Model };
        if (model.Gateway == "openai-compatible")
        {
            agent["baseUrl"] = model.Endpoint ?? Gateways.DefaultEndpoint;
        }

        agent["system"] = "You are a thorough QA agent. Verify every outcome.";
        return new JsonObject { ["default"] = agent };
    }

    /// <summary>An <c>app.command</c> that runs a package.json script with the project's package manager (upstream's <c>scriptCommand</c>).</summary>
    private static JsonObject ScriptCommand(string manager, string script, bool reuse)
    {
        var command = new JsonObject { ["executable"] = manager, ["args"] = new JsonArray("run", script) };
        if (reuse)
        {
            command["reuseExisting"] = true;
        }

        return command;
    }

    /// <summary>
    /// The web target for a detected app (upstream's <c>appTarget</c>): its URL, and the command that starts it. The runner
    /// starts the dev server or reuses one already on the port. Upstream serves the production build in CI with a
    /// <c>CI</c> switch the JSON config cannot express, so the dev server runs there too.
    /// </summary>
    private static JsonObject AppTarget(ScaffoldApp scaffoldApp) =>
        new()
        {
            ["name"] = "web",
            ["platform"] = "web",
            ["app"] = new JsonObject
            {
                ["url"] = scaffoldApp.App.Url,
                ["command"] = ScriptCommand(scaffoldApp.Manager, scaffoldApp.App.Dev, true),
            },
        };

    /// <summary>The example test of an engine: its test, and the commented agent example after it when a model is configured.</summary>
    private static string EngineExample(EnginePreset engine, FrameworkPreset framework, string rootNamespace, bool ai)
    {
        var example = engine.Example(framework);
        return $$"""
            using E2E;
            using {{example.Namespace}};
            using {{framework.FrameworkUsing}};

            namespace {{rootNamespace}};

            public sealed class ExampleTests : {{example.BaseClass}}
            {
            {{example.Test}}{{(ai ? "\n" + engine.AiExample(framework) : "")}}
            }

            """;
    }

    /// <summary>
    /// The runner and the test framework's packages, which every project gets, whether init writes its config or the project keeps its own
    /// (upstream's <c>runnerDependency</c>).
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> RunnerDependencies(FrameworkPreset framework)
    {
        ArgumentNullException.ThrowIfNull(framework);
        var range = Versions.DependencyRange(Versions.RunnerVersion);
        return
        [
            .. framework.Dependencies,
            .. new[] { "E2E", "E2E." + framework.AdapterSuffix }.Select(name => new KeyValuePair<string, string>(
                name,
                range
            )),
        ];
    }

    /// <summary>
    /// Composes the config from the selected engine (every target needs one)
    /// and the model, the package references for <paramref name="framework"/>, and the example test in
    /// <paramref name="rootNamespace"/>.
    /// </summary>
    public static ScaffoldResult CreateScaffold(
        IReadOnlyList<string> engineIds,
        ScaffoldModel? model,
        FrameworkPreset? framework = null,
        string rootNamespace = "E2E.Tests",
        ScaffoldApp? app = null
    )
    {
        ArgumentNullException.ThrowIfNull(engineIds);
        framework ??= TestFrameworks.Get(TestFrameworks.DefaultFrameworkId);
        var engines = engineIds.Select(Engines.GetEnginePreset).ToList();
        if (engines.Count != 1)
        {
            throw new ArgumentException(
                engines.Count == 0
                    ? "a new config needs at least one engine"
                    : "the .NET port runs one target; choose one engine",
                nameof(engineIds)
            );
        }

        var config = new JsonObject
        {
            ["targets"] = new JsonArray(
                engines[0].Id == "web" && app is not null ? AppTarget(app) : engines[0].Target()
            ),
        };

        // Only the web target reads the detected app.
        var webApp = engines.Any(engine => engine.Id == "web") ? app : null;

        if (model is not null)
        {
            config["agents"] = AgentConfig(model);
        }

        // The test framework's own packages first, as `dotnet new` lays them out, then the E2E packages at the version of this tool.
        var range = Versions.DependencyRange(Versions.RunnerVersion);
        var packages = engines[0]
            .Dependencies(framework)
            .Concat(
                model is not null && Gateways.GetGatewayPreset(model.Gateway).Executor is not null ? ["E2E.Acp"] : []
            )
            .Distinct();
        List<KeyValuePair<string, string>> dependencies =
        [
            .. framework.Dependencies,
            .. packages.Select(name => new KeyValuePair<string, string>(name, range)),
        ];

        var content = EngineExample(engines[0], framework, rootNamespace, model is not null);
        return new ScaffoldResult(
            dependencies,
            config.ToJsonString(Indented) + "\n",
            [new ScaffoldTest("ExampleTests", content)],
            // A detected app's target has its own URL.
            engines.Any(engine => engine.NeedsAppUrl && !(engine.Id == "web" && webApp is not null)),
            webApp is not null
        );
    }
}
