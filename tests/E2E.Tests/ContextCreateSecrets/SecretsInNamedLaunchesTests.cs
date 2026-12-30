// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreateSecrets;

/// <summary>
/// Upstream: packages/e2e/tests/integration/context-create-secrets.test.ts, describe('secrets in named launches'): a value a context a
/// test made with <c>launch()</c> and closed resolved from a provider stays redacted on the test's own screen, and out of everything the run
/// wrote, until the test ends.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class SecretsInNamedLaunchesTests
{
    private const string CodeValue = "one-time-code-558201";
    private const string Title = "the test session shows a value only a context it closed resolved";

    // Upstream's run config holds `CODE: () => value`; the config JSON holds no function, so the context resolves it through this provider.
    private static readonly SecretProvider CodeProvider = _ => Task.FromResult(CodeValue);

    private static SemanticNode Node(
        string reference,
        string role,
        string name,
        string text = "",
        string? value = null
    ) => new(new NodeRef(reference, ""), Role: role, Name: name, Text: text, Value: value);

    [Fact]
    public async Task Rejects_a_secret_in_the_client_name_or_overrides_before_opening_a_handle()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true });
        var project = RunProject.CreateProject();
        try
        {
            var code = E2EConfig
                .Parse("""{ "secrets": {} }""", project.Dir, _ => null)
                .WithSecretProvider("CODE", CodeProvider)
                .Secrets.Get("CODE");
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("invalid launches", async session =>
                        {
                            var named = await Assert.ThrowsAsync<TestException>(() =>
                                session.LaunchAsync(new TestLaunchOptions { Name = "client-" + CodeValue })
                            );
                            Assert.Equal("INVALID_ARGUMENT", named.Code);
                            var overridden = await Assert.ThrowsAsync<ConfigurationException>(() =>
                                session.LaunchAsync(
                                    new TestLaunchOptions
                                    {
                                        Name = "guest",
                                        Overrides = new Dictionary<string, object?> { ["code"] = code },
                                    }
                                )
                            );
                            Assert.Equal("POLICY_DENIED", overridden.Code);
                        })],
                    EngineDefinition = engine.Engine,
                    Config = """{ "cache": "off", "secrets": { "CODE": "one-time-code-558201" } }""",
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "invalid launches").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Equal(1, engine.Stats().Opens);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Stay_redacted_on_the_tests_own_screen_until_the_test_ends()
    {
        E2E.Tests.SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();
        var project = RunProject.CreateProject();
        try
        {
            var code = E2EConfig
                .Parse("""{ "secrets": {} }""", project.Dir, _ => null)
                .WithSecretProvider("CODE", CodeProvider)
                .Secrets.Get("CODE");
            string? tree = null;
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(Title, async session =>
                        {
                            await session.App.OpenAsync();
                            var guest = await session.LaunchAsync(new TestLaunchOptions { Name = "guest" });
                            await guest.Screen.NavigateAsync("/");
                            await guest.Screen.GetByLabel("Code").FillAsync(code);
                            await guest.CloseAsync();
                            tree = await session.Screen.TreeAsync();
                            await Expect.That(session.Screen.GetByText("never on the screen")).ToBeVisibleAsync();
                        })],
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(
                        new CoreFakeEngine(
                            [
                                Node("sms", "paragraph", "", "your code is " + CodeValue),
                                Node("code", "textbox", "Code", value: ""),
                            ],
                            fills: true
                        )
                    ),
                    Config = JsonSerializer.Serialize(
                        new Dictionary<string, object>
                        {
                            ["trace"] = "on",
                            ["actionTimeout"] = 300,
                            ["assertionTimeout"] = 200,
                        }
                    ),
                }
            );

            Assert.Equal("ASSERTION_FAILED", RunProject.ResultByTitle(outcome, Title).Attempts[0].Error?.Code);
            Assert.Contains("your code is <secret:CODE>", tree, StringComparison.Ordinal);
            Assert.DoesNotContain(CodeValue, JsonSerializer.Serialize(outcome.Report), StringComparison.Ordinal);
            foreach (var (file, content) in RunProject.ContentsUnder(Path.Combine(project.Dir, ".e2e")))
            {
                Assert.False(content.Contains(CodeValue, StringComparison.Ordinal), file);
            }
        }
        finally
        {
            try
            {
                project.Cleanup();
            }
            finally
            {
                E2E.Tests.SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();
            }
        }
    }
}
