// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using E2E.Tests.ScreenPinning;
using E2E.Tests.SessionSecrecy;
using R = E2E.Reports;

namespace E2E.Tests.ProviderKeyEcho;

/// <summary>
/// Upstream: packages/e2e/tests/integration/provider-key-echo.test.ts, describe.each([400, 401])('a provider that echoes the key in an HTTP %i error'). A
/// model provider that writes the caller's key back into its error text (a proxy, a self-hosted gateway, a provider that quotes the bad credential) must
/// not put that key into anything the run writes, with the key only in the runner's environment, the way a user sets <c>OPENAI_API_KEY</c>. Partial: the
/// port has no built CLI to run, so the run is in process, and 'prints no piece of the key to the terminal' reads the failure the run reports, which is what
/// the terminal prints, not the terminal itself; the trace page, the report, and the summary are read from the files the run wrote. Not ported from
/// the same file: <c>registers a provider key first loaded by beforeEach in a worker</c>, the <c>.env</c> + failing-config describes,
/// <c>a key given as the model id, through e2e run --ai-trace</c>, and, from 'a key only the environment handed to a run or a host',
/// <c>is redacted in the error of list() when the config loads the key itself and then fails</c> (named in
/// AKeyOnlyTheEnvironmentHandedToARunOrAHostHoldsTests). From describe('a key a program hands e2e itself'), <c>in list()'s env, is redacted from the
/// failure of a config that quotes it</c> and <c>given as a model id, is redacted from e2e doctor --json</c> are not ported (the port has no
/// <c>.env</c> file loading and no built CLI to run the list()/doctor commands).
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class AProviderThatEchoesTheKeyInAnHttpErrorTests
{
    /// <summary>The run of 8 characters the redactor treats as a fragment of a value.</summary>
    private const int Fragment = 8;

    /// <summary>Every piece of <paramref name="key"/>'s random part at least <see cref="Fragment"/> long that <paramref name="text"/> holds, plainly or URL-encoded.</summary>
    internal static List<string> PiecesOf(string key, string random, string text)
    {
        var start = key.Length - random.Length;
        var found = new List<string>();
        for (var at = start; at + Fragment <= key.Length; at++)
        {
            var piece = key.Substring(at, Fragment);
            if (
                text.Contains(piece, StringComparison.Ordinal)
                || text.Contains(Uri.EscapeDataString(piece), StringComparison.Ordinal)
            )
            {
                found.Add(piece);
            }
        }

        return found;
    }

    private sealed record Written(
        string Key,
        string Random,
        EchoingProvider Provider,
        FixtureProject Project,
        RunOutcome Outcome,
        IReadOnlyList<(string File, string Content)> Files
    );

    private static async Task<Written> RunAsync(int status)
    {
        SecretsSharedBySessionsInOneProcessTests.ClearShared();
        var random = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var key = $"sk-echo-{random}";
        var provider = new EchoingProvider(status);
        FixtureProject? project = null;
        var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            project = RunProject.CreateProject();
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", key);
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("asks the agent", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Agent.ActAsync("Open the menu.");
                        })],
                    EngineDefinition = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true }).Engine,
                    Config = """{ "cache": { "mode": "off" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            Model = new OpenAiCompatibleModel(
                                new OpenAiCompatibleModelOptions { Model = "gpt-echo", BaseUrl = provider.Url }
                            ),
                        },
                    },
                }
            );
            return new Written(
                key,
                random,
                provider,
                project,
                outcome,
                RunProject.ContentsUnder(Path.Combine(project.Dir, ".e2e"))
            );
        }
        catch
        {
            // A failure before the caller holds the result: nothing else would release these.
            provider.Dispose();
            project?.Cleanup();
            SecretsSharedBySessionsInOneProcessTests.ClearShared();
            throw;
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous);
        }
    }

    private static async Task<T> WithRunAsync<T>(int status, Func<Written, T> check)
    {
        var written = await RunAsync(status);
        try
        {
            return check(written);
        }
        finally
        {
            written.Provider.Dispose();
            written.Project.Cleanup();
            SecretsSharedBySessionsInOneProcessTests.ClearShared();
        }
    }

    // Partial: the error code and message are read from the run outcome, not from the written `.e2e/report.json` upstream reads; the next test checks the report files hold no piece of the key.
    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    public async Task Partial_Sent_the_key_to_the_provider_and_failed_the_step_on_its_answer(int status) =>
        await WithRunAsync(status, written =>
        {
            Assert.Contains(written.Key, written.Provider.Seen);
            var error = RunProject.ResultByTitle(written.Outcome, "asks the agent").Attempts[0].Error;
            Assert.Equal("MODEL_PROVIDER_FAILED", error?.Code);
            Assert.Contains(
                "Incorrect API key provided: <secret:OPENAI_API_KEY>",
                error!.Message,
                StringComparison.Ordinal
            );
            return 0;
        });

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    public async Task Partial_Prints_no_piece_of_the_key_to_the_terminal(int status) =>
        await WithRunAsync(status, written =>
        {
            var failure = RunProject.ResultByTitle(written.Outcome, "asks the agent").Attempts[0].Error!.Message;
            Assert.Contains("Incorrect API key provided", failure, StringComparison.Ordinal);
            Assert.Empty(PiecesOf(written.Key, written.Random, failure));
            return 0;
        });

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    public async Task Partial_Writes_no_piece_of_the_key_to_the_report_the_summary_or_a_trace_page(int status) =>
        await WithRunAsync(status, written =>
        {
            var names = written.Files.Select(file => Path.GetRelativePath(written.Project.Dir, file.File)).ToList();
            Assert.Contains(Path.Combine(".e2e", "report.json"), names);
            var leaks = written
                .Files.Where(file => PiecesOf(written.Key, written.Random, file.Content).Count > 0)
                .Select(file => Path.GetRelativePath(written.Project.Dir, file.File))
                .ToList();
            Assert.Empty(leaks);
            Assert.DoesNotContain(
                written.Key,
                JsonSerializer.Serialize(written.Outcome.Report),
                StringComparison.Ordinal
            );
            return 0;
        });
}
