// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('with the network')</c> of <c>tests/unit/cli-init.test.ts</c>. Not ported, because the port has no provider list on
/// <c>main</c> (an added provider is a call of an npm package, which a JSON config cannot hold; <c>loadGateways</c> is not ported): "offers a
/// provider added to providers.json on main after the ones this release ships, and skips one it cannot write", "offers the providers this
/// release ships when GitHub answers %s", and "cancels on Ctrl-C while the provider list loads, as at any question".
/// </summary>
public sealed class WithTheNetworkTests : CliInitTestBase
{
    private static ServedHandler Serve(params (string Url, object Body)[] routes) =>
        new(routes.ToDictionary(route => route.Url, route => JsonSerializer.Serialize(route.Body)));

    [Fact]
    public async Task Lists_the_models_a_gateway_serves_for_agent_steps_and_writes_the_one_picked()
    {
        var handler = Serve(
            (
                "https://ai-gateway.vercel.sh/v1/models",
                new
                {
                    data = new object[]
                    {
                        new
                        {
                            id = "acme/old",
                            type = "language",
                            released = 1,
                        },
                        new
                        {
                            id = "anthropic/claude-sonnet-5",
                            name = "Claude Sonnet 5",
                            type = "language",
                            supported_parameters = new[] { "tools" },
                            released = 3,
                        },
                        new
                        {
                            id = "openai/gpt-6-luna-fast",
                            name = "GPT-6 Luna Fast",
                            type = "language",
                            supported_parameters = new[] { "tools" },
                            released = 2,
                        },
                        new { id = "openai/text-embedding-4", type = "embedding" },
                        new
                        {
                            id = "acme/no-tools",
                            type = "language",
                            supported_parameters = new[] { "temperature" },
                        },
                        new
                        {
                            id = "acme/text-only",
                            type = "language",
                            supported_parameters = new[] { "tools" },
                            modalities = new { input = new[] { "text" } },
                        },
                        new
                        {
                            id = "acme/text-only-too",
                            supported_parameters = new[] { "tools" },
                            architecture = new { input_modalities = new[] { "text" } },
                        },
                        new
                        {
                            id = "acme/old:batch",
                            supported_parameters = new[] { "tools" },
                            endpoints = new[] { "/api/v1/batches" },
                        },
                        new
                        {
                            id = "~acme/latest",
                            supported_parameters = new[] { "tools" },
                            architecture = new { input_modalities = new[] { "text", "image" } },
                            endpoints = new[] { "/api/v1/chat/completions" },
                        },
                        new { id = "x'); process.exit(1); ('", type = "language" },
                    },
                }
            )
        );
        Prompts.NextSelect("vercel");
        Prompts.NextAutocomplete("anthropic/claude-sonnet-5");
        Prompts.NextConfirm(true);

        Assert.Equal(0, (await RunInitAsync(new InitOptions { Ci = "none", ModelsHandler = handler })).ExitCode);

        var call = Assert.Single(Prompts.AutocompleteCalls);
        Assert.Equal("openai/gpt-6-luna-fast", call.InitialValue);
        Assert.Equal(
            [
                new PromptOption("openai/gpt-6-luna-fast", "openai/gpt-6-luna-fast", "GPT-6 Luna Fast"),
                new PromptOption("anthropic/claude-sonnet-5", "anthropic/claude-sonnet-5", "Claude Sonnet 5"),
                new PromptOption("acme/old", "acme/old"),
                new PromptOption("~acme/latest", "~acme/latest"),
            ],
            call.Options
        );
        // The default first, then newest first; words match the id or the name in any order.
        string[] Found(string search) =>
            [.. call.Options.Where(option => call.Filter(search, option)).Select(option => option.Value)];
        Assert.Equal(["anthropic/claude-sonnet-5"], Found("Sonnet claude"));
        Assert.Equal(["openai/gpt-6-luna-fast"], Found("luna openai"));
        Assert.Equal(4, Found("").Length);
        Assert.Equal("anthropic/claude-sonnet-5", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
    }

    [Fact]
    public async Task Writes_the_default_model_when_the_listing_cannot_be_read_and_leaves_the_directory_untouched_when_the_picker_is_cancelled()
    {
        Prompts.NextSelect("vercel");
        Prompts.NextConfirm(true);
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Ci = "none" })).ExitCode);
        Assert.Empty(Prompts.AutocompleteCalls);
        Assert.Contains(
            "Could not load the Vercel AI Gateway models (offline); using openai/gpt-6-luna-fast",
            Output,
            StringComparison.Ordinal
        );
        Assert.Equal("openai/gpt-6-luna-fast", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);

        Directory.Delete(Dir, recursive: true);
        Directory.CreateDirectory(Dir);
        var handler = Serve(
            ("https://ai-gateway.vercel.sh/v1/models", new { data = new[] { new { id = "openai/gpt-6-luna-fast" } } })
        );
        Prompts.NextSelect("vercel");
        Prompts.NextAutocomplete(null);
        var outcome = await RunInitAsync(new InitOptions { Ci = "none", ModelsHandler = handler });
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Cancelled, outcome.Result);
        Assert.Empty(Directory.GetFileSystemEntries(Dir));
    }

    [Fact]
    public async Task Refuses_a_gateway_id_it_does_not_know()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            RunInitAsync(new InitOptions { Yes = true, Gateway = "vercle" })
        );
        Assert.Contains("Unknown gateway vercle; one of vercel, ", error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(Dir));
    }

    [Fact]
    public async Task Reads_nothing_over_the_network_under_yes()
    {
        var handler = new ServedHandler();
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Yes = true, ModelsHandler = handler })).ExitCode);
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task Writes_a_model_that_spells_a_placeholder_as_text()
    {
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Gateway = "openai-compatible",
                Model = "a{endpoint}b",
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("a{endpoint}b", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
    }

    [Fact]
    public async Task Writes_model_without_asking_or_listing()
    {
        var handler = new ServedHandler();
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Gateway = "openrouter",
                Model = "vendor/it's",
                ModelsHandler = handler,
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(0, handler.Requests);
        Assert.Equal("vendor/it's", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
    }
}
