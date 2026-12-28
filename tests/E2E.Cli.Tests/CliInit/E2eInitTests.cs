// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace E2E.Cli.Tests.CliInit;

/// <summary>
/// Upstream's <c>describe('e2e init')</c> of <c>tests/unit/cli-init.test.ts</c>. The port runs one target, has no
/// <c>continueWith</c>, no package manager to detect, and no <c>package.json</c> <c>type</c>, so the <c>it</c>s that exist
/// to check those are not ported: "writes one target and one example file per engine when both are selected", "with
/// continueWith" (three <c>it</c>s), the package.json <c>type</c> <c>it.each</c> (three), "uses pnpm when selected by the
/// %s", the <c>it.each</c> over four config file names (the port has one, <c>e2e.config.json</c>, which
/// <see cref="Partial_Never_overwrites_an_existing_e2e_config_json"/> covers), and "is idempotent with both engines and
/// adds no engine-less example beside theirs". "Writes a $gateway subscription model and names the sign-in as the next
/// step" is <see cref="Partial_Writes_a_subscription_model_and_names_the_sign_in_as_the_next_step"/>. Not ported: "adds
/// only the packages of the executor an existing config imports, without the AI SDK (%s)" and "adds the provider
/// packages of a gateway module an existing config loads through %s", which read a TypeScript config's imports to add
/// npm packages; a JSON config names a provider this runner builds, and a re-run adds only the runner's and the
/// framework's packages.
/// </summary>
[Collection("init continueWith environment")]
public sealed partial class E2eInitTests : CliInitTestBase
{
    /// <summary>Sets environment variables for a test and puts them back.</summary>
    private sealed class EnvironmentVariables : IDisposable
    {
        private readonly Dictionary<string, string?> _saved = [];

        public EnvironmentVariables(params (string Name, string? Value)[] variables)
        {
            foreach (var (name, value) in variables)
            {
                _saved[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public void Dispose()
        {
            foreach (var (name, value) in _saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    private static readonly string[] BothMcpFiles = [".mcp.json", ".cursor/mcp.json"];

    [GeneratedRegex(@"\A---\r?\nname: e2e-dotnet\r?\n")]
    private static partial Regex SkillFrontmatter();

    [Fact]
    // Partial: the config is JSON with a provider id and the MCP entry runs the installed tool; the project is a .csproj with E2E and its adapter.
    public async Task Partial_Adds_the_runner_Playwright_and_AI_with_yes_and_does_not_install_or_prompt()
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        RunInstall = (_, _) => throw new InvalidOperationException("restore must not run"),
                    }
                )
            ).ExitCode
        );
        var project = XDocument.Parse(Read(ProjectFile()));
        var range = Versions.DependencyRange(Versions.RunnerVersion);
        Assert.Equal(
            [
                new KeyValuePair<string, string>("Microsoft.NET.Test.Sdk", "17.14.1"),
                new KeyValuePair<string, string>("NUnit", "5.0.0"),
                new KeyValuePair<string, string>("NUnit3TestAdapter", "6.3.0"),
                new KeyValuePair<string, string>("E2E", range),
                new KeyValuePair<string, string>("E2E.NUnit", range),
            ],
            project
                .Descendants("PackageReference")
                .Select(reference => new KeyValuePair<string, string>(
                    (string)reference.Attribute("Include")!,
                    (string)reference.Attribute("Version")!
                ))
        );
        Assert.Equal("net10.0", project.Descendants("TargetFramework").Single().Value);
        Assert.Equal("false", project.Descendants("IsPackable").Single().Value);
        var example = Read("ExampleTests.cs");
        Assert.Contains("// With the model key in the environment, uncomment:", example, StringComparison.Ordinal);
        Assert.Contains("public async Task App_opens()", example, StringComparison.Ordinal);
        Assert.Contains("await Screen.NavigateAsync(\"/\");", example, StringComparison.Ordinal);
        Assert.Contains(
            "await Expect.That(Screen.Members<WebScreenMembers>().Locator(\"body\")).ToBeVisibleAsync();",
            example,
            StringComparison.Ordinal
        );
        Assert.Contains("// public async Task The_agent_drives_a_flow()", example, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpClient", example, StringComparison.Ordinal);
        Assert.Contains(".e2e/cache/", Read(".gitignore"), StringComparison.Ordinal);
        Assert.Empty(Prompts.ConfirmCalls);
        Assert.Empty(Prompts.SelectCalls);
        Assert.Empty(Prompts.MultiSelectCalls);
        var config = Json("e2e.config.json");
        Assert.Equal("gateway", (string?)config["agents"]!["default"]!["provider"]);
        Assert.Equal("openai/gpt-6-luna-fast", (string?)config["agents"]!["default"]!["model"]);
        Assert.Equal(
            "You are a thorough QA agent. Verify every outcome.",
            (string?)config["agents"]!["default"]!["system"]
        );
        Assert.Equal("web", (string?)config["targets"]![0]!["platform"]);
        Assert.Equal("http://localhost:3000", (string?)config["targets"]![0]!["app"]!["url"]);
        // The config loads: init never writes one the port rejects.
        _ = E2EConfig.Parse(Read("e2e.config.json"), Dir);
        var server = JsonNode.Parse("""{ "mcpServers": { "e2e": { "command": "e2e", "args": ["mcp"] } } }""")!;
        Assert.True(JsonNode.DeepEquals(server, Json(".mcp.json")));
        Assert.True(JsonNode.DeepEquals(server, Json(".cursor/mcp.json")));
        Assert.Contains("[mcp_servers.e2e]", Read(".codex/config.toml"), StringComparison.Ordinal);
        Assert.Contains("command = \"e2e\"", Read(".codex/config.toml"), StringComparison.Ordinal);
        Assert.Contains("trusted projects", Output, StringComparison.Ordinal);
        Assert.Contains(".e2e/results/", Read(".gitignore"), StringComparison.Ordinal);
        Assert.Contains(".e2e/cache/", Read(".gitignore"), StringComparison.Ordinal);
        Assert.Contains(".e2e/report.json", Read(".gitignore"), StringComparison.Ordinal);
        Assert.Matches(SkillFrontmatter(), Read(".agents/skills/e2e-dotnet/SKILL.md"));
        Assert.Contains(
            "# Setting up e2e for .NET",
            Read(".claude/skills/e2e-dotnet/references/setup.md"),
            StringComparison.Ordinal
        );
        Assert.Contains("Next: dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the outcome has no example and install fields, and no ready flag.
    public async Task Partial_Hands_back_what_yes_chose_then_that_a_second_run_had_nothing_to_do()
    {
        Assert.Equal(
            new InitRunOutcome(0, InitResult.Scaffolded, true, false, "web", "vercel", true, true, null, false, "none"),
            await RunInitAsync()
        );
        var second = await RunInitAsync();
        Assert.Equal(0, second.ExitCode);
        Assert.Equal(InitResult.AlreadyInitialized, second.Result);
        Assert.True(second.ExistingConfig);
        Assert.Null(second.Engine);
        Assert.Null(second.Gateway);
    }

    [Fact]
    // Partial: the port has no package.json to fail on, so the second run that cannot start is a skill-less installation.
    public async Task Partial_Hands_back_a_run_that_could_not_start()
    {
        Assert.Equal(InitResult.NotInteractive, (await RunInitAsync(new InitOptions { Interactive = false })).Result);
        Assert.Equal(2, (await RunInitAsync(new InitOptions { Interactive = false })).ExitCode);
        var outcome = await RunInitAsync(new InitOptions { Yes = true, ReadSkillFiles = () => [] });
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(InitResult.InvalidProject, outcome.Result);
    }

    [Theory]
    [InlineData("chatgpt", "openai", "chatgpt", "gpt-6-luna")]
    [InlineData("copilot", "github-copilot", "copilot", "claude-sonnet-5")]
    [InlineData("opencode-console", "opencode-console", "opencode-console", "deepseek-v4.1-flash")]
    [InlineData("grok", "spacexsi", "grok", "grok-4")]
    // Partial: the model is a provider id in e2e.config.json, with no import line and no SDK packages.
    public async Task Partial_Writes_a_subscription_model_and_names_the_sign_in_as_the_next_step(
        string gateway,
        string login,
        string provider,
        string model
    )
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Engines = ["web"],
                        Gateway = gateway,
                    }
                )
            ).ExitCode
        );
        var agent = Json("e2e.config.json")["agents"]!["default"]!;
        Assert.Equal(provider, (string?)agent["provider"]);
        Assert.Equal(model, (string?)agent["model"]);
        Assert.Contains("e2e login " + login + ", then", Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("claude-code", "claude-agent-acp", "ANTHROPIC_API_KEY", "claude")]
    [InlineData("codex", "codex-acp", "OPENAI_API_KEY", "codex login")]
    // Partial: the config names the executor as a string, and the project references E2E.Acp where upstream lists @e2e-dev/acp; the adapter is an npm package to install.
    public async Task Partial_Writes_a_coding_agent_as_the_executor_without_the_AI_SDK_or_a_key_to_set_first(
        string gateway,
        string adapter,
        string key,
        string signIn
    )
    {
        // An empty key signs nobody in.
        using var env = new EnvironmentVariables(
            ("ANTHROPIC_API_KEY", ""),
            ("OPENAI_API_KEY", ""),
            ("CODEX_API_KEY", "")
        );
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Engines = ["web"],
                        Gateway = gateway,
                        Model = "sonnet",
                        ContinueWith = ["e2e", "explore"],
                    }
                )
            ).ExitCode
        );
        var agent = Json("e2e.config.json")["agents"]!["default"]!.AsObject();
        Assert.Equal(gateway, (string?)agent["executor"]);
        // The config refuses the built-in agent's `system` beside an executor.
        Assert.Equal(["executor"], agent.Select(property => property.Key));
        Assert.Contains("E2E.Acp", Read(ProjectFile()), StringComparison.Ordinal);
        Assert.Contains("Ignoring --model", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("set " + key + ",", Output, StringComparison.Ordinal);
        Assert.Contains(
            "npm install -D @agentclientprotocol/" + adapter + ", then " + signIn + " to sign in, then ",
            Output,
            StringComparison.Ordinal
        );
        // The agent's config parses, and its executor is the preset the name stands for.
        Assert.Equal(
            gateway,
            E2EConfig.Parse(Read("e2e.config.json"), Path.GetTempPath()).Agents["default"].ExecutorPreset
        );
    }

    [Fact]
    // Partial: the config is JSON, so the model is a provider id and the target a platform, and the mobile platform is the host's.
    public async Task Partial_Takes_every_answer_from_flags_under_yes_and_writes_only_the_chosen_locations()
    {
        var restored = new List<string>();
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["mobile"],
                Gateway = "openrouter",
                Skills = [".agents/skills"],
                Mcp = [".mcp.json"],
                Install = true,
                RunInstall = (directory, _) =>
                {
                    restored.Add(directory);
                    return Task.FromResult(0);
                },
            }
        );
        Assert.Equal(
            new InitRunOutcome(
                0,
                InitResult.Scaffolded,
                true,
                false,
                "mobile",
                "openrouter",
                true,
                true,
                null,
                true,
                "none"
            ),
            outcome
        );
        Assert.Empty(Prompts.SelectCalls);
        Assert.Empty(Prompts.MultiSelectCalls);
        Assert.Empty(Prompts.ConfirmCalls);
        Assert.Equal([Dir], restored);
        Assert.Contains("E2E.Mobile.NUnit", Read(ProjectFile()), StringComparison.Ordinal);
        var config = Json("e2e.config.json");
        Assert.Equal("mobile", Engines.GetEnginePresets().First(preset => preset.Id == "mobile").Id);
        Assert.Contains((string?)config["targets"]![0]!["platform"], new[] { "ios", "android" });
        Assert.Equal("openrouter", (string?)config["agents"]!["default"]!["provider"]);
        Assert.True(Exists(".agents/skills/e2e-dotnet/SKILL.md"));
        Assert.False(Exists(".claude"));
        Assert.True(Exists(".mcp.json"));
        Assert.False(Exists(".cursor"));
    }

    [Fact]
    // Partial: the project has no ai package to leave out, and the config is JSON.
    public async Task Partial_Writes_no_model_skill_or_MCP_config_when_each_flag_says_none()
    {
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["web"],
                Gateway = "none",
                Skills = [],
                Mcp = [],
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("web", outcome.Engine);
        Assert.Equal("none", outcome.Gateway);
        Assert.False(outcome.Skill);
        Assert.False(outcome.Mcp);
        Assert.Null(Json("e2e.config.json")["agents"]);
        Assert.Equal(
            new[] { ".gitignore", "e2e.config.json", "ExampleTests.cs", ProjectFile() }.Order(StringComparer.Ordinal),
            Directory.EnumerateFileSystemEntries(Dir).Select(Path.GetFileName).Order(StringComparer.Ordinal)
        );
        Assert.Contains("Skipped the agent skill", Output, StringComparison.Ordinal);
        Assert.Contains("Skipped the MCP server", Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" https://llm.example/v1 ", "https://llm.example/v1")]
    [InlineData(null, "http://127.0.0.1:11434/v1")]
    public async Task Writes_the_endpoint_of_an_OpenAI_compatible_gateway_under_yes_else_the_local_placeholder(
        string? endpoint,
        string written
    )
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Gateway = "openai-compatible",
                        Endpoint = endpoint,
                    }
                )
            ).ExitCode
        );
        Assert.Equal(written, (string?)Json("e2e.config.json")["agents"]!["default"]!["baseUrl"]);
        _ = E2EConfig.Parse(Read("e2e.config.json"), Dir);
    }

    [Fact]
    public async Task Warns_that_engine_and_gateway_flags_do_not_apply_to_an_existing_config()
    {
        await File.WriteAllTextAsync(Path_("e2e.config.json"), "{}\n");
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["mobile"],
                Gateway = "openrouter",
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Null(outcome.Engine);
        Assert.Null(outcome.Gateway);
        Assert.Equal("{}\n", Read("e2e.config.json"));
        Assert.Contains(
            "Ignoring --engine, --gateway: e2e.config.json exists, and these apply to a new config only",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Installs_the_skill_exactly_where_skills_says_on_a_re_run_leaving_earlier_locations_untouched()
    {
        WriteCopy(".agents/skills", "stale");
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Skills = [".claude/skills"],
                        Mcp = [],
                    }
                )
            ).ExitCode
        );
        Assert.Equal(BundledSkillMd(), Read(".claude/skills/e2e-dotnet/SKILL.md"));
        Assert.False(IsLink(Path_(".claude/skills/e2e-dotnet")));
        Assert.Equal("stale", Read(".agents/skills/e2e-dotnet/SKILL.md"));
    }

    [Fact]
    // Partial: the flags have no --install, so they answer every question but that one.
    public async Task Partial_Refuses_to_run_without_a_terminal_and_without_yes_even_when_flags_answer_every_question()
    {
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Interactive = false,
                Engines = ["web"],
                Gateway = "none",
                Skills = [],
                Mcp = [],
            }
        );
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(InitResult.NotInteractive, outcome.Result);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
        Assert.Empty(Prompts.ConfirmCalls);
        Assert.Contains("needs an interactive terminal", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the port has no installation, so the defaults the message names are the engine and the gateway.
    public async Task Partial_Refuses_to_prompt_without_a_terminal_and_names_yes()
    {
        Assert.Equal(2, (await RunInitAsync(new InitOptions { Interactive = false })).ExitCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
        Assert.Empty(Prompts.SelectCalls);
        Assert.Empty(Prompts.ConfirmCalls);
        Assert.Contains("needs an interactive terminal", Output, StringComparison.Ordinal);
        Assert.Contains(
            "pass --yes to accept the defaults (the web engine, the Vercel AI Gateway) or --yes with flags such as --engine for other answers",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Validates_the_endpoint_the_way_config_resolution_will()
    {
        Prompts.Engines = ["web"];
        Prompts.NextSelect("openai-compatible");
        Prompts.NextConfirm(true);
        Assert.Equal(0, (await RunInitAsync(new InitOptions())).ExitCode);
        var validate = Prompts.TextCalls[0].Validate;
        Assert.Contains("Enter the base URL", validate(null), StringComparison.Ordinal);
        Assert.Contains("Enter the base URL", validate("   "), StringComparison.Ordinal);
        Assert.Contains("Not a URL", validate("not a url"), StringComparison.Ordinal);
        Assert.Contains("HTTPS", validate("http://llm.example/v1"), StringComparison.Ordinal);
        Assert.Null(validate("http://localhost:11434/v1"));
        Assert.Null(validate("https://llm.example/v1"));
    }

    [Fact]
    // Partial: the config is JSON with a provider id, and the gateway question does not say it adds AI SDK v7.
    public async Task Partial_Accepts_interactive_selections_and_installs_once_after_writing_all_files()
    {
        Prompts.Engines = ["web"];
        Prompts.NextSelect("vercel");
        Prompts.NextConfirm(true, true);
        var restored = new List<string>();
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Ci = "none",
                RunInstall = (directory, _) =>
                {
                    // Everything is written before the restore starts.
                    Assert.Contains("E2E.NUnit", Read(ProjectFile()), StringComparison.Ordinal);
                    Assert.True(File.Exists(Path_("ExampleTests.cs")));
                    Assert.NotNull(Json("e2e.config.json")["agents"]);
                    restored.Add(directory);
                    return Task.FromResult(0);
                },
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        var gateway = Assert.Single(Prompts.SelectCalls);
        Assert.Contains("Which model gateway", gateway.Message, StringComparison.Ordinal);
        Assert.Equal("vercel", gateway.InitialValue);
        Assert.Equal(
            [
                new ConfirmCall("Apply these changes?", true),
                new ConfirmCall("Install dependencies with dotnet restore?", true),
            ],
            Prompts.ConfirmCalls
        );
        Assert.Equal([Dir], restored);
        Assert.Equal("gateway", (string?)Json("e2e.config.json")["agents"]!["default"]!["provider"]);
        Assert.Contains("Next: dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the references are PackageReference items, and the config is JSON.
    public async Task Partial_Writes_the_selected_dependencies_when_installation_is_declined()
    {
        Prompts.Engines = ["web"];
        Prompts.NextSelect("vercel");
        Prompts.NextConfirm(true, false);
        var outcome = await RunInitAsync(
            new InitOptions { RunInstall = (_, _) => throw new InvalidOperationException("restore must not run") }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.False(outcome.Install);
        Assert.Contains("Include=\"E2E\"", Read(ProjectFile()), StringComparison.Ordinal);
        Assert.Contains("Next: dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the restore is a seam, so the failure is an exit code the test returns, and the Next line is not printed.
    public async Task Partial_Keeps_the_scaffold_and_returns_a_failure_when_installation_fails()
    {
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Install = true,
                RunInstall = (_, _) => Task.FromResult(1),
            }
        );
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(InitResult.InstallFailed, outcome.Result);
        Assert.True(outcome.Install);
        Assert.True(File.Exists(Path_("e2e.config.json")));
        Assert.True(File.Exists(Path_(ProjectFile())));
        Assert.Contains("retry with dotnet restore", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Next:", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the port has no install question and no AI SDK in its gateway question.
    public async Task Partial_Offers_every_gateway_and_none_and_asks_an_OpenAI_compatible_endpoint_for_its_URL()
    {
        Prompts.Engines = ["web"];
        Prompts.NextSelect("openai-compatible");
        Prompts.NextText(" http://127.0.0.1:11434/v1 ");
        Prompts.NextConfirm(true);
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Ci = "none" })).ExitCode);
        var gateway = Assert.Single(Prompts.SelectCalls);
        Assert.Contains("Which model gateway", gateway.Message, StringComparison.Ordinal);
        Assert.Equal("vercel", gateway.InitialValue);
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
            gateway.Options.Select(option => option.Value)
        );
        Assert.Equal("Vercel AI Gateway", gateway.Options[0].Label);
        Assert.Equal("http://127.0.0.1:11434/v1", Assert.Single(Prompts.TextCalls).Placeholder);
        var agent = Json("e2e.config.json")["agents"]!["default"]!;
        Assert.Equal("openai-compatible", (string?)agent["provider"]);
        Assert.Equal("http://127.0.0.1:11434/v1", (string?)agent["baseUrl"]);
        Assert.Equal("gpt-6-luna", (string?)agent["model"]);
    }

    [Fact]
    public async Task Asks_only_the_questions_no_flag_answered()
    {
        Prompts.NextSelect("none");
        Prompts.NextConfirm(true);
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Engines = ["web"],
                Skills = [".claude/skills"],
                Mcp = [],
                Ci = "none",
                Install = false,
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("web", outcome.Engine);
        Assert.Equal("none", outcome.Gateway);
        Assert.False(outcome.Install);
        Assert.Contains("Which model gateway", Assert.Single(Prompts.SelectCalls).Message, StringComparison.Ordinal);
        Assert.Empty(Prompts.MultiSelectCalls);
        Assert.Equal("Apply these changes?", Assert.Single(Prompts.ConfirmCalls).Message);
        Assert.True(File.Exists(Path_(".claude/skills/e2e-dotnet/SKILL.md")));
        Assert.False(Exists(".agents"));
    }

    [Fact]
    // Partial: the port has no install question and runs one target, so the third run chooses mobile alone.
    public async Task Partial_Hands_back_the_prompted_choices_a_cancellation_with_what_was_chosen_so_far_and_a_failed_install()
    {
        Prompts.Engines = ["mobile"];
        Prompts.NextSelect("none");
        Prompts.Skills = [".agents/skills"];
        Prompts.Mcp = null;
        Assert.Equal(
            new InitRunOutcome(0, InitResult.Cancelled, false, false, "mobile", "none", true, false),
            await RunInitAsync(new InitOptions())
        );

        Prompts.Engines = ["mobile"];
        Prompts.Mcp = [".mcp.json"];
        Prompts.NextSelect("none");
        Prompts.NextConfirm(true);
        var outcome = await RunInitAsync(new InitOptions());
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(InitResult.Scaffolded, outcome.Result);
        Assert.Equal("mobile", outcome.Engine);
    }

    [Fact]
    // .NET-only: the port runs one target, so the engines question refuses two before anything is written.
    public async Task Refuses_two_engines_from_the_prompt_before_writing_anything()
    {
        Prompts.Engines = ["web", "mobile"];
        var outcome = await RunInitAsync(new InitOptions());
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(InitResult.InvalidProject, outcome.Result);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
        Assert.Contains("the .NET port runs one target; choose one engine", Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("engine")]
    [InlineData("gateway")]
    [InlineData("endpoint")]
    [InlineData("skill")]
    [InlineData("mcp")]
    [InlineData("ci")]
    [InlineData("files")]
    // Partial: the port has no install stage.
    public async Task Partial_Leaves_the_directory_untouched_when_cancelling_at_stage(string stage)
    {
        Prompts.Engines = stage == "engine" ? null : ["web"];
        Prompts.Skills = stage == "skill" ? null : [".agents/skills"];
        Prompts.Mcp = stage == "mcp" ? null : [".mcp.json"];
        Prompts.NextSelect(stage == "gateway" ? null : "openai-compatible");
        Prompts.NextSelect(stage == "ci" ? null : "github-actions");
        Prompts.NextText(stage == "endpoint" ? null : "http://127.0.0.1:11434/v1");
        Prompts.NextConfirm(stage != "files", null);
        Assert.Equal(0, (await RunInitAsync(new InitOptions())).ExitCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
    }

    [Fact]
    public async Task Does_not_create_the_directory_when_cancelling()
    {
        var target = Path_("later");
        Prompts.Engines = null;
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Directory = "later" }, target)).ExitCode);
        Assert.False(Directory.Exists(target));
    }

    [Theory]
    [InlineData(true, "ios", "Settings")]
    [InlineData(false, "android", "com.android.settings")]
    // Partial: the preset is checked by its target entry, since the port writes no example test.
    public void Partial_Defaults_agent_device_to_the_platform_of_the_host(bool darwin, string platform, string app)
    {
        var target = Engines.GetEnginePresets(darwin).First(preset => preset.Id == "mobile").Target();
        Assert.Equal(platform, (string?)target["platform"]);
        Assert.Equal(app, (string?)target["app"]!["bundleId"]);
        Assert.Equal(
            ["web", "mobile", "electron", "desktop"],
            Engines.GetEnginePresets(darwin).Select(preset => preset.Id)
        );
        Assert.Equal(
            [
                ("Web", "Chrome, Firefox, WebKit"),
                ("Mobile", "iOS, Android"),
                ("Electron", "macOS, Windows, Linux"),
                ("Desktop", "macOS"),
            ],
            Engines.GetEnginePresets(darwin).Select(preset => (preset.Label, preset.Hint))
        );
    }

    [Fact]
    // Partial: one target per config, so the web and desktop engines are chosen in two runs, not both in one.
    public async Task Partial_Says_a_desktop_target_does_not_run_off_macOS_and_says_nothing_on_a_Mac()
    {
        var linux = Path_("linux");
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Engines = ["desktop"],
                        Darwin = false,
                    },
                    linux
                )
            ).ExitCode
        );
        Assert.Contains(
            "Desktop does not run on this operating system: pick the other targets here with --target",
            Output,
            StringComparison.Ordinal
        );
        Assert.Equal(
            "com.apple.calculator",
            (string?)Json("linux/e2e.config.json")["targets"]![0]!["app"]!["bundleId"]
        );

        await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["desktop"],
                Darwin = true,
            },
            Path_("mac")
        );
        Assert.Single(Regex.Matches(Output, "does not run on this operating system"));
    }

    [Fact]
    // Partial: the port has no package.json, so the existing config and the engine/gateway packages are not checked.
    public async Task Partial_Never_overwrites_an_existing_e2e_config_json()
    {
        await File.WriteAllTextAsync(Path_("e2e.config.json"), "{ \"custom\": true }\n");
        await RunInitAsync();
        Assert.Equal("{ \"custom\": true }\n", Read("e2e.config.json"));
        Assert.Contains("Exists, not touching: e2e.config.json", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the port ignores bin, obj, .e2e/results, cache, report.json, ai-trace files, and videos, not upstream's list.
    public async Task Partial_Reconciles_new_gitignore_entries_without_replacing_existing_source_files()
    {
        await File.WriteAllTextAsync(Path_("e2e.config.json"), "{ \"custom\": true }\n");
        await File.WriteAllTextAsync(Path_("ExampleTests.cs"), "// custom test\n");
        var older = "bin/\n.e2e/artifacts/\n.e2e/cache/\n";
        await File.WriteAllTextAsync(Path_(".gitignore"), older);
        await RunInitAsync();
        Assert.Equal("{ \"custom\": true }\n", Read("e2e.config.json"));
        Assert.Equal("// custom test\n", Read("ExampleTests.cs"));
        Assert.Equal(
            older + "obj/\n.e2e/results/\n.e2e/report.json\n.e2e/ai-trace-*.json\n.e2e/videos/\n",
            Read(".gitignore")
        );
    }

    [Fact]
    // Partial: the locations come from flags, since the port has no prompt to answer.
    public async Task Partial_Installs_the_skill_where_selected_then_refreshes_only_those_copies()
    {
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Yes = true, Skills = [".claude/skills"] })).ExitCode);
        Assert.Contains("e2e", Read(".mcp.json"), StringComparison.Ordinal);
        Assert.False(Exists(".agents/skills"));
        Assert.Contains("Created .claude/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
        var reference = Path_(".claude/skills/e2e-dotnet/references/setup.md");
        var shipped = Read(".claude/skills/e2e-dotnet/references/setup.md");

        await File.WriteAllTextAsync(reference, "stale\n");
        ClearOutput();
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.Equal(shipped, Read(".claude/skills/e2e-dotnet/references/setup.md"));
        Assert.False(Exists(".agents/skills"));
        Assert.Contains("Updated .claude/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repairs_a_damaged_copy_without_asking_and_leaves_other_locations_alone()
    {
        Directory.CreateDirectory(Path_(".agents/skills/e2e-dotnet/references"));
        await File.WriteAllTextAsync(Path_(".agents/skills/e2e-dotnet/references/setup.md"), "stale\n");
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.Matches(SkillFrontmatter(), Read(".agents/skills/e2e-dotnet/SKILL.md"));
        Assert.Contains(
            "# Setting up e2e for .NET",
            Read(".agents/skills/e2e-dotnet/references/setup.md"),
            StringComparison.Ordinal
        );
        Assert.False(Exists(".claude"));
        Assert.Contains("Updated .agents/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: run under --yes, so the plan summary and its confirmation are not printed.
    public async Task Partial_Links_claude_skills_to_the_copy_in_agents_skills_when_both_are_chosen_and_a_second_run_has_nothing_to_do()
    {
        if (!Symlinks)
        {
            return;
        }

        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        var link = Path_(".claude/skills/e2e-dotnet");
        Assert.True(IsLink(link));
        Assert.Equal("../../.agents/skills/e2e-dotnet", new FileInfo(link).LinkTarget!.Replace('\\', '/'));
        Assert.Equal(Real(Path_(".agents/skills/e2e-dotnet")), Real(link));
        Assert.Equal(Read(".claude/skills/e2e-dotnet/SKILL.md"), Read(".agents/skills/e2e-dotnet/SKILL.md"));
        Assert.Contains("Created .agents/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
        Assert.Contains(
            "Linked .claude/skills/e2e-dotnet -> ../../.agents/skills/e2e-dotnet",
            Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("(replaced", Output, StringComparison.Ordinal);

        ClearOutput();
        Assert.Equal(InitResult.AlreadyInitialized, (await RunInitAsync()).Result);
        Assert.True(IsLink(link));
        Assert.DoesNotContain("Linked", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: run under --yes, so the plan summary and its confirmation are not printed.
    public async Task Partial_Replaces_an_earlier_copy_in_claude_skills_with_the_link_when_it_holds_only_shipped_files()
    {
        if (!Symlinks)
        {
            return;
        }

        WriteCopy(".agents/skills");
        WriteCopy(".claude/skills", "stale\n");
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        var link = Path_(".claude/skills/e2e-dotnet");
        Assert.True(IsLink(link));
        Assert.Equal("../../.agents/skills/e2e-dotnet", new FileInfo(link).LinkTarget!.Replace('\\', '/'));
        Assert.Matches(SkillFrontmatter(), Read(".claude/skills/e2e-dotnet/SKILL.md"));
        Assert.Contains(
            "Linked .claude/skills/e2e-dotnet -> ../../.agents/skills/e2e-dotnet (replaced the copy)",
            Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Updated .agents/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_an_earlier_copy_in_claude_skills_that_holds_other_files_and_refreshes_it()
    {
        WriteCopy(".agents/skills");
        WriteCopy(".claude/skills", "stale\n");
        await File.WriteAllTextAsync(Path_(".claude/skills/e2e-dotnet/notes.md"), "mine\n");
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.True(Directory.Exists(Path_(".claude/skills/e2e-dotnet")));
        Assert.False(IsLink(Path_(".claude/skills/e2e-dotnet")));
        Assert.Equal("mine\n", Read(".claude/skills/e2e-dotnet/notes.md"));
        Assert.Matches(SkillFrontmatter(), Read(".claude/skills/e2e-dotnet/SKILL.md"));
        Assert.Contains("Updated .claude/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Linked", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_an_earlier_copy_in_claude_skills_whose_SKILL_md_is_a_symlink_and_leaves_that_link_alone()
    {
        if (!Symlinks)
        {
            return;
        }

        WriteCopy(".agents/skills");
        WriteCopy(".claude/skills");
        var mine = Path_("mine.md");
        await File.WriteAllTextAsync(mine, "mine\n");
        var linked = Path_(".claude/skills/e2e-dotnet/SKILL.md");
        File.Delete(linked);
        Link(linked, Path.Combine("..", "..", "..", "mine.md"), directory: false);
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.Contains(
            "Symlink, not touching: .claude/skills/e2e-dotnet/ (.claude/skills/e2e-dotnet/SKILL.md -> "
                + Real(mine)
                + ")",
            Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Linked", Output, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path_(".claude/skills/e2e-dotnet")));
        Assert.True(IsLink(linked));
        Assert.Equal("mine\n", Read("mine.md"));
    }

    [Fact]
    public async Task Needs_no_link_when_claude_skills_already_leads_to_agents_skills()
    {
        if (!Symlinks)
        {
            return;
        }

        Directory.CreateDirectory(Path_(".agents/skills"));
        Directory.CreateDirectory(Path_(".claude"));
        Link(Path_(".claude/skills"), Path.Combine("..", ".agents", "skills"), directory: true);
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.Matches(SkillFrontmatter(), Read(".agents/skills/e2e-dotnet/SKILL.md"));
        Assert.Equal(
            ["e2e-dotnet"],
            Directory.EnumerateFileSystemEntries(Path_(".agents/skills")).Select(Path.GetFileName)
        );
        Assert.True(Directory.Exists(Path_(".agents/skills/e2e-dotnet")));
        Assert.False(IsLink(Path_(".agents/skills/e2e-dotnet")));
        Assert.True(IsLink(Path_(".claude/skills")));
        Assert.Contains("Created .agents/skills/e2e-dotnet/", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Linked", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("not touching", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_before_any_prompt_or_write_when_the_package_lacks_its_skill_files()
    {
        // The missing skill is injected through InitOptions.ReadSkillFiles, in place of mocking readSkillFiles.
        var outcome = await RunInitAsync(new InitOptions { ReadSkillFiles = () => [] });
        Assert.Equal(2, outcome.ExitCode);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
        Assert.Empty(Prompts.SelectCalls);
        Assert.Empty(Prompts.MultiSelectCalls);
        Assert.Contains("reinstall e2e", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the port has no install question and prints its own commands for the skill and the MCP server.
    public async Task Partial_Offers_the_skill_to_an_initialized_project_and_points_at_e2e_guide_when_declined()
    {
        await File.WriteAllTextAsync(Path_("e2e.config.json"), "{ \"custom\": true }\n");
        Prompts.Engines = ["web"];
        Prompts.Skills = [];
        Prompts.Mcp = [];
        Prompts.NextConfirm(true);
        Assert.Equal(0, (await RunInitAsync(new InitOptions())).ExitCode);
        Assert.Empty(Prompts.SelectCalls);
        Assert.Equal(2, Prompts.MultiSelectCalls.Count);
        var mcpQuestion = Prompts.MultiSelects.Single(call => call.Message.Contains("MCP", StringComparison.Ordinal));
        Assert.Equal(
            [".mcp.json", ".cursor/mcp.json", ".codex/config.toml"],
            mcpQuestion.Options.Select(option => option.Value)
        );
        Assert.Equal([".mcp.json", ".cursor/mcp.json", ".codex/config.toml"], mcpQuestion.InitialValues);
        Assert.False(Exists(".agents"));
        Assert.False(Exists(".claude"));
        Assert.False(Exists(".mcp.json"));
        Assert.Contains("e2e guide", Output, StringComparison.Ordinal);
        Assert.Contains(
            "e2e init --yes --skills none --mcp .codex/config.toml,.mcp.json,.cursor/mcp.json",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Is_idempotent()
    {
        await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["web"],
                Gateway = "vercel",
            }
        );
        string[] files = ["e2e.config.json", ".gitignore", ".agents/skills/e2e-dotnet/SKILL.md"];
        var before = files.Select(Read).ToList();
        ClearOutput();
        await RunInitAsync();
        Assert.Equal(before, files.Select(Read));
        Assert.Contains("Nothing to create; project already initialized", Output, StringComparison.Ordinal);
    }

    [Fact]
    // Partial: the port's .gitignore entries are its own, and the file has no node_modules line.
    public async Task Partial_Preserves_existing_ignores_and_appends_only_missing_entries()
    {
        await File.WriteAllTextAsync(Path_(".gitignore"), "bin/\r\n.e2e/results/");
        await RunInitAsync();
        Assert.StartsWith("bin/\r\n.e2e/results/\n", Read(".gitignore"), StringComparison.Ordinal);
        Assert.Single(Regex.Matches(Read(".gitignore"), @"\.e2e/results/"));
        Assert.Contains(".e2e/cache/", Read(".gitignore"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Skips_a_copy_with_a_directory_where_a_file_goes_or_a_file_where_a_directory_goes_naming_each()
    {
        Directory.CreateDirectory(Path_(".agents/skills/e2e-dotnet/SKILL.md"));
        await File.WriteAllTextAsync(Path_(".agents/skills/e2e-dotnet/references"), "not a directory\n");
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.Contains(
            "Broken, not touching: .agents/skills/e2e-dotnet/ (SKILL.md is a directory, references is a file)",
            Output,
            StringComparison.Ordinal
        );
        Assert.True(Directory.Exists(Path_(".agents/skills/e2e-dotnet/SKILL.md")));
        Assert.Equal("not a directory\n", Read(".agents/skills/e2e-dotnet/references"));
        Assert.False(Exists(".claude"));
        Assert.NotNull(Json("e2e.config.json")["targets"]);
        Assert.NotNull(Json(".mcp.json")["mcpServers"]!["e2e"]);
    }

    [Fact]
    public async Task Removes_a_file_an_earlier_e2e_shipped_and_this_one_does_not_and_keeps_the_users_own()
    {
        WriteCopy(".agents/skills");
        File.WriteAllText(Path_(".agents/skills/e2e-dotnet/references/notes.md"), "mine\n");
        var bundle = E2E.Cli.Skill.ReadFiles();
        Assert.Contains(bundle, file => file.Relative == "references/explore.md");
        var remaining = bundle.Where(file => file.Relative != "references/explore.md").ToList();
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Skills = [".agents/skills"],
                Mcp = [],
                ReadSkillFiles = () => remaining,
            }
        );
        Assert.Equal(0, outcome.ExitCode);
        Assert.False(Exists(".agents/skills/e2e-dotnet/references/explore.md"));
        Assert.Equal("mine\n", Read(".agents/skills/e2e-dotnet/references/notes.md"));
        Assert.Contains(
            "Updated .agents/skills/e2e-dotnet/ (" + remaining.Count + " files; removed references/explore.md)",
            Output,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Plans_a_location_outside_the_project_as_links_even_with_no_symlink_on_the_way()
    {
        var elsewhere = Directory.CreateTempSubdirectory("e2e-init-elsewhere-").FullName;
        try
        {
            var location = Path.GetRelativePath(Dir, Path.Combine(elsewhere, "skills")).Replace('\\', '/');
            var bundled = E2E.Cli.Skill.ReadFiles();
            var installs = AgentSkill.PlanSkillInstall(Dir, [location], bundled);
            var install = Assert.Single(installs);
            Assert.Equal(location + "/e2e-dotnet", install.Relative);
            Assert.False(install.Existing);
            Assert.Empty(install.Obstacles);
            Assert.Equal(
                bundled.Select(file => new SkillLink(
                    location + "/e2e-dotnet/" + file.Relative,
                    Path.Combine(
                        Real(elsewhere),
                        "skills",
                        "e2e-dotnet",
                        file.Relative.Replace('/', Path.DirectorySeparatorChar)
                    )
                )),
                install.Links
            );
            Assert.False(Directory.Exists(Path.Combine(elsewhere, "skills")));
        }
        finally
        {
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    [Fact]
    // Partial: the directory is created and named, and the next steps cd into it; the next step is dotnet test, not npm.
    public async Task Partial_Creates_a_named_directory_and_starts_the_next_steps_with_cd_into_it()
    {
        var target = Path.Combine(Dir, "apps", "web");
        Assert.Equal(0, (await RunInitAsync(new InitOptions { Yes = true, Directory = "apps/web" }, target)).ExitCode);
        Assert.True(File.Exists(Path.Combine(target, "e2e.config.json")));
        Assert.True(File.Exists(Path.Combine(target, "web.csproj")));
        Assert.Contains(
            "namespace web;",
            await File.ReadAllTextAsync(Path.Combine(target, "ExampleTests.cs")),
            StringComparison.Ordinal
        );
        Assert.Contains("e2e init apps/web", Output, StringComparison.Ordinal);
        Assert.Contains("Next: cd apps/web, then dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quotes_a_directory_the_shell_would_otherwise_split_for_the_platform_it_runs_on()
    {
        var posix = Path.Combine(Dir, "apps", "my web");
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Directory = "apps/my web",
                        Windows = false,
                    },
                    posix
                )
            ).ExitCode
        );
        Assert.Contains("Next: cd 'apps/my web', then dotnet test", Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(posix, "e2e.config.json")));

        ClearOutput();
        var windows = Path.Combine(Dir, "my app");
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Directory = "my app",
                        Windows = true,
                    },
                    windows
                )
            ).ExitCode
        );
        Assert.Contains("Next: cd \"my app\", then dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_a_directory_argument_that_names_a_file()
    {
        await File.WriteAllTextAsync(Path_("notes.txt"), "");
        Assert.Equal(
            2,
            (await RunInitAsync(new InitOptions { Yes = true, Directory = "notes.txt" }, Path_("notes.txt"))).ExitCode
        );
        Assert.Contains("notes.txt is a file, not a directory", Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("web", true)]
    [InlineData("mobile", true)]
    [InlineData("electron", false)]
    [InlineData("desktop", true)]
    // Partial: the packages are PackageReference items and the config is JSON; a request to the app stands for upstream's fetch example.
    public async Task Partial_Matches_imports_and_dependencies_to_engine_ai(string engine, bool ai)
    {
        Prompts.Engines = [engine];
        Prompts.NextSelect(ai ? "openrouter" : "none");
        Prompts.NextConfirm(true, false);
        await RunInitAsync(new InitOptions());
        var device = engine == "mobile";
        var desktop = engine == "desktop";
        var electron = engine == "electron";
        var range = Versions.DependencyRange(Versions.RunnerVersion);
        Assert.Equal(
            [
                "Microsoft.NET.Test.Sdk",
                "NUnit",
                "NUnit3TestAdapter",
                .. device ? new[] { "E2E.Mobile.NUnit" }
                : desktop ? ["E2E.Desktop.NUnit"]
                : electron ? ["E2E.Electron.NUnit"]
                : ["E2E", "E2E.NUnit"],
            ],
            XDocument
                .Parse(Read(ProjectFile()))
                .Descendants("PackageReference")
                .Select(reference => (string)reference.Attribute("Include")!)
        );
        Assert.All(
            XDocument
                .Parse(Read(ProjectFile()))
                .Descendants("PackageReference")
                .Where(reference =>
                    ((string)reference.Attribute("Include")!).StartsWith("E2E", StringComparison.Ordinal)
                ),
            reference => Assert.Equal(range, (string)reference.Attribute("Version")!)
        );
        Assert.Equal(ai, Json("e2e.config.json")["agents"] is not null);
        if (ai)
        {
            Assert.Equal("openai/gpt-6-luna", (string?)Json("e2e.config.json")["agents"]!["default"]!["model"]);
        }

        Assert.Equal(
            ai,
            Read("ExampleTests.cs")
                .Contains("// With the model key in the environment, uncomment:", StringComparison.Ordinal)
        );
        Assert.Empty(Prompts.TextCalls);
        Assert.Equal(engine == "web", Read("ExampleTests.cs").Contains("E2ETest", StringComparison.Ordinal));
        Assert.Equal(device, Read("ExampleTests.cs").Contains("MobileAppTest", StringComparison.Ordinal));
        Assert.Equal(desktop, Read("ExampleTests.cs").Contains("DesktopTest", StringComparison.Ordinal));
        Assert.Equal(electron, Read("ExampleTests.cs").Contains("ElectronTest", StringComparison.Ordinal));
        Assert.Equal(electron, Json("e2e.config.json")["targets"]?[0]?["app"]?["appPath"]?.GetValue<string>() == ".");
        Assert.Equal(
            desktop,
            Json("e2e.config.json")["targets"]?[0]?["app"]?["bundleId"]?.GetValue<string>() == "com.apple.calculator"
        );
        // The scaffold uses no deprecated member: windows are the context's screens.
        Assert.Equal(
            electron,
            Read("ExampleTests.cs")
                .Contains(
                    "Expect.That((await WindowContext.ScreensAsync()).Count).ToBeGreaterThan(0);",
                    StringComparison.Ordinal
                )
        );
        Assert.DoesNotContain("Windows", Read("ExampleTests.cs"), StringComparison.Ordinal);
        // A digit key reads the same in every system language, where a named key such as All Clear is translated.
        Assert.Equal(
            desktop,
            Read("ExampleTests.cs").Contains("Screen.GetByRole(\"button\", \"7\")", StringComparison.Ordinal)
        );
        Assert.Equal(
            desktop,
            Read("ExampleTests.cs")
                .Contains("// public async Task The_agent_adds_two_numbers()", StringComparison.Ordinal)
        );
        Assert.Contains("Next: dotnet test", Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_new_config_with_no_engine_and_writes_nothing()
    {
        var outcome = await RunInitAsync(new InitOptions { Yes = true, Engines = [] });
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(InitResult.InvalidProject, outcome.Result);
        Assert.Contains(
            "A new config needs at least one engine: pick one, or pass --engine with web, mobile, electron, desktop",
            Output,
            StringComparison.Ordinal
        );
        Assert.Empty(Directory.EnumerateFileSystemEntries(Dir));
    }

    [Fact]
    // Partial: there is no script to add, so the project gains only the packages it lacks.
    public async Task Partial_Adds_only_the_missing_script_to_package_json_beside_an_existing_config_with_no_engine_or_gateway_packages()
    {
        await File.WriteAllTextAsync(Path_("e2e.config.json"), "{ \"custom\": true }\n");
        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="E2E" Version="1.2.3" />
              </ItemGroup>
            </Project>
            """
        );
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        var references = XDocument
            .Parse(Read("existing-app.csproj"))
            .Descendants("PackageReference")
            .ToDictionary(
                reference => (string)reference.Attribute("Include")!,
                reference => (string)reference.Attribute("Version")!
            );
        Assert.Equal("1.2.3", references["E2E"]);
        Assert.Equal(
            ["E2E", "E2E.NUnit", "Microsoft.NET.Test.Sdk", "NUnit", "NUnit3TestAdapter"],
            references.Keys.Order(StringComparer.Ordinal)
        );
        Assert.Equal("{ \"custom\": true }\n", Read("e2e.config.json"));
        Assert.False(File.Exists(Path_(ProjectFile())));
    }

    [Fact]
    // Partial: the project is XML with CRLF line breaks and four-space indentation, not JSON.
    public async Task Partial_Adds_missing_dependencies_without_changing_existing_fields_ranges_or_formatting()
    {
        var original = string.Join(
            "\r\n",
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "    <PropertyGroup>",
            "        <TargetFramework>net10.0</TargetFramework>",
            "        <Custom>enabled</Custom>",
            "    </PropertyGroup>",
            "    <ItemGroup>",
            "        <PackageReference Include=\"NUnit\" Version=\"4.1.0\" />",
            "        <ProjectReference Include=\"..\\E2E.NUnit\\E2E.NUnit.csproj\" />",
            "    </ItemGroup>",
            "</Project>",
            ""
        );
        await File.WriteAllTextAsync(Path_("existing-app.csproj"), original);
        await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Engines = ["web"],
                Gateway = "vercel",
            }
        );
        var written = Read("existing-app.csproj");
        var range = Versions.DependencyRange(Versions.RunnerVersion);
        Assert.Equal(
            original.Replace(
                "        <PackageReference Include=\"NUnit\" Version=\"4.1.0\" />\r\n",
                "        <PackageReference Include=\"NUnit\" Version=\"4.1.0\" />\r\n"
                    + "        <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"17.14.1\" />\r\n"
                    + "        <PackageReference Include=\"NUnit3TestAdapter\" Version=\"6.3.0\" />\r\n"
                    + $"        <PackageReference Include=\"E2E\" Version=\"{range}\" />\r\n",
                StringComparison.Ordinal
            ),
            written
        );
        Assert.DoesNotContain("\n", written.Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    // Partial: a reference goes after the last one, whatever order the file lists them in, and a file with none gets an item group.
    public async Task Partial_Appends_to_a_hand_ordered_devDependencies_block_and_to_scripts_even_when_they_sort()
    {
        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <PackageReference Include=\"xunit.v3.mtp-off\" Version=\"4.0.1\" />\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"17.14.1\" />\n  </ItemGroup>\n</Project>\n"
        );
        await RunInitAsync();
        var references = XDocument
            .Parse(Read("existing-app.csproj"))
            .Descendants("PackageReference")
            .Select(reference => (string)reference.Attribute("Include")!)
            .ToList();
        Assert.Equal(["xunit.v3.mtp-off", "Microsoft.NET.Test.Sdk"], references.Take(2));
        Assert.Equal(["xunit.runner.visualstudio", "E2E", "E2E.XUnit.V3"], references.Skip(2));

        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n"
        );
        await RunInitAsync();
        Assert.Equal(
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n\n  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"17.14.1\" />\n    <PackageReference Include=\"NUnit\" Version=\"5.0.0\" />\n    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"6.3.0\" />\n    <PackageReference Include=\"E2E\" Version=\""
                + Versions.DependencyRange(Versions.RunnerVersion)
                + "\" />\n    <PackageReference Include=\"E2E.NUnit\" Version=\""
                + Versions.DependencyRange(Versions.RunnerVersion)
                + "\" />\n  </ItemGroup>\n</Project>\n",
            Read("existing-app.csproj")
        );
    }

    [Theory]
    [InlineData("<Project", "could not be read: ")]
    [InlineData("<Other />", "could not be read: the root element is not <Project>")]
    // Partial: the file is XML, so the reasons are the parser's and the missing <Project> root, not a JSON field.
    public async Task Partial_Rejects_invalid_package_json_before_writing_and_says_what_is_wrong(
        string project,
        string reason
    )
    {
        await File.WriteAllTextAsync(Path_("broken.csproj"), project);
        Assert.Equal(
            2,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        RunInstall = (_, _) => throw new InvalidOperationException("restore must not run"),
                    }
                )
            ).ExitCode
        );
        Assert.Equal(project, Read("broken.csproj"));
        Assert.Equal(["broken.csproj"], Directory.EnumerateFileSystemEntries(Dir).Select(Path.GetFileName));
        Assert.Contains(reason, Output, StringComparison.Ordinal);
        Assert.Contains("fix it before running e2e init", Output, StringComparison.Ordinal);
    }

    [Fact]
    // .NET-only: a directory with two project files leaves the choice open, so init writes nothing.
    public async Task Refuses_a_directory_with_more_than_one_project_file()
    {
        await File.WriteAllTextAsync(Path_("a.csproj"), "<Project />");
        await File.WriteAllTextAsync(Path_("b.csproj"), "<Project />");
        var outcome = await RunInitAsync();
        Assert.Equal(InitResult.InvalidProject, outcome.Result);
        Assert.Contains("holds more than one project file (a.csproj, b.csproj)", Output, StringComparison.Ordinal);
        Assert.Equal(
            ["a.csproj", "b.csproj"],
            Directory.EnumerateFileSystemEntries(Dir).Select(Path.GetFileName).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    // .NET-only: --framework picks the framework of a new project; xUnit v3 is an executable with its own packages and attribute.
    public async Task Scaffolds_an_xUnit_v3_project_with_the_framework_flag()
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Framework = "xunit",
                        Gateway = "none",
                    }
                )
            ).ExitCode
        );
        var project = XDocument.Parse(Read(ProjectFile()));
        Assert.Equal("Exe", project.Descendants("OutputType").Single().Value);
        Assert.Equal(
            ["Microsoft.NET.Test.Sdk", "xunit.v3.mtp-off", "xunit.runner.visualstudio", "E2E", "E2E.XUnit.V3"],
            project.Descendants("PackageReference").Select(reference => (string)reference.Attribute("Include")!)
        );
        var example = Read("ExampleTests.cs");
        Assert.Contains("using E2E.XUnit.V3;", example, StringComparison.Ordinal);
        Assert.Contains("using Xunit;", example, StringComparison.Ordinal);
        Assert.Contains("[Fact]", example, StringComparison.Ordinal);
        Assert.DoesNotContain("NUnit", example, StringComparison.Ordinal);
    }

    [Fact]
    // .NET-only: --framework tunit is an executable with the TUnit package and its attribute.
    public async Task Scaffolds_a_TUnit_project_with_the_framework_flag()
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Framework = "tunit",
                        Gateway = "none",
                    }
                )
            ).ExitCode
        );
        var project = XDocument.Parse(Read(ProjectFile()));
        Assert.Equal("Exe", project.Descendants("OutputType").Single().Value);
        Assert.Equal(
            ["TUnit", "E2E", "E2E.TUnit"],
            project.Descendants("PackageReference").Select(reference => (string)reference.Attribute("Include")!)
        );
        Assert.Equal("1.83.8", (string)project.Descendants("PackageReference").First().Attribute("Version")!);
        var example = Read("ExampleTests.cs");
        Assert.Contains("using E2E.TUnit;", example, StringComparison.Ordinal);
        Assert.Contains("using TUnit.Core;", example, StringComparison.Ordinal);
        Assert.Contains("[Test]", example, StringComparison.Ordinal);
        Assert.DoesNotContain("NUnit", example, StringComparison.Ordinal);
    }

    [Fact]
    // .NET-only: TUnit runs on Microsoft.Testing.Platform, which `dotnet test` refuses on .NET SDK 10+ without a global.json opt-in, so the next step is `dotnet run`. The project has one entry point: TUnit's own.
    public async Task Tells_a_TUnit_project_to_dotnet_run_and_adds_no_entry_point()
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Framework = "tunit",
                        Gateway = "none",
                    }
                )
            ).ExitCode
        );
        Assert.Contains("Next: dotnet run", Output, StringComparison.Ordinal);
        Assert.DoesNotContain("dotnet test", Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Dir, "Program.cs")));
    }

    [Theory]
    [InlineData("web", "E2E.TUnit")]
    [InlineData("mobile", "E2E.Mobile.TUnit")]
    [InlineData("electron", "E2E.Electron.TUnit")]
    [InlineData("desktop", "E2E.Desktop.TUnit")]
    // .NET-only: each engine of the TUnit preset takes the adapter package of its own.
    public async Task Scaffolds_the_adapter_of_the_engine_for_TUnit(string engine, string adapter)
    {
        Assert.Equal(
            0,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Framework = "tunit",
                        Engines = [engine],
                        Gateway = "none",
                    }
                )
            ).ExitCode
        );
        var references = XDocument
            .Parse(Read(ProjectFile()))
            .Descendants("PackageReference")
            .Select(reference => (string)reference.Attribute("Include")!)
            .ToList();
        Assert.Contains(adapter, references);
        Assert.Contains("TUnit", references);
        Assert.DoesNotContain("E2E.NUnit", references);
        Assert.Contains($"using {adapter};", Read("ExampleTests.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("xunit.v3.mtp-off", "E2E.XUnit.V3")]
    [InlineData("NUnit", "E2E.NUnit")]
    [InlineData("TUnit", "E2E.TUnit")]
    // .NET-only: an existing project keeps its framework, so init adds that framework's adapter and not the other one's.
    public async Task Keeps_the_framework_an_existing_project_uses(string marker, string adapter)
    {
        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <PackageReference Include=\"{marker}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"
        );
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        var references = XDocument
            .Parse(Read("existing-app.csproj"))
            .Descendants("PackageReference")
            .Select(reference => (string)reference.Attribute("Include")!)
            .ToList();
        Assert.Contains(adapter, references);
        Assert.DoesNotContain(references, reference =>
            reference is "E2E.NUnit" or "E2E.XUnit.V3" or "E2E.TUnit" && reference != adapter
        );
        Assert.Equal(marker == "NUnit", references.Contains("NUnit3TestAdapter"));
        Assert.Equal(
            marker.StartsWith("xunit", StringComparison.Ordinal),
            references.Contains("xunit.runner.visualstudio")
        );
    }

    [Fact]
    // .NET-only: a flag for the other framework would put two test frameworks in one project.
    public async Task Refuses_a_framework_flag_that_differs_from_the_framework_the_project_uses()
    {
        var project =
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <PackageReference Include=\"xunit.v3.mtp-off\" Version=\"4.0.1\" />\n  </ItemGroup>\n</Project>\n";
        await File.WriteAllTextAsync(Path_("existing-app.csproj"), project);
        Assert.Equal(
            2,
            (
                await RunInitAsync(
                    new InitOptions
                    {
                        Yes = true,
                        Framework = "nunit",
                        Gateway = "none",
                    }
                )
            ).ExitCode
        );
        Assert.Equal(project, Read("existing-app.csproj"));
    }

    [Fact]
    // .NET-only: another xunit.v3 package already makes the project xUnit v3.
    public async Task Adds_no_second_xunit_v3_package_beside_xunit_v3()
    {
        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <PackageReference Include=\"xunit.v3\" Version=\"4.0.1\" />\n  </ItemGroup>\n</Project>\n"
        );
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        var references = XDocument
            .Parse(Read("existing-app.csproj"))
            .Descendants("PackageReference")
            .Select(reference => (string)reference.Attribute("Include")!)
            .ToList();
        Assert.DoesNotContain("xunit.v3.mtp-off", references);
        Assert.Contains("E2E.XUnit.V3", references);
    }

    [Fact]
    // .NET-only: the comments before <Project> stay when init adds a reference.
    public async Task Keeps_a_comment_before_the_project_element()
    {
        await File.WriteAllTextAsync(
            Path_("existing-app.csproj"),
            "<!-- license -->\n<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <PackageReference Include=\"NUnit\" Version=\"5.0.0\" />\n  </ItemGroup>\n</Project>\n"
        );
        Assert.Equal(0, (await RunInitAsync()).ExitCode);
        Assert.StartsWith("<!-- license -->\n<Project", Read("existing-app.csproj"), StringComparison.Ordinal);
    }

    [Fact]
    // .NET-only: Ctrl-C during dotnet restore ends the run with 130 and keeps the scaffold.
    public async Task Exits_130_and_keeps_the_scaffold_when_the_restore_is_cancelled()
    {
        using var interrupt = new CancellationTokenSource();
        var outcome = await RunInitAsync(
            new InitOptions
            {
                Yes = true,
                Install = true,
                Gateway = "none",
                RunInstall = (_, token) =>
                {
                    interrupt.Cancel();
                    token.ThrowIfCancellationRequested();
                    return Task.FromResult(0);
                },
            },
            cancellationToken: interrupt.Token
        );
        Assert.Equal(130, outcome.ExitCode);
        Assert.True(File.Exists(Path_(ProjectFile())));
    }
}
