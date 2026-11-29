// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Cli.Mcp;

/// <summary>Where the project a server serves keeps its config.</summary>
internal static class Config
{
    /// <summary>
    /// The absolute path of a project's config, found without reading it: <paramref name="configPath"/> absolute or relative to
    /// <paramref name="cwd"/>, else the nearest <c>e2e.config.json</c> from <paramref name="cwd"/> upward.
    /// </summary>
    public static string LocateProjectConfig(string cwd, string? configPath)
    {
        if (configPath is not null)
        {
            var absolute = Path.GetFullPath(configPath, cwd);
            return File.Exists(absolute) ? absolute : throw E2EConfig.ExplicitConfigNotFound(cwd, configPath, absolute);
        }

        return E2EConfig.Find(cwd)
            ?? throw new ConfigurationException(
                "CONFIG_NOT_FOUND",
                "no "
                    + E2EConfig.FileName
                    + " found from "
                    + cwd
                    + " upward; create one, or pass config to open_session"
            );
    }

    /// <summary>
    /// The config of a session opened with <c>engine</c>: one target on that engine, with the app the call names and every other setting at its
    /// default; the project root is <paramref name="cwd"/> (upstream's <c>loadEngineConfig</c>). Refused where a config file exists, since that
    /// file is what a session on the project loads. The port has no package loader, so the package names a built-in platform: <c>@e2e-dev/web</c>,
    /// <c>@e2e-dev/mobile</c> or <c>@e2e-dev/desktop</c> with <c>options.platform</c>.
    /// </summary>
    public static E2EConfig LoadEngineConfig(string cwd, string? configPath, EngineSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var existing = configPath is not null ? Path.GetFullPath(configPath, cwd) : E2EConfig.Find(cwd);
        if (existing is not null && File.Exists(existing))
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "open_session: engine opens a session where there is no config file, and "
                    + existing
                    + " exists; leave engine out to open one of its targets"
            );
        }

        var target = new JsonObject { ["platform"] = PlatformOf(session.Engine) };
        if (session.App is { } app)
        {
            target["app"] = JsonNode.Parse(app.GetRawText());
        }

        return E2EConfig.Parse(new JsonObject { ["targets"] = new JsonArray(target) }.ToJsonString(), cwd);
    }

    private static string PlatformOf(EngineRef engine)
    {
        var options = engine.Options is { ValueKind: JsonValueKind.Object } given ? given : (JsonElement?)null;
        string? platform = null;
        if (options is { } bag)
        {
            foreach (var property in bag.EnumerateObject())
            {
                if (property.Name != "platform" || property.Value.ValueKind != JsonValueKind.String)
                {
                    throw new ConfigurationException(
                        "INVALID_ARGUMENT",
                        "open_session: engine option \""
                            + property.Name
                            + "\" is not supported; the port takes only options.platform"
                    );
                }

                platform = property.Value.GetString();
            }
        }

        if (engine.Export is not null and not "default")
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "open_session: engine export is not supported; the port runs the default export"
            );
        }

        return engine.Package switch
        {
            "@e2e-dev/web" or "web" when platform is null or "web" => "web",
            "@e2e-dev/mobile" when platform is "ios" or "android" => platform,
            "@e2e-dev/desktop" when platform is "windows" or "macos" => platform,
            "ios" or "android" or "windows" or "macos" when platform is null => engine.Package,
            "@e2e-dev/mobile" or "@e2e-dev/desktop" => throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "open_session: "
                    + engine.Package
                    + " needs options.platform: "
                    + (engine.Package == "@e2e-dev/mobile" ? "ios or android" : "windows or macos")
            ),
            _ => throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "open_session: engine \""
                    + engine.Package
                    + "\" is not one of the port's engines: @e2e-dev/web, @e2e-dev/mobile, @e2e-dev/desktop"
            ),
        };
    }
}
