// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.FailOnAppError;
using E2E.Tests.ScreenPinning;
using R = E2E.Reports;

namespace E2E.Tests.ContextCreate;

/// <summary>Upstream: packages/e2e/tests/integration/context-create.test.ts, the test outside any describe.</summary>
public sealed class ContextCreateTests
{
    [Fact]
    public async Task Restores_a_storage_Blob_on_a_test_context_and_observes_its_cancellation_signal()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Navigation = true, Storage = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions { Tests = [new InMemoryTest("restores a blob", async session =>
                        {
                            var context = session.Context.Context!;
                            using var controller = new CancellationTokenSource();
                            var other = await context.CreateAsync(
                                new ContextOptions
                                {
                                    Name = "guest",
                                    Storage = Blob.FromBytes(Encoding.UTF8.GetBytes("signed-in")),
                                    Signal = controller.Token,
                                }
                            );
                            await other.App.OpenAsync();
                            controller.Cancel();
                            try
                            {
                                await other.Screen.NavigateAsync("/after-abort");
                            }
                            // Upstream catches the CANCELLED error; a cancelled attempt signal surfaces here as a bare
                            // cancellation beside the ended session's CANCELLED error.
                            catch (OperationCanceledException)
                            {
                                return;
                            }
                            catch (E2EException cause) when (cause.Code == "CANCELLED")
                            {
                                return;
                            }

                            throw new InvalidOperationException("navigation still ran");
                        })], EngineHandle = engine.Handle }
            );

            var attempt = RunProject.ResultByTitle(outcome, "restores a blob").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            var restored = Assert.Single(engine.RestoredStates);
            Assert.Equal("signed-in", Encoding.UTF8.GetString(restored.Data));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Rejects_duplicate_names_and_unsupported_destinations_before_provisioning()
    {
        var other = new CoreFakeEngine(state: true);
        var managed = new CoreFakeEngine(state: true);
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("author setup", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.SaveSessionAsync("author");
                        }) { Saves = ["author"], Targets = ["site"] }, new("invalid destinations", async session =>
                        {
                            var context = session.Context.Context!;
                            async Task<string> Refusal(ContextOptions options)
                            {
                                try
                                {
                                    var made = await context.CreateAsync(options);
                                    await made.CloseAsync();
                                    return "made";
                                }
                                catch (E2EException cause)
                                {
                                    return cause.Code + ": " + cause.Message;
                                }
                            }

                            var first = context.CreateAsync(new ContextOptions { Name = "Alice" });
                            Assert.StartsWith(
                                "INVALID_ARGUMENT: ",
                                await Refusal(new ContextOptions { Name = "alice", Target = "other" })
                            );
                            await first;
                            Assert.StartsWith(
                                "UNKNOWN_TARGET: ",
                                await Refusal(new ContextOptions { Name = "buyer", Target = "missing" })
                            );
                            Assert.StartsWith(
                                "UNSUPPORTED_CAPABILITY: ",
                                await Refusal(
                                    new ContextOptions
                                    {
                                        Name = "foreign",
                                        Target = "other",
                                        Session = "author",
                                    }
                                )
                            );
                            Assert.StartsWith(
                                "UNSUPPORTED_CAPABILITY: ",
                                await Refusal(new ContextOptions { Name = "server", Target = "managed" })
                            );
                        }) { Targets = ["site"], Sessions = ["author"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Engine: new CoreFakeEngine(state: true)),
                        ["other"] = new(Engine: other),
                        ["managed"] = new(Engine: managed),
                    },
                    Services = new Dictionary<string, Service>(StringComparer.Ordinal)
                    {
                        ["backend"] = Define.DefineService<object>(_ => Backend()),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "other", "app": { "url": "https://counter.test" } },
                        { "name": "managed", "app": { "service": "backend" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            var attempt = FailOnAppErrorKit.ResultOf(outcome, "site", "invalid destinations").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Equal(0, other.Stats().AttemptsStarted);
            Assert.Equal(0, managed.Stats().AttemptsStarted);
        }
        finally
        {
            project.Cleanup();
        }
    }

    // Upstream's `backend` service, which the destination target needs.
    private static async IAsyncEnumerable<object> Backend()
    {
        await Task.Yield();
        yield return new object();
    }

    [Fact]
    public async Task Reserves_the_target_limit_until_a_dedicated_host_closes_and_releases_it_after_a_failed_start()
    {
        var starts = 0;
        var deskEngine = new CoreFakeEngine
        {
            OnPrepareResult = _ => new EnginePrepareResult { ReservedResources = ["desktop"], Limit = 1 },
            OnStart = _ =>
            {
                if (Interlocked.Increment(ref starts) == 1)
                {
                    throw new InvalidOperationException("startup failed");
                }
            },
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("guests", async session =>
                        {
                            var context = session.Context.Context!;
                            async Task<Context> Open(string name, string target) =>
                                await context.CreateAsync(new ContextOptions { Name = name, Target = target });

                            var failed = await Assert.ThrowsAnyAsync<Exception>(() => Open("failed", "desk"));
                            Assert.Contains("startup failed", failed.Message, StringComparison.Ordinal);
                            var first = Open("first", "desk");
                            var second = await Assert.ThrowsAsync<EngineException>(() => Open("second", "desk"));
                            var (category, code, _, retryable) = ErrorSerializer.Classify(second);
                            Assert.Equal("infrastructure", category);
                            Assert.Equal("ENGINE_FAILURE", code);
                            Assert.True(retryable);
                            Assert.Equal("ENGINE_FAILURE", second.Code);
                            Assert.True(second.Retryable);
                            var other = await Assert.ThrowsAsync<E2EException>(() => Open("other", "alias"));
                            Assert.Equal("UNSUPPORTED_CAPABILITY", other.Code);
                            var opened = await first;
                            await opened.CloseAsync();
                            var next = await Open("next", "desk");
                            await next.CloseAsync();
                        }) { Targets = ["site"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Engine: new CoreFakeEngine(state: true)),
                        ["desk"] = new(Engine: deskEngine),
                        ["alias"] = new(Engine: deskEngine),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "desk", "app": { "url": "https://counter.test" } },
                        { "name": "alias", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            var attempt = FailOnAppErrorKit.ResultOf(outcome, "site", "guests").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Equal(3, starts);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Counts_a_scheduled_runtime_against_the_destination_limit_without_requiring_resource_IDs()
    {
        var deskEngine = new CoreFakeEngine { OnPrepareResult = _ => new EnginePrepareResult { Limit = 1 } };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("site", async session =>
                        {
                            var context = session.Context.Context!;
                            var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
                                context.CreateAsync(new ContextOptions { Name = "other", Target = "desk" })
                            );
                            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
                            Assert.Contains(
                                "no free runtime slots (limit 1)",
                                refused.Message,
                                StringComparison.Ordinal
                            );
                        }) { Targets = ["site"] }, new("desk", _ => Task.CompletedTask) { Targets = ["desk"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Engine: new CoreFakeEngine()),
                        ["desk"] = new(Engine: deskEngine),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "desk", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            var selected = outcome.Report.Run.Results.Where(result => result.Selected).ToList();
            Assert.True(
                outcome.ExitCode == 0,
                string.Join(
                    "; ",
                    selected.Select(result =>
                        $"{result.TargetId} {result.TitlePath[^1]}: {result.Status} {result.Attempts.FirstOrDefault()?.Error?.Code} {result.Attempts.FirstOrDefault()?.Error?.Message}"
                    )
                )
            );
            Assert.Equal([R.ResultStatus.Passed, R.ResultStatus.Passed], selected.Select(result => result.Status));
        }
        finally
        {
            project.Cleanup();
        }
    }
}
