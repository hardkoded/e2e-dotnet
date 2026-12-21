// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.SessionTools;

namespace E2E.Cli.Session;

/// <summary>Where the project a server serves keeps its config.</summary>
internal static class Config
{
    /// <summary>The config file a project serves and its root: the explicit path or the nearest <c>e2e.config.json</c> (upstream's <c>discoverConfig</c>).</summary>
    public static (string? ConfigPath, string ProjectRoot) DiscoverConfig(string cwd, string? explicitPath)
    {
        if (explicitPath is not null)
        {
            var absolute = Path.GetFullPath(explicitPath, cwd);
            if (!File.Exists(absolute))
            {
                throw E2EConfig.ExplicitConfigNotFound(cwd, explicitPath, absolute);
            }

            return (absolute, Path.GetDirectoryName(absolute)!);
        }

        var found = E2EConfig.Find(cwd);
        return found is null ? (null, Path.GetFullPath(cwd)) : (found, Path.GetDirectoryName(found)!);
    }

    /// <summary>The absolute path of a project's config, found without reading it: <paramref name="configPath"/> absolute or relative to <paramref name="cwd"/>, else the nearest <c>e2e.config.json</c> from <paramref name="cwd"/> upward.</summary>
    public static string LocateProjectConfig(
        string cwd,
        string? configPath,
        SessionGateway gateway = SessionGateway.Mcp
    )
    {
        if (configPath is not null)
        {
            var absolute = Path.GetFullPath(configPath, cwd);
            return File.Exists(absolute) ? absolute : throw E2EConfig.ExplicitConfigNotFound(cwd, configPath, absolute);
        }

        var hints = SessionHints.For(gateway);
        return E2EConfig.Find(cwd)
            ?? throw new ConfigurationException(
                "CONFIG_NOT_FOUND",
                "no "
                    + E2EConfig.FileName
                    + " found in "
                    + Path.GetFullPath(cwd)
                    + " or its parent directories; run e2e init to create one, or "
                    + hints.MissingConfigHint
            );
    }

    /// <summary>Throws where <paramref name="cwd"/> has a config file: a session with <c>engine</c> opens only where there is none.</summary>
    public static void RefuseEngineWithConfig(
        string cwd,
        string? configPath,
        SessionGateway gateway = SessionGateway.Mcp
    )
    {
        var found = DiscoverConfig(cwd, configPath).ConfigPath;
        if (found is null)
        {
            return;
        }

        var hints = SessionHints.For(gateway);
        throw new ConfigurationException("INVALID_ARGUMENT", hints.OpenName + ": " + hints.EngineWithConfig(found));
    }

    /// <summary>
    /// The config of a session opened with <c>engine</c>: one target on that engine, with the app the call names and every other setting at its
    /// default; the project root is <paramref name="cwd"/> (upstream's <c>loadEngineConfig</c>). Refused where a config file exists, since that
    /// file is what a session on the project loads. The port has no package loader, so the package names a built-in platform: <c>@e2e-dev/web</c>,
    /// <c>@e2e-dev/mobile</c> or <c>@e2e-dev/desktop</c> with <c>options.platform</c> (a macOS desktop engine also takes <c>options.attach</c>, and
    /// both desktop platforms take <c>options.physicalInput</c>; <see cref="DesktopOptionsOf"/> and <see cref="WindowsPhysicalInputOf"/> read them).
    /// </summary>
    public static E2EConfig LoadEngineConfig(
        string cwd,
        string? configPath,
        EngineSession session,
        SessionGateway gateway = SessionGateway.Mcp
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        RefuseEngineWithConfig(cwd, configPath, gateway);
        var hints = SessionHints.For(gateway);
        var platform = PlatformOf(session.Engine, gateway);
        if (BrowserProviderOf(session.Engine, gateway) is not null && platform is not "web")
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                hints.OpenName + ": engine option \"browser\" is a browser provider, which only a web engine takes"
            );
        }

        if (DeviceProviderOf(session.Engine, gateway) is not null && platform is not ("ios" or "android"))
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                hints.OpenName
                    + ": engine option \"device\" is a device provider, which only a mobile engine (ios or android) takes"
            );
        }

        var target = new JsonObject { ["platform"] = platform };
        if (session.App is { } app)
        {
            target["app"] = JsonNode.Parse(app.GetRawText());
        }

        return E2EConfig.Parse(new JsonObject { ["targets"] = new JsonArray(target) }.ToJsonString(), cwd);
    }

    /// <summary>
    /// The hosted device provider an engine's <c>options.device</c> names, as a factory call written as data (upstream's nested factory
    /// option, <c>device: {package: "@e2e-dev/limrun", options: {region: "..."}}</c>): <c>limrun</c> or <c>devflow</c> with the call's options, or
    /// null when the engine names none. The port has no package loader, so only the providers it ships are known.
    /// </summary>
    internal static ProviderCall? DeviceProviderOf(EngineRef engine, SessionGateway gateway = SessionGateway.Mcp) =>
        FactoryProviderOf(
            engine,
            "device",
            new Dictionary<string, string> { ["@e2e-dev/limrun"] = "limrun", ["@e2e-dev/devflow"] = "devflow" },
            null,
            gateway
        );

    /// <summary>
    /// The hosted browser provider an engine's <c>options.browser</c> names (upstream's <c>browser: {package: "@e2e-dev/kernel"}</c>):
    /// <c>kernel</c>, <c>testmu</c> or <c>revyl</c> (<c>@e2e-dev/revyl/web</c>, whose <c>app</c> and <c>url</c> options are required) with the call's
    /// options, or null when the engine names none.
    /// </summary>
    internal static ProviderCall? BrowserProviderOf(EngineRef engine, SessionGateway gateway = SessionGateway.Mcp) =>
        FactoryProviderOf(
            engine,
            "browser",
            new Dictionary<string, string>
            {
                ["@e2e-dev/kernel"] = "kernel",
                ["@e2e-dev/testmu"] = "testmu",
                ["@e2e-dev/testmu/web"] = "testmu",
                ["@e2e-dev/revyl/web"] = "revyl",
            },
            new Dictionary<string, string>
            {
                ["kernel"] = "kernel",
                ["testmu"] = "testmuBrowsers",
                ["revyl"] = "revylBrowsers",
            },
            gateway
        );

    private static ProviderCall? FactoryProviderOf(
        EngineRef engine,
        string option,
        Dictionary<string, string> known,
        Dictionary<string, string>? namedExports,
        SessionGateway gateway
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        var openName = SessionHints.For(gateway).OpenName;
        if (
            engine.Options is not { ValueKind: JsonValueKind.Object } options
            || !options.TryGetProperty(option, out var call)
        )
        {
            return null;
        }

        if (call.ValueKind != JsonValueKind.Object)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                openName
                    + $": engine option \"{option}\" is a factory call such as {{package: \"{known.Keys.First()}\"}}"
            );
        }

        string? package = null;
        string? export = null;
        JsonElement? callOptions = null;
        foreach (var property in call.EnumerateObject())
        {
            switch (property.Name)
            {
                case "export" or "options" when property.Value.ValueKind == JsonValueKind.Null:
                    break;
                case "package" when property.Value.ValueKind == JsonValueKind.String:
                    package = property.Value.GetString();
                    break;
                case "export" when property.Value.ValueKind == JsonValueKind.String:
                    export = property.Value.GetString();
                    break;
                case "options" when property.Value.ValueKind == JsonValueKind.Object:
                    callOptions = property.Value;
                    break;
                default:
                    throw new ConfigurationException(
                        "INVALID_ARGUMENT",
                        $"{openName}: {option} is a factory call with only package, export, and options keys"
                    );
            }
        }

        if (package is not null && known.TryGetValue(package, out var name))
        {
            if (
                export is not (null or "default")
                && !(namedExports?.TryGetValue(name, out var named) == true && export == named)
            )
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    $"{openName}: {option} export \"{export}\" is not supported; the port runs the default export"
                );
            }

            return new ProviderCall(name, callOptions);
        }

        throw new ConfigurationException(
            "INVALID_ARGUMENT",
            $"{openName}: {option} \"{package}\" is not one of the port's {option} providers: {string.Join(", ", known.Keys)}"
        );
    }

    /// <summary>
    /// Whether an engine names the desktop engine with <c>options.attach: true</c> (upstream's <c>desktop({ attach: true })</c>): the session then
    /// attaches to the copy of the app the user already runs. False for any other engine.
    /// </summary>
    internal static bool DesktopAttachOf(EngineRef engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return engine.Package is "@e2e-dev/desktop" or "macos"
            && engine.Options is { ValueKind: JsonValueKind.Object } options
            && options.TryGetProperty("attach", out var attach)
            && attach.ValueKind == JsonValueKind.True;
    }

    /// <summary>
    /// The macOS desktop engine's own options an <c>open_session {engine}</c> names (upstream's <c>desktop({ attach, physicalInput })</c>):
    /// <c>attach</c> drives the copy of the app the user already runs, and <c>physicalInput</c> drives it with the real pointer and keyboard.
    /// Null when the engine names neither <c>true</c>, so a session on any other engine (or with both <c>false</c>) builds its engine the usual
    /// way. Only a desktop engine takes them; a Windows one's <c>physicalInput</c> is read by <see cref="WindowsPhysicalInputOf"/> instead, which the session checks first.
    /// </summary>
    internal static E2E.Desktop.DesktopOptions? DesktopOptionsOf(EngineRef engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (
            engine.Package is not ("@e2e-dev/desktop" or "macos")
            || engine.Options is not { ValueKind: JsonValueKind.Object } options
        )
        {
            return null;
        }

        var attach = DesktopAttachOf(engine);
        var physicalInput =
            options.TryGetProperty("physicalInput", out var physicalValue)
            && physicalValue.ValueKind == JsonValueKind.True;
        if (!attach && !physicalInput)
        {
            return null;
        }

        return new E2E.Desktop.DesktopOptions { Attach = attach, PhysicalInput = physicalInput };
    }

    /// <summary>
    /// Whether an engine names the Windows desktop engine with <c>options.physicalInput: true</c> (upstream's <c>desktop({ physicalInput: true })</c>
    /// on Windows): the session then builds the Windows app engine with <see cref="E2E.WinApp.WinAppOptions.PhysicalInput"/>. False for any other engine.
    /// </summary>
    internal static bool WindowsPhysicalInputOf(EngineRef engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return engine.Package is "@e2e-dev/desktop"
            && engine.Options is { ValueKind: JsonValueKind.Object } options
            && options.TryGetProperty("platform", out var platform)
            && platform.ValueKind == JsonValueKind.String
            && platform.GetString() == "windows"
            && options.TryGetProperty("physicalInput", out var physical)
            && physical.ValueKind == JsonValueKind.True;
    }

    private static string PlatformOf(EngineRef engine, SessionGateway gateway)
    {
        var openName = SessionHints.For(gateway).OpenName;
        var options = engine.Options is { ValueKind: JsonValueKind.Object } given ? given : (JsonElement?)null;
        string? platform = null;
        if (options is { } bag)
        {
            foreach (var property in bag.EnumerateObject())
            {
                if (property.Name is "device" or "browser")
                {
                    continue;
                }

                // The desktop engine's own options: DesktopOptionsOf reads them, and a package that is not the desktop engine refuses them below.
                if (property.Name is "attach" or "physicalInput" && engine.Package is "@e2e-dev/desktop" or "macos")
                {
                    if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        throw new ConfigurationException(
                            "INVALID_CONFIG",
                            $"desktop({{ {property.Name} }}) must be a boolean"
                        );
                    }

                    continue;
                }

                if (property.Name != "platform" || property.Value.ValueKind != JsonValueKind.String)
                {
                    throw new ConfigurationException(
                        "INVALID_ARGUMENT",
                        openName
                            + ": engine option \""
                            + property.Name
                            + "\" is not supported; the port takes only options.platform, options.device, and options.browser, and a desktop engine also takes options.physicalInput (and on macOS options.attach)"
                    );
                }

                platform = property.Value.GetString();
            }
        }

        if (engine.Export is not null and not "default")
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                openName + ": engine export is not supported; the port runs the default export"
            );
        }

        var resolved = engine.Package switch
        {
            "@e2e-dev/web" or "web" when platform is null or "web" => "web",
            "@e2e-dev/mobile" when platform is "ios" or "android" => platform,
            "@e2e-dev/desktop" when platform is "windows" or "macos" => platform,
            "ios" or "android" or "windows" or "macos" when platform is null => engine.Package,
            "@e2e-dev/mobile" or "@e2e-dev/desktop" => throw new ConfigurationException(
                "INVALID_ARGUMENT",
                openName
                    + ": "
                    + engine.Package
                    + " needs options.platform: "
                    + (engine.Package == "@e2e-dev/mobile" ? "ios or android" : "windows or macos")
            ),
            _ => throw new ConfigurationException(
                "INVALID_ARGUMENT",
                openName
                    + ": engine \""
                    + engine.Package
                    + "\" is not one of the port's engines: @e2e-dev/web, @e2e-dev/mobile, @e2e-dev/desktop"
            ),
        };
        return resolved;
    }
}
