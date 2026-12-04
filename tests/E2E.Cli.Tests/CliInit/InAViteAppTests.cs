// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('in a Vite app')</c> of <c>tests/unit/cli-init.test.ts</c>. The port's config is JSON, so it has no
/// comment on the target and no <c>const ci</c>; the next-steps line names the .NET command, not <c>npm run test:e2e</c>.
/// </summary>
public sealed class InAViteAppTests : CliInitTestBase
{
    private const string DefaultScripts =
        """{ "dev": "vite", "build": "tsc -b && vite build", "preview": "vite preview" }""";

    /// <summary>Writes the package.json <c>create vite</c> writes for its React template, with <paramref name="scripts"/> in place of its own.</summary>
    private void ViteApp(string scripts = DefaultScripts) =>
        File.WriteAllText(
            Path_("package.json"),
            $$"""{ "name": "my-app", "private": true, "type": "module", "scripts": {{scripts}}, "dependencies": { "react": "^19.3.1", "react-dom": "^19.3.1" }, "devDependencies": { "@vitejs/plugin-react": "^6.1.2", "vite": "^8.3.6" } }"""
        );

    private JsonObject WebApp() => (JsonObject)Json("e2e.config.json")["targets"]![0]!["app"]!;

    [Fact]
    // Partial: the JSON config has no comment on the target, and the next steps are .NET ones.
    public async Task Partial_Starts_the_Vite_dev_server_on_its_port_and_asks_for_no_APP_URL()
    {
        ViteApp();
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:5173", (string)app["url"]!);
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse("""{ "executable": "npm", "args": ["run", "dev"], "reuseExisting": true }"""),
                app["command"]
            )
        );
        Assert.DoesNotContain("APP_URL", Read("e2e.config.json"), StringComparison.Ordinal);
        Assert.Contains(
            "Found Vite: the web target starts npm run dev on http://localhost:5173",
            Output.Replace("\r\n", "\n", StringComparison.Ordinal),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("APP_URL=", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_placeholder_target_and_says_why_when_the_Vite_config_sets_another_port()
    {
        ViteApp();
        File.WriteAllText(Path_("vite.config.ts"), "export default { server: { port: 3000 } };\n");
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:3000", (string)app["url"]!);
        Assert.Null(app["command"]);
        Assert.Contains(
            "Found Vite, but vite.config.ts sets a port other than 5173; set app.url and app.command in e2e.config.json, see https://www.hardkoded.com/e2e-dotnet/reference/cli#vite-apps",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_the_placeholder_target_when_the_dev_script_starts_no_Vite_dev_server()
    {
        ViteApp("""{ "dev": "vite build --watch", "build": "vite build" }""");
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        Assert.Null(WebApp()["command"]);
        Assert.Contains(
            "Found Vite, but the dev script does not start the Vite dev server",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Starts_the_dev_server_in_CI_too_with_no_build_step_and_nothing_missing()
    {
        ViteApp();
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Yes = true, Ci = "github-actions" })).ExitCode);
        Assert.DoesNotContain("Build the app", Read(".github/workflows/e2e.yml"), StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing starts the app in CI", Output, StringComparison.Ordinal);
    }
}
