// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('with continueWith')</c> of <c>tests/unit/cli-init.test.ts</c>. The scaffold writes one target, so
/// the "Electron and macOS targets are placeholders" case runs as an Electron case and a macOS case, and the each-test is partial. The install step is <c>dotnet restore</c>, which
/// the port names only after <c>continueWith</c>, since <c>dotnet test</c> restores by itself.
/// </summary>
[Collection("init continueWith environment")]
public sealed class WithContinueWithTests : CliInitTestBase, IAsyncLifetime
{
    private static readonly string[] Explore = ["e2e", "explore", "Check the cart's totals", "--max-steps", "4"];

    private const string Quoted = "e2e explore 'Check the cart'\\''s totals' --max-steps 4";

    private static readonly string[] Variables =
    [
        "AI_GATEWAY_API_KEY",
        "VERCEL_OIDC_TOKEN",
        "OPENROUTER_API_KEY",
        "ANTHROPIC_API_KEY",
        "APP_URL",
    ];

    private readonly Dictionary<string, string?> _saved = Variables.ToDictionary(
        name => name,
        name => Environment.GetEnvironmentVariable(name)
    );

    public WithContinueWithTests()
    {
        foreach (var name in Variables)
        {
            Environment.SetEnvironmentVariable(name, name == "AI_GATEWAY_API_KEY" ? "key" : null);
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        foreach (var (name, value) in _saved)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        return Task.CompletedTask;
    }

    [Fact]
    public async Task Hands_over_once_the_install_leaves_nothing_to_do_by_hand_naming_the_URL_it_explores()
    {
        Prompts.Engines = ["web"];
        Prompts.NextSelect("vercel");
        Prompts.NextConfirm(true, true);
        var outcome = await RunInitAsync(
            new InitOptions
            {
                ContinueWith = Explore,
                Windows = false,
                RunInstall = (_, _) => Task.FromResult(0),
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Scaffolded, outcome.Result);
        Assert.True(outcome.Ready);
        Assert.Contains(
            $"Starting {Quoted} on http://localhost:3000 (set APP_URL for another URL)",
            Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Next:", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the adapter is an npm package a .NET project does not restore, so the step to install it stands where the install runs upstream; installed, nothing holds the command back.
    public async Task Hands_over_to_a_coding_agent_without_its_key_since_its_own_sign_in_is_not_inits_to_see()
    {
        Directory.CreateDirectory(Path.Combine(Dir, "node_modules", "@agentclientprotocol", "claude-agent-acp"));
        Prompts.Engines = ["web"];
        Prompts.NextSelect("claude-code");
        Prompts.NextConfirm(true, true);
        var outcome = await RunInitAsync(
            new InitOptions
            {
                ContinueWith = Explore,
                Windows = false,
                RunInstall = (_, _) => Task.FromResult(0),
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Scaffolded, outcome.Result);
        Assert.True(outcome.Ready);
        Assert.Contains($"Starting {Quoted}", Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        "the install is declined",
        "web",
        "vercel",
        false,
        $"Next: dotnet restore, then APP_URL=http://localhost:3000 {Quoted}"
    )]
    [InlineData(
        "a subscription needs a sign-in",
        "web",
        "chatgpt",
        true,
        $"Next: e2e login openai, then APP_URL=http://localhost:3000 {Quoted}"
    )]
    [InlineData(
        "the gateway key is unset",
        "web",
        "openrouter",
        true,
        $"Next: set OPENROUTER_API_KEY, then APP_URL=http://localhost:3000 {Quoted}"
    )]
    [InlineData(
        "no gateway was chosen",
        "web",
        "none",
        true,
        "Next: add a model to agents in e2e.config.json, then APP_URL="
    )]
    [InlineData(
        "the mobile target is a placeholder",
        "mobile",
        "vercel",
        true,
        $"Next: point the mobile target in e2e.config.json at your app, then {Quoted}"
    )]
    [InlineData(
        "the Electron target is a placeholder",
        "electron",
        "vercel",
        true,
        $"Next: point app.appPath in e2e.config.json at your Electron app, then {Quoted}"
    )]
    [InlineData(
        "the macOS target is a placeholder",
        "desktop",
        "vercel",
        true,
        $"Next: point the macos target in e2e.config.json at your app, then {Quoted}"
    )]
    public async Task Partial_Ends_the_Next_line_with_the_command_and_is_not_ready_when(
        string reason,
        string engine,
        string gateway,
        bool install,
        string next
    )
    {
        Assert.NotEmpty(reason);
        Prompts.Engines = engine.Length == 0 ? [] : [engine];
        Prompts.NextSelect(gateway);
        Prompts.NextConfirm(true, install);
        var outcome = await RunInitAsync(
            new InitOptions
            {
                ContinueWith = Explore,
                Windows = false,
                Darwin = engine == "desktop" ? true : null,
                RunInstall = (_, _) => Task.FromResult(0),
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Scaffolded, outcome.Result);
        Assert.False(outcome.Ready);
        Assert.Contains(next, Output, StringComparison.Ordinal);
    }
}
