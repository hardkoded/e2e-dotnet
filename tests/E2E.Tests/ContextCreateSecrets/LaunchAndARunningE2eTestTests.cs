// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.ContextCreateSecrets;

/// <summary>
/// Upstream: packages/e2e/tests/integration/context-create-secrets.test.ts, describe('launch() and a running e2e test'): a context opened with
/// <c>Launch.LaunchAsync</c> has its own lifetime and stays out of the test's report, and <c>launch-1</c> is a valid <c>context.create()</c> name.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class LaunchAndARunningE2eTestTests
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private static Task<Context> Launched(CoreFakeEngine engine) =>
        Launch.LaunchAsync(
            (IEngine)engine,
            new LaunchOptions { App = FakeApp, Env = new Dictionary<string, string?>() }
        );

    [Fact]
    public async Task Leaves_a_launched_context_open_for_the_caller_and_keeps_its_steps_and_video_out_of_the_report()
    {
        Context? standalone = null;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new InMemoryTest(
                            "launch inside a test",
                            async session =>
                            {
                                await session.App.OpenAsync("/reported");
                                standalone = await Launched(new CoreFakeEngine(video: true));
                                await standalone.App.OpenAsync("/standalone");
                            }
                        ),
                    ],
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine(video: true)),
                    Config = JsonSerializer.Serialize(new Dictionary<string, object> { ["video"] = "on" }),
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "launch inside a test").Attempts[0];
            Assert.True(attempt.Status == E2E.Reports.AttemptStatus.Passed, JsonSerializer.Serialize(attempt.Error));
            Assert.Empty(outcome.Report.Run.Errors);
            Assert.Equal([((string?)null, "/reported")], attempt.Steps.Select(step => (step.Actor, step.Label)));
            Assert.Equal(
                [(string?)null],
                attempt.Artifacts.Where(artifact => artifact.Kind == ArtifactKind.Video).Select(video => video.Actor)
            );

            // Still open after the test: the caller owns it, as upstream's afterAll does.
            Assert.NotNull(standalone);
            await using var context = standalone;
            await context.App.OpenAsync("/after-test");
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Allows_launch_in_a_worker_fixture_and_launch_1_as_a_context_create_name()
    {
        var openStandalone = Fixture(
            "openStandalone",
            async (_, use) =>
            {
                var launched = await Launched(new CoreFakeEngine());
                try
                {
                    await use(
                        new Func<string, Task>(async target => await launched.App.OpenAsync(target))
                    );
                }
                finally
                {
                    await launched.CloseAsync();
                }
            },
            new FixtureOptions(Scope: FixtureScope.Worker)
        );
        IReadOnlyList<FixtureDefinition> chain = [openStandalone];
        const string First = "allows a launch-1 context and a worker fixture launch";
        const string Second = "keeps the worker fixture launch open across tests without mirroring its steps";
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests =
                    [
                        new InMemoryTest(First, _ => Task.CompletedTask)
                        {
                            Fixtures = chain,
                            Names = ["openStandalone"],
                            FixtureBody = async (session, fixtures) =>
                            {
                                await session.App.OpenAsync();
                                await ((Func<string, Task>)fixtures["openStandalone"]!)("/standalone-1");
                                var named = await session.Context.Context!.CreateAsync(
                                    new ContextOptions { Name = "launch-1" }
                                );
                                await named.App.OpenAsync();
                                await named.CloseAsync();
                            },
                        },
                        new InMemoryTest(Second, _ => Task.CompletedTask)
                        {
                            Fixtures = chain,
                            Names = ["openStandalone"],
                            FixtureBody = async (session, fixtures) =>
                            {
                                await session.App.OpenAsync();
                                await ((Func<string, Task>)fixtures["openStandalone"]!)("/standalone-2");
                            },
                        },
                    ],
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                }
            );

            var first = RunProject.ResultByTitle(outcome, First);
            var second = RunProject.ResultByTitle(outcome, Second);
            Assert.True(first.Status == E2E.Reports.ResultStatus.Passed, JsonSerializer.Serialize(first.Attempts[0].Error));
            Assert.True(second.Status == E2E.Reports.ResultStatus.Passed, JsonSerializer.Serialize(second.Attempts[0].Error));
            Assert.Contains(first.Attempts[0].Steps, step => step.Actor == "launch-1");
            Assert.DoesNotContain(first.Attempts[0].Steps, step => step.Label.Contains("/standalone-1", StringComparison.Ordinal));
            Assert.DoesNotContain(second.Attempts[0].Steps, step => step.Label.Contains("/standalone-2", StringComparison.Ordinal));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
