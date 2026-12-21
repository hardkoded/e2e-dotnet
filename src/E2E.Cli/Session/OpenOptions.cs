// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.SessionTools;

namespace E2E.Cli.Session;

/// <summary>What <c>open_session</c> asks for (upstream's <c>OpenSessionOptions</c>).</summary>
internal sealed class OpenSessionOptions
{
    /// <summary>The target to open; otherwise the server's <c>--target</c>, else the config's only target.</summary>
    public string? Target { get; init; }

    /// <summary>A config file to load instead of the server's default, absolute or relative to the server's working directory.</summary>
    public string? Config { get; init; }

    /// <summary>Whether this session shows its UI; otherwise the server's <c>--headed</c>.</summary>
    public bool? Headed { get; init; }

    /// <summary>The full name of one test of the config's <c>testAssembly</c> to run before the session is handed over, e.g. <c>Shop.CheckoutTests.MemberChecksOut</c>.</summary>
    public string? Test { get; init; }

    /// <summary>Where on the app's URL the session opens instead of its root, as <c>Screen.NavigateAsync(path)</c> takes it. Excludes <see cref="Test"/>.</summary>
    public string? Path { get; init; }

    /// <summary>
    /// Only where the project has no config file: the engine to open on, written as data (upstream's <c>engine</c>). Excludes
    /// <see cref="Target"/>, <see cref="Config"/>, and <see cref="Test"/>.
    /// </summary>
    public EngineRef? Engine { get; init; }

    /// <summary>With <see cref="Engine"/>: the app under test, any key of a config target's <c>app</c>, as the call wrote it (upstream's <c>app</c>).</summary>
    public JsonElement? App { get; init; }
}

/// <summary>
/// The engine <c>open_session</c> names where the project has no config file (upstream's <c>FactoryRef</c>): a package, and the options its
/// factory is called with. The port has no package loader, so the package names one of its built-in platforms.
/// </summary>
internal sealed record EngineRef(string Package, string? Export = null, JsonElement? Options = null);

/// <summary>What <c>open_session</c> names to open a session without a config file: the engine's factory call, and the app (upstream's <c>EngineSession</c>).</summary>
internal sealed record EngineSession(EngineRef Engine, JsonElement? App);

/// <summary>The arguments that open a session, shared by <c>open_session</c> over MCP and the <c>e2e session</c> daemon's <c>open</c> request (upstream's <c>OpenSessionSchema</c>).</summary>
internal static class OpenSessionSchema
{
    private static readonly JsonElement Schema = JsonDocument
        .Parse(
            """
            {
              "type": "object",
              "properties": {
                "target": { "type": "string", "minLength": 1, "description": "Target name from the config; required when the config declares several" },
                "config": { "type": "string", "minLength": 1, "description": "Path to an e2e config file, absolute or relative to the server's working directory; default: the nearest e2e.config.json" },
                "headed": { "type": "boolean", "description": "Show the browser or simulator, when the engine supports it; pass true when the user wants to watch. Default: headless, unless the server was started with --headed" },
                "path": { "type": "string", "minLength": 1, "description": "The page of the app URL to open instead of its root: \"/settings/members\"" },
                "test": { "type": "string", "minLength": 1, "description": "The full name of one test (Namespace.Class.Method) of the config's testAssembly to run first; the session stops on the screen where it passed or failed" },
                "engine": {
                  "description": "Only where the project has no config file: the engine to open on. A package name calls its default export with no options: \"@e2e-dev/web\". An object passes options: {package: \"@e2e-dev/mobile\", options: {platform: \"ios\"}}. The port runs @e2e-dev/web, @e2e-dev/mobile (options.platform ios or android), and @e2e-dev/desktop (options.platform windows or macos; a desktop engine also takes options.physicalInput, and a macOS one options.attach). Excludes target, config, and test",
                  "oneOf": [
                    { "type": "string", "minLength": 1 },
                    {
                      "type": "object",
                      "properties": {
                        "package": { "type": "string", "minLength": 1, "description": "The package: @e2e-dev/web, @e2e-dev/mobile, or @e2e-dev/desktop" },
                        "export": { "type": "string", "minLength": 1, "description": "The export to call; default: the default export" },
                        "options": { "type": "object", "description": "What the factory is called with, as in an e2e config" }
                      },
                      "required": ["package"],
                      "additionalProperties": false
                    }
                  ]
                },
                "app": {
                  "type": "object",
                  "description": "With engine: the app under test, with any key of a config target's app, such as url, bundleId, appPath, launchArguments, permissions, or command. @e2e-dev/web needs url; @e2e-dev/mobile and @e2e-dev/desktop need bundleId or appPath. bundleId: an installed app to launch, as the engine names one: a bundle id, a package, an app's name, or an executable's name. appPath: a build, relative to the server's working directory: a desktop .app or .exe the engine launches, or a mobile .app, .ipa, or .apk it installs and launches"
                }
              },
              "additionalProperties": false
            }
            """
        )
        .RootElement.Clone();

    /// <summary>The MCP schema of <c>open_session</c>'s arguments (upstream's <c>OpenSessionArgsSchema</c>).</summary>
    public static JsonElement ArgsSchema => Schema;

    /// <summary>The first of <paramref name="names"/> that <paramref name="options"/> sets.</summary>
    private static string? FirstSet(OpenSessionOptions options, params string[] names)
    {
        foreach (var name in names)
        {
            var set = name switch
            {
                "target" => options.Target is not null,
                "config" => options.Config is not null,
                "test" => options.Test is not null,
                "engine" => options.Engine is not null,
                "app" => options.App is not null,
                "path" => options.Path is not null,
                "headed" => options.Headed is not null,
                _ => false,
            };
            if (set)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>
    /// Refuses arguments that cannot go together, before anything loads or boots: <c>engine</c> with what only a config file gives (a
    /// path to one, a target of it, a test it runs), <c>app</c> without <c>engine</c>, and <c>path</c> with <c>test</c>.
    /// Upstream's <c>validateOpenSessionOptions</c>.
    /// </summary>
    public static void Validate(OpenSessionOptions options, SessionHints hints)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hints);
        void Refuse(string message) =>
            throw new ConfigurationException("INVALID_ARGUMENT", hints.OpenName + ": " + message);
        if (options.Engine is null)
        {
            if (options.App is not null)
            {
                Refuse(
                    hints.ArgName("app")
                        + " describes the session "
                        + hints.ArgName("engine")
                        + " opens; pass "
                        + hints.ArgName("engine")
                        + " with it, or leave it out"
                );
            }
        }
        else
        {
            var needsConfig = FirstSet(options, "config", "target", "test");
            if (needsConfig is not null)
            {
                Refuse(
                    hints.ArgName(needsConfig)
                        + " names part of a config file, and "
                        + hints.ArgName("engine")
                        + " opens a session without one; pass one or the other"
                );
            }
        }

        if (options.Path is not null && options.Test is not null)
        {
            Refuse(
                hints.ArgName("test")
                    + " leaves the session on the screen where the test stopped, so "
                    + hints.ArgName("path")
                    + " has nothing to open; pass one or the other"
            );
        }
    }
}
