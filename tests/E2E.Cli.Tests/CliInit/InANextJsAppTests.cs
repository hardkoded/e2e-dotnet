// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('in a Next.js app')</c> of <c>tests/unit/cli-init.test.ts</c>. The port's config is JSON, which cannot
/// switch on <c>CI</c>, so a new config's target runs the dev script everywhere and its pipeline gets no build step; the
/// <c>it</c> "builds the app in the CI pipeline before the tests, and says nothing is missing to start it" is not ported
/// (issue: CI switch in the generated target). A pipeline for an existing config that runs the start script does build.
/// </summary>
public sealed class InANextJsAppTests : CliInitTestBase
{
    private const string DefaultScripts = """{ "dev": "next dev", "build": "next build", "start": "next start" }""";

    /// <summary>Writes the package.json <c>create-next-app</c> writes, with <paramref name="scripts"/> in place of its own, and the lockfile that names the manager.</summary>
    private void NextApp(string scripts = DefaultScripts, string? lockfile = null, string? packageManager = null)
    {
        var field = packageManager is null ? "" : $$"""  "packageManager": "{{packageManager}}",""";
        File.WriteAllText(
            Path_("package.json"),
            $$"""{ {{field}} "name": "my-app", "private": true, "scripts": {{scripts}}, "dependencies": { "next": "16.4.6", "react": "19.3.0", "react-dom": "19.3.0" } }"""
        );
        if (lockfile is not null)
        {
            File.WriteAllText(Path_(lockfile), "");
        }
    }

    private JsonObject WebApp() => (JsonObject)Json("e2e.config.json")["targets"]![0]!["app"]!;

    [Fact]
    // Partial: the JSON config declares no server(), so init names the dev server's URL and starts nothing.
    public async Task Partial_Opens_next_dev_and_asks_for_no_APP_URL()
    {
        NextApp();
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:3000", (string)app["url"]!);
        Assert.Null(app["service"]);
        Assert.DoesNotContain("APP_URL", Read("e2e.config.json"), StringComparison.Ordinal);
        Assert.Contains(
            "Found Next.js: the web target opens http://localhost:3000; start it with npm run dev before the tests",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    // Partial: no production build is written.
    public async Task Partial_Runs_the_scripts_with_pnpm_on_the_port_the_dev_script_sets()
    {
        NextApp(
            """{ "dev": "next dev --turbopack -p 3100", "build": "next build", "start": "next start --port 3100" }""",
            packageManager: "pnpm@10.0.0"
        );
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:3100", (string)app["url"]!);
        Assert.Null(app["service"]);
        Assert.Contains(
            "Found Next.js: the web target opens http://localhost:3100; start it with pnpm dev before the tests",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    // Partial: the config text is JSON, so there is no `const ci` to leave out.
    public async Task Partial_Starts_next_dev_in_CI_too_when_start_serves_on_another_port()
    {
        NextApp("""{ "dev": "next dev -p 3100", "build": "next build", "start": "next start" }""");
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:3100", (string)app["url"]!);
        Assert.Null(app["service"]);
        Assert.Contains(
            "Found Next.js: the web target opens http://localhost:3100; start it with npm run dev before the tests\n",
            Output.Replace("\r\n", "\n", StringComparison.Ordinal),
            StringComparison.Ordinal
        );
    }

    [Fact]
    // Partial: the placeholder target is the default web target, which names no APP_URL.
    public async Task Partial_Keeps_the_placeholder_target_and_says_why_when_it_cannot_start_the_app()
    {
        NextApp("""{ "build": "next build", "start": "next start" }""");
        Assert.Equal(0, (await RunInitAsync(yes: true)).ExitCode);
        var app = WebApp();
        Assert.Equal("http://localhost:3000", (string)app["url"]!);
        Assert.Null(app["service"]);
        Assert.Contains(
            "Found Next.js, but package.json has no dev script; set app.url in e2e.config.json, see https://www.hardkoded.com/e2e-dotnet/frameworks/nextjs",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    // Partial: the platform of the mobile target is the host's.
    public async Task Partial_Leaves_a_config_with_no_web_engine_alone()
    {
        NextApp();
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Yes = true, Engines = ["mobile"] })).ExitCode);
        Assert.DoesNotContain("localhost", Read("e2e.config.json"), StringComparison.Ordinal);
        Assert.DoesNotContain("Found Next.js", Output, StringComparison.Ordinal);
    }

    private const string EngineProject = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
          <ItemGroup><PackageReference Include="E2E" Version="*" /><PackageReference Include="E2E.NUnit" Version="*" /></ItemGroup>
        </Project>
        """;
}
