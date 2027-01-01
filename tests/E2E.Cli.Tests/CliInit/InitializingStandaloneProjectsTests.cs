// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('initializing standalone projects')</c> of <c>tests/integration/cli-init.test.ts</c>. Only its
/// first two <c>it</c>s have a port. The others load the generated TypeScript scaffold and run <c>e2e run</c> or <c>e2e list</c> on
/// it (the engine-less HTTP example, the web and mobile scaffold as two targets, the generated browser example, the
/// <c>type</c> of the package.json, <c>.ts</c> and <c>.js</c> test collection, a typeless workspace package, the missing
/// config message of <c>e2e run</c>, and the look-alike test files), and the port has no runner, no TypeScript, and no
/// <c>e2e list</c>. The generated config is loaded by <see cref="E2eInitTests.Partial_Adds_the_runner_Playwright_and_AI_with_yes_and_does_not_install_or_prompt"/>.
/// </summary>
public sealed class InitializingStandaloneProjectsTests : CliInitTestBase
{
    [Fact]
    // Partial: a gateway in a JSON config adds no package, so the entries here are upstream's as observability reporters, which do.
    public void Partial_Takes_a_fetched_provider_from_a_package_of_ours_published_after_this_release_and_none_that_pins_a_package_released_with_it()
    {
        static object Entry(string id, string package, Dictionary<string, string> dependencies, string? since = null) =>
            new
            {
                id,
                label = "Acme",
                hint = "uses E2E_API_KEY",
                comment = "Acme serves the results.",
                keys = new[] { "E2E_API_KEY" },
                reporter = package + ".AcmeReporter, " + package,
                dependencies,
                since,
            };

        using var document = JsonSerializer.SerializeToDocument(
            new
            {
                observability = new[]
                {
                    Entry("pinned", "E2E.GitHub", new() { ["E2E.GitHub"] = "^9.0.0" }, "0.1.0"),
                    Entry("undated", "E2E.GitHub", new() { ["E2E.GitHub"] = "sibling" }),
                    Entry("released", "E2E.GitHub", new() { ["E2E.GitHub"] = "sibling" }, "0.1.0"),
                    Entry("later", "E2E.Gateway", new() { ["E2E.Gateway"] = "^1.0.0" }),
                    Entry(
                        "later-and-pinned",
                        "E2E.Gateway",
                        new() { ["E2E.Gateway"] = "^1.0.0", ["E2E.GitHub"] = "sibling" }
                    ),
                },
            },
            new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull }
        );

        var fetched = Observability.ParseObservability(document.RootElement, fetched: true);

        Assert.Equal(["released", "later"], fetched.Select(preset => preset.Id));
        Assert.Equal([new("E2E.GitHub", Versions.DependencyRange(Versions.RunnerVersion))], fetched[0].Dependencies);
        Assert.Equal([new("E2E.Gateway", "[1.0.0,2.0.0)")], fetched[1].Dependencies);
    }

    [Fact]
    // Partial: the config is JSON, which declares no server(), so the scaffold names the dev server's URL and starts nothing.
    public async Task Partial_Loads_the_Next_js_scaffold_and_opens_the_dev_server()
    {
        await File.WriteAllTextAsync(
            Path_("package.json"),
            """{ "scripts": { "dev": "next dev -p 3100", "build": "next build", "start": "next start -p 3100" }, "dependencies": { "next": "16.4.6" } }"""
        );
        File.WriteAllText(Path_("pnpm-lock.yaml"), "");
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);

        foreach (var ci in new[] { "", "1" })
        {
            var config = E2EConfig.Load(Path_("e2e.config.json"), name => name == "CI" ? ci : null);
            var app = config.Targets[0].App;
            Assert.Equal("http://localhost:3100", app.Url?.TrimEnd((char)47));
            Assert.Null(app.Service);
        }
    }

    [Fact]
    // Partial: the port has no npm and no npm cache. The installed e2e tool is stood in for by a shim on the PATH, as upstream links a .bin shim, and the server starts without network access.
    public async Task Partial_Starts_the_installed_MCP_server_from_the_generated_Codex_config_with_an_empty_npm_cache_offline()
    {
        var code = await Program.RunAsync(
            ["init", Dir, "--yes", "--mcp", ".codex/config.toml"],
            new StringWriter(),
            new StringWriter(),
            new StringReader(""),
            interactive: false,
            CancellationToken.None
        );
        Assert.Equal(0, code);
        // Linking the package alone does not create the executable an install provides.
        var bin = Directory.CreateDirectory(Path_("tool-bin")).FullName;
        var cli = Path.Combine(AppContext.BaseDirectory, "E2E.Cli.dll");
        if (OperatingSystem.IsWindows())
        {
            await File.WriteAllTextAsync(
                Path.Combine(bin, "e2e.cmd"),
                "@dotnet \"" + cli + "\" %*" + Environment.NewLine
            );
        }
        else
        {
            var shim = Path.Combine(bin, "e2e");
            await File.WriteAllTextAsync(shim, $"#!/bin/sh{'\n'}exec dotnet \"{cli}\" \"$@\"{'\n'}");
            File.SetUnixFileMode(shim, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var server = CodexConfig.ReadCodexConfig(Read(".codex/config.toml"))["mcp_servers"]!["e2e"]!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "command": "e2e", "args": ["mcp"] }"""), server));
        var transport = new StdioClientTransport(
            new StdioClientTransportOptions
            {
                Name = "init-codex-test",
                // .NET looks a bare command up in this process's PATH, not the child's, so on POSIX the shim is named by its path.
                Command = OperatingSystem.IsWindows()
                    ? (string)server["command"]!
                    : Path.Combine(bin, (string)server["command"]!),
                Arguments = [.. server["args"]!.AsArray().Select(arg => (string)arg!)],
                WorkingDirectory = Dir,
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["PATH"] = bin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
                    ["CI"] = "",
                    ["HTTP_PROXY"] = "http://127.0.0.1:9",
                    ["HTTPS_PROXY"] = "http://127.0.0.1:9",
                },
            }
        );
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var client = await McpClient.CreateAsync(
            transport,
            new McpClientOptions
            {
                ClientInfo = new Implementation { Name = "init-codex-test", Version = "1.0.0" },
            },
            cancellationToken: timeout.Token
        );
        Assert.Contains(
            "open_session",
            (await client.ListToolsAsync(cancellationToken: timeout.Token)).Select(tool => tool.Name)
        );
    }

    [Fact]
    // Partial: the process is the in-process command, not a spawned CLI, and the directory is an argument, not the working directory.
    public async Task Partial_Preserves_configured_MCP_server_settings_when_reinitializing_a_project()
    {
        var original =
            new JsonObject
            {
                ["mcpServers"] = new JsonObject
                {
                    ["e2e"] = new JsonObject
                    {
                        ["command"] = "e2e",
                        ["args"] = new JsonArray("mcp"),
                        ["env"] = new JsonObject { ["APP_ENV"] = "staging" },
                        ["timeout"] = 30_000,
                    },
                    ["other"] = new JsonObject { ["command"] = "other" },
                },
                ["clientSetting"] = true,
            }.ToJsonString(
                new JsonSerializerOptions
                {
                    WriteIndented = true,
                    IndentSize = 4,
                    NewLine = "\n",
                }
            ) + "\n";
        await File.WriteAllTextAsync(Path_(".mcp.json"), original);
        var code = await Program.RunAsync(
            ["init", Dir, "--yes"],
            new StringWriter(),
            new StringWriter(),
            new StringReader(""),
            interactive: false,
            CancellationToken.None
        );
        Assert.Equal(0, code);
        Assert.Equal(original, Read(".mcp.json"));
    }
}
