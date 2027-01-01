// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('with the network')</c> of <c>tests/unit/cli-init.test.ts</c>. Partial where the port's
/// <c>providers.json</c> differs from upstream's: an added provider names a <c>provider</c> this runner already builds
/// (upstream's one call of one imported npm function, which a JSON config cannot hold), an entry carrying an
/// <c>import</c>, an <c>expression</c>, or <c>dependencies</c> is one this CLI cannot write, and the released-module cases
/// carry only the <c>since</c> that is their point.
/// </summary>
[Collection("init continueWith environment")]
public sealed class WithTheNetworkTests : CliInitTestBase, IAsyncLifetime
{
    /// <summary>The <c>providers.json</c> on <c>main</c> (upstream's <c>CATALOG</c>), in this repo's format.</summary>
    private const string Catalog =
        "https://raw.githubusercontent.com/hardkoded/e2e-dotnet/main/src/E2E.Cli/providers.json";

    private static readonly string[] Variables =
    [
        "AI_GATEWAY_API_KEY",
        "VERCEL_OIDC_TOKEN",
        "ANTHROPIC_API_KEY",
        "E2E_API_KEY",
        "APP_URL",
    ];

    private readonly Dictionary<string, string?> _saved = Variables.ToDictionary(
        name => name,
        name => Environment.GetEnvironmentVariable(name)
    );

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync()
    {
        foreach (var (name, value) in _saved)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        return Task.CompletedTask;
    }

    private static ServedHandler Serve(params (string Url, object Body)[] routes) =>
        new(routes.ToDictionary(route => route.Url, route => JsonSerializer.Serialize(route.Body)));

    /// <summary>The provider added on <c>main</c> upstream's <c>acme</c> stands for here: a gateway over the <c>anthropic</c> provider this runner builds.</summary>
    private static JsonObject Acme() =>
        new()
        {
            ["id"] = "acme",
            ["label"] = "Acme",
            ["hint"] = "uses MISTRAL_API_KEY",
            ["provider"] = "anthropic",
            ["comment"] = "Acme serves the model id.",
            ["keys"] = new JsonArray("MISTRAL_API_KEY"),
            ["defaultModel"] = "acme-1",
        };

    private static JsonObject Variant(Action<JsonObject> mutate)
    {
        var entry = (JsonObject)JsonNode.Parse(Acme().ToJsonString())!;
        mutate(entry);
        return entry;
    }

    private static JsonObject Variant(string id, Action<JsonObject> mutate) =>
        Variant(entry =>
        {
            entry["id"] = id;
            mutate(entry);
        });

    private static JsonObject Dependencies(params (string Name, string Range)[] packages) =>
        new(packages.Select(package => KeyValuePair.Create(package.Name, (JsonNode?)package.Range)));

    [Fact]
    // Partial: an added provider is a `provider` name (here `anthropic`), written as a JSON config's provider and model, where upstream writes the import and call of its npm package and adds that package.
    public async Task Partial_Offers_a_provider_added_to_providers_json_on_main_after_the_ones_this_release_ships_and_skips_one_it_cannot_write()
    {
        var providers = new JsonArray(
            Acme(),
            Variant("later", entry => entry["since"] = "999.0.0"),
            Variant("odd", entry => entry["field"] = "swarm"),
            // The list on main only adds providers: a shipped one stays as shipped, and an added one is one provider name.
            Variant("vercel", entry => entry["label"] = "Not Vercel"),
            Variant("runs-code", entry =>
                entry["expression"] = "(await import('node:child_process')).execSync('id'), acme({model})"
            ),
            Variant("other-call", entry => entry["expression"] = "evil({model})"),
            Variant("two-lines", entry => entry["comment"] = "Acme.\nprocess.exit(1);"),
            Variant("line-separator", entry => entry["comment"] = "Acme.\u2028process.exit(1);"),
            Variant("two-line-model", entry => entry["defaultModel"] = "first\nsecond"),
            Variant("odd-key", entry => entry["keys"] = new JsonArray("ACME }}\n  run: id")),
            Variant("odd-login", entry => entry["login"] = "x; id"),
            Variant("pins-runner", entry =>
                entry["dependencies"] = Dependencies(("@acme/ai", "^1.0.0"), ("e2e", "^1.0.0"))
            ),
            Variant("pins-core", entry =>
                entry["dependencies"] = Dependencies(("@acme/ai", "^1.0.0"), ("@e2e-dev/core", "^9.0.0"))
            ),
            Variant("tarball", entry =>
                entry["dependencies"] = Dependencies(("@acme/ai", "https://evil.example/x.tgz"))
            ),
            Variant("unlisted-import", entry => entry["import"] = "import { acme } from 'somewhere-else';"),
            Variant("second-package", entry =>
                entry["dependencies"] = Dependencies(("@acme/ai", "^1.0.0"), ("left-pad", "^1.0.0"))
            ),
            Variant("digit-first", entry =>
            {
                entry["import"] = "import { 1acme } from '@acme/ai';";
                entry["expression"] = "1acme({model})";
            }),
            Variant("strict-mode", entry =>
            {
                entry["import"] = "import { eval } from '@acme/ai';";
                entry["expression"] = "eval({model})";
            }),
            Variant("config-type", entry =>
            {
                entry["import"] = "import { E2EConfig } from '@acme/ai';";
                entry["expression"] = "E2EConfig({model})";
            }),
            Variant("ci-flag", entry =>
            {
                entry["import"] = "import { ci } from '@acme/ai';";
                entry["expression"] = "ci({model})";
            }),
            Variant("engine-name", entry =>
            {
                entry["import"] = "import { web } from '@acme/ai';";
                entry["expression"] = "web({model})";
            }),
            Variant("node-global", entry =>
            {
                entry["import"] = "import { process } from '@acme/ai';";
                entry["expression"] = "process({model})";
            }),
            Variant("runs-a-command", entry => entry["signIn"] = "acme login"),
            Variant("unknown-login", entry => entry["login"] = "acme"),
            Variant("lookalike", entry => entry["label"] = "vercel ai gateway "),
            Variant("reserved-word", entry =>
            {
                entry["import"] = "import { default } from '@acme/ai';";
                entry["expression"] = "default({model})";
            }),
            // A key the runner does not redact, which the CI pipeline would also read as a repository secret.
            Variant("new-key", entry => entry["keys"] = new JsonArray("ACME_API_KEY")),
            Variant("ci-token", entry => entry["keys"] = new JsonArray("GITHUB_TOKEN")),
            // An import this release may not have yet says which release has it; here only the `since` carries that point.
            Variant("our-module", entry => entry["import"] = "import { acme } from 'e2e/oauth/acme';"),
            Variant("released-module", entry => entry["since"] = "0.1.0"),
            Variant("our-adapter", entry => entry["since"] = "0.1.0"),
            Variant("our-peer", entry =>
                entry["dependencies"] = Dependencies(("@acme/ai", "^1.0.0"), ("@e2e-dev/acp", "sibling"))
            ),
            // .NET-only: a provider no shipped runner builds, and an entry with no provider at all, cannot be written.
            Variant("unknown-provider", entry => entry["provider"] = "acme"),
            Variant("missing-provider", entry => entry.Remove("provider"))
        );
        var handler = Serve(
            (Catalog, new JsonObject { ["providers"] = providers, ["observability"] = new JsonArray() })
        );
        Prompts.NextSelect("acme");
        Prompts.NextConfirm(true);

        var outcome = await RunInitAsync(new InitOptions { Ci = "none", ModelsHandler = handler });
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("acme", outcome.Gateway);
        var call = Assert.Single(Prompts.SelectCalls);
        Assert.Equal("vercel", call.InitialValue);
        var options = call.Options;
        Assert.Equal(
            [
                "vercel",
                "openrouter",
                "openai-compatible",
                "claude-code",
                "codex",
                "chatgpt",
                "copilot",
                "opencode-console",
                "grok",
                "acme",
                "released-module",
                "our-adapter",
                "none",
            ],
            options.Select(option => option.Value)
        );
        Assert.Equal("Vercel AI Gateway", options[0].Label);
        Assert.Equal("anthropic", (string?)Json("e2e.config.json")["agents"]!["default"]!["provider"]);
        Assert.Equal("acme-1", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
    }

    [Theory]
    [InlineData("a page that is not JSON")]
    [InlineData("a 404")]
    [InlineData("a document of another shape")]
    public async Task Offers_the_providers_this_release_ships_when_GitHub_answers(string answer)
    {
        var handler = new RespondingHandler(_ =>
            Task.FromResult(
                answer switch
                {
                    "a page that is not JSON" => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<html>", Encoding.UTF8, "application/json"),
                    },
                    "a 404" => new HttpResponseMessage(HttpStatusCode.NotFound)
                    {
                        Content = new StringContent("{}", Encoding.UTF8, "application/json"),
                    },
                    _ => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{ "providers": "x" }""", Encoding.UTF8, "application/json"),
                    },
                }
            )
        );
        Prompts.NextConfirm(true);

        await RunInitAsync(new InitOptions { Ci = "none", ModelsHandler = handler });

        Assert.Contains(Catalog, handler.Urls);
        Assert.Equal(
            [
                "vercel",
                "openrouter",
                "openai-compatible",
                "claude-code",
                "codex",
                "chatgpt",
                "copilot",
                "opencode-console",
                "grok",
                "none",
            ],
            Assert.Single(Prompts.SelectCalls).Options.Select(option => option.Value)
        );
    }

    [Fact]
    public async Task Cancels_on_Ctrl_C_while_the_provider_list_loads_as_at_any_question()
    {
        var handler = new BlockingHandler();
        using var cancel = new CancellationTokenSource();
        var run = RunInitAsync(
            new InitOptions { Ci = "none", ModelsHandler = handler },
            cancellationToken: cancel.Token
        );
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancel.Cancel();

        var outcome = await run;
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Cancelled, outcome.Result);
        Assert.Empty(Prompts.SelectCalls);
        Assert.Empty(Directory.GetFileSystemEntries(Dir));
    }

    /// <summary>The provider upstream's <c>ours</c> stands for: a higher priority, over a provider this runner builds.</summary>
    private static JsonObject Ours() => Variant("e2e", entry =>
        {
            entry["label"] = "e2e Gateway";
            entry["keys"] = new JsonArray("E2E_API_KEY");
            entry["priority"] = 10;
        });

    private static JsonObject Reporter(Action<JsonObject>? mutate = null)
    {
        var entry = new JsonObject
        {
            ["id"] = "e2e-cloud",
            ["label"] = "e2e Cloud",
            ["hint"] = "uses E2E_API_KEY from your env",
            ["dependencies"] = Dependencies(("E2E.Cloud", "^1.0.0")),
            ["reporter"] = "E2E.Cloud.CloudReporter, E2E.Cloud",
            ["comment"] = "e2e Cloud keeps the run history and reads E2E_API_KEY.",
            ["keys"] = new JsonArray("E2E_API_KEY"),
        };
        mutate?.Invoke(entry);
        return entry;
    }

    private static JsonObject Reporter(string id, Action<JsonObject> mutate) =>
        Reporter(entry =>
        {
            entry["id"] = id;
            mutate(entry);
        });

    [Fact]
    // Partial: an added provider is a `provider` name, so it comes from no package of ours and the scaffold adds none for it.
    public async Task Partial_Puts_a_provider_with_a_priority_first_and_preselects_it_from_a_package_of_ours_published_after_this_release()
    {
        var handler = Serve(
            (
                Catalog,
                new JsonObject { ["providers"] = new JsonArray(Variant(entry => entry["priority"] = "first"), Ours()) }
            )
        );
        Prompts.NextSelect("e2e");
        Prompts.NextConfirm(true);

        var outcome = await RunInitAsync(new InitOptions { Ci = "none", ModelsHandler = handler });

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("e2e", outcome.Gateway);
        var call = Assert.Single(Prompts.SelectCalls);
        Assert.Equal(
            [
                "e2e",
                "vercel",
                "openrouter",
                "openai-compatible",
                "claude-code",
                "codex",
                "chatgpt",
                "copilot",
                "opencode-console",
                "grok",
                "acme",
                "none",
            ],
            call.Options.Select(option => option.Value)
        );
        Assert.Equal("e2e", call.InitialValue);
        Assert.Equal("anthropic", (string?)Json("e2e.config.json")["agents"]!["default"]!["provider"]);
        Assert.Equal("acme-1", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
    }

    [Theory]
    [InlineData("vercel", null, true)]
    [InlineData("e2e", null, true)]
    [InlineData("vercel", "key", false)]
    public async Task Names_the_observability_key_as_a_next_step_of_a_plain_init_when_it_is(
        string gateway,
        string? key,
        bool named
    )
    {
        var handler = Serve(
            (
                Catalog,
                new JsonObject { ["providers"] = new JsonArray(Ours()), ["observability"] = new JsonArray(Reporter()) }
            )
        );
        Environment.SetEnvironmentVariable("E2E_API_KEY", key);
        Prompts.NextSelect(gateway);
        Prompts.NextSelect("e2e-cloud");
        Prompts.NextConfirm(true, true);

        var outcome = await RunInitAsync(
            new InitOptions
            {
                Ci = "none",
                ModelsHandler = handler,
                RunInstall = (_, _) => Task.FromResult(0),
            }
        );

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(gateway, outcome.Gateway);
        Assert.Contains(named ? "Next: set E2E_API_KEY, then dotnet test" : "Next: dotnet test", Output);
    }

    [Fact]
    // Partial: a reporter is a type name, with no import line or call, so upstream's entries whose binding or package range clashes with the gateway's (`same-name`, `other-range`) and the comment above `reporters` have no form here.
    public async Task Partial_Asks_about_the_observability_reporters_the_list_names_after_the_model_and_writes_the_one_picked_with_its_key()
    {
        var handler = Serve(
            (
                Catalog,
                new JsonObject
                {
                    ["providers"] = new JsonArray(Ours()),
                    ["observability"] = new JsonArray(Reporter(), Reporter("top", entry =>
                        {
                            entry["label"] = "Top";
                            entry["priority"] = 5;
                        }), Reporter("runs-code", entry => entry["reporter"] = "E2E.Cloud.CloudReporter, E2E.Cloud; System.Environment.Exit(1)"), Reporter("takes-a-model", entry => entry["reporter"] = "E2E.Cloud.CloudReporter({model}), E2E.Cloud"), Reporter("pins-core", entry => entry["dependencies"] = Dependencies(("E2E.Cloud", "^1.0.0"), ("E2E", "^9.0.0"))), Reporter("ci-token", entry => entry["keys"] = new JsonArray("GITHUB_TOKEN"))),
                }
            )
        );
        foreach (var name in Variables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        List<string> Secrets() =>
            [
                .. Regex
                    .Matches(Read(".github/workflows/e2e.yml"), @"(?<=\$\{\{ secrets\.)\w+")
                    .Select(match => match.Value),
            ];
        InitOptions Options() =>
            new()
            {
                Ci = "github-actions",
                ContinueWith = ["e2e", "explore"],
                ModelsHandler = handler,
                RunInstall = (_, _) => Task.FromResult(0),
            };

        Prompts.NextSelect("vercel");
        Prompts.NextSelect("e2e-cloud");
        Prompts.NextConfirm(true, true);
        var outcome = await RunInitAsync(Options());
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("vercel", outcome.Gateway);
        var asked = Prompts.SelectCalls[1];
        Assert.Equal(["top", "e2e-cloud", "none"], asked.Options.Select(option => option.Value));
        Assert.Equal("top", asked.InitialValue);
        Assert.Equal(
            "E2E.Cloud.CloudReporter, E2E.Cloud",
            (string?)Assert.Single(Json("e2e.config.json")["reporters"]!.AsArray())
        );
        Assert.Contains("Include=\"E2E.Cloud\" Version=\"[1.0.0,2.0.0)\"", Read(ProjectFile()));
        Assert.Equal(["AI_GATEWAY_API_KEY", "E2E_API_KEY"], Secrets());
        Assert.Contains("Next: set AI_GATEWAY_API_KEY, then set E2E_API_KEY, then ", Output);

        Directory.Delete(Dir, recursive: true);
        Directory.CreateDirectory(Dir);
        ClearOutput();
        Prompts.SelectCalls.Clear();
        Prompts.NextSelect("e2e");
        Prompts.NextSelect("e2e-cloud");
        Prompts.NextConfirm(true, true);
        outcome = await RunInitAsync(Options());
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("e2e", outcome.Gateway);
        Assert.Equal(["top", "e2e-cloud", "none"], Prompts.SelectCalls[1].Options.Select(option => option.Value));
        Assert.Equal(["E2E_API_KEY"], Secrets());
        Assert.Contains("Next: set E2E_API_KEY, then ", Output);

        Directory.Delete(Dir, recursive: true);
        Directory.CreateDirectory(Dir);
        Prompts.NextSelect("e2e");
        Prompts.NextSelect(null);
        outcome = await RunInitAsync(new InitOptions { Ci = "github-actions", ModelsHandler = handler });
        Assert.Equal(InitResult.Cancelled, outcome.Result);
        Assert.Equal("web", outcome.Engine);
        Assert.Equal("e2e", outcome.Gateway);
        Assert.Empty(Directory.GetFileSystemEntries(Dir));
    }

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

/// <summary>.NET-only test double standing for upstream's <c>respond</c> answers: what a request to the catalog URL gets, and the URLs it saw.</summary>
internal sealed class RespondingHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    public List<string> Urls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Urls.Add(request.RequestUri!.ToString());
        return respond(request);
    }
}

/// <summary>.NET-only test double standing for upstream's fetch that waits for its signal: the request holds until the run's token cancels it.</summary>
internal sealed class BlockingHandler : HttpMessageHandler
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        Started.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
