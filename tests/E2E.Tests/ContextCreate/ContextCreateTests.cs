// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;
using E2E.Tests.FailOnAppError;
using E2E.Tests.ScreenPinning;
using E2E.Tests.ToolLoopToolChoice;
using E2E.Tests.TraceCacheReplay;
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
                            var other = await session.LaunchAsync(
                                new TestLaunchOptions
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
                        })], EngineDefinition = engine.Engine }
            );

            var attempt = RunProject.ResultByTitle(outcome, "restores a blob").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            var restored = Assert.Single(engine.RestoredStates);
            Assert.Equal("signed-in", Encoding.UTF8.GetString(await restored.Data.ToArrayAsync()));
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
                            async Task<string> Refusal(TestLaunchOptions options)
                            {
                                try
                                {
                                    var made = await session.LaunchAsync(options);
                                    await made.CloseAsync();
                                    return "made";
                                }
                                catch (E2EException cause)
                                {
                                    return cause.Code + ": " + cause.Message;
                                }
                            }

                            var first = session.LaunchAsync(new TestLaunchOptions { Name = "Alice" });
                            Assert.StartsWith(
                                "INVALID_ARGUMENT: ",
                                await Refusal(new TestLaunchOptions { Name = "alice", Target = "other" })
                            );
                            await first;
                            Assert.StartsWith(
                                "UNKNOWN_TARGET: ",
                                await Refusal(new TestLaunchOptions { Name = "buyer", Target = "missing" })
                            );
                            Assert.StartsWith(
                                "UNSUPPORTED_CAPABILITY: ",
                                await Refusal(
                                    new TestLaunchOptions
                                    {
                                        Name = "foreign",
                                        Target = "other",
                                        Session = "author",
                                    }
                                )
                            );
                            Assert.StartsWith(
                                "UNSUPPORTED_CAPABILITY: ",
                                await Refusal(new TestLaunchOptions { Name = "server", Target = "managed" })
                            );
                        }) { Targets = ["site"], Sessions = ["author"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Definition: new CoreFakeEngine(state: true).Engine),
                        ["other"] = new(Definition: other.Engine),
                        ["managed"] = new(Definition: managed.Engine),
                    },
                    Services = new Dictionary<string, Service>(StringComparer.Ordinal)
                    {
                        ["backend"] = Define.DefineService<object>(_ => Backend(), autoStart: false),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "other", "app": { "url": "https://counter.test" } },
                        { "name": "managed", "app": { "service": "backend" }, "needs": { "backend": {} } }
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

    [Fact]
    public async Task Uses_the_resolved_overrides_for_replay()
    {
        var overrides = new Dictionary<string, object?> { ["language"] = "local" };
        var calls = new ExecutorCalls();
        var engines = new List<FakeScreensEngine>();
        var project = RunProject.CreateProject();
        try
        {
            foreach (var (locale, count) in new[] { ("en-US", 1), ("pl-PL", 2), ("pl-PL", 2) })
            {
                var engine = new FakeScreensEngine(
                    new FakeEngineBehavior
                    {
                        Navigation = true,
                        Counter = true,
                        ReplayProfile = given =>
                        {
                            if (given is not IReadOnlyDictionary<string, object?> values)
                            {
                                return null;
                            }

                            var profile = new JsonObject { ["locale"] = locale };
                            foreach (var (key, value) in values)
                            {
                                profile[key] = (string?)value;
                            }

                            return profile;
                        },
                    }
                );
                engines.Add(engine);
                var outcome = await RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        Tests = [new InMemoryTest("profile", async session =>
                            {
                                var guest = await session.LaunchAsync(
                                    new TestLaunchOptions { Name = "reviewer", Overrides = overrides }
                                );
                                await guest.Screen.NavigateAsync("/");
                                await guest.Agent.ActAsync("increment the counter");
                                await Expect.That(guest.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                            })],
                        EngineDefinition = engine.Engine,
                        Config = """{ "cache": { "mode": "read-write" } }""",
                        Agents = new Dictionary<string, AgentOptions>
                        {
                            ["default"] = new AgentOptions { Executor = IncrementExecutor.Create(calls) },
                        },
                    }
                );
                var attempt = RunProject.ResultByTitle(outcome, "profile").Attempts[0];
                Assert.True(
                    attempt.Status == R.AttemptStatus.Passed,
                    attempt.Error?.Code + ": " + attempt.Error?.Message
                );
                Assert.Equal(count, calls.Count);
                Assert.Equal(overrides, Assert.IsType<Dictionary<string, object?>>(engine.OpenOverrides[^1]));
            }

            Assert.Equal(3, engines.Sum(engine => engine.Stats().Starts));
            Assert.Equal(6, engines.Sum(engine => engine.Stats().Opens));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Replays_a_named_client_on_its_own_target_even_when_an_earlier_launch_is_skipped()
    {
        var overrides = new Dictionary<string, object?> { ["device"] = "chosen" };
        var calls = new ExecutorCalls();
        var site = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                Platform = "web",
            }
        );
        var upgraded = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                Platform = "web",
                Version = "2.0.0",
            }
        );
        var phone = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Navigation = true,
                Counter = true,
                Platform = "ios",
            }
        );
        var includeVisitor = false;
        var project = RunProject.CreateProject();
        try
        {
            foreach (var strictCache in new[] { false, true })
            {
                includeVisitor = !strictCache;
                foreach (var parent in new[] { "shop", "admin" })
                {
                    var outcome = await RunProject.RunExistingAsync(
                        project,
                        new RunProjectOptions
                        {
                            Tests = [new InMemoryTest("approve on phone", async session =>
                                {
                                    var context = session.Context.Context!;
                                    if (includeVisitor)
                                    {
                                        await session.LaunchAsync(new TestLaunchOptions { Name = "visitor" });
                                    }

                                    var buyer = await session.LaunchAsync(
                                        new TestLaunchOptions
                                        {
                                            Name = "buyer",
                                            Target = "phone",
                                            Overrides = overrides,
                                        }
                                    );
                                    Assert.Equal("phone", buyer.Target);
                                    Assert.Equal("ios", buyer.Platform);
                                    await buyer.App.OpenAsync();
                                    await buyer.Agent.ActAsync("increment the counter");
                                    await Expect.That(buyer.Screen.GetByRole("status", "Count")).ToHaveTextAsync("1");
                                }) { Targets = [parent] }],
                            TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                            {
                                ["shop"] = new(Definition: strictCache ? upgraded.Engine : site.Engine),
                                ["admin"] = new(Definition: site.Engine),
                                ["phone"] = new(Definition: phone.Engine),
                            },
                            Config = """
                            {
                              "cache": { "mode": "read-write" },
                              "targets": [
                                { "name": "shop", "app": { "url": "https://counter.test" } },
                                { "name": "admin", "app": { "url": "https://counter.test" } },
                                { "name": "phone", "appIdentity": "com.example.app" }
                              ]
                            }
                            """,
                            Agents = new Dictionary<string, AgentOptions>
                            {
                                ["default"] = new AgentOptions { Executor = IncrementExecutor.Create(calls) },
                            },
                            StrictCache = strictCache,
                        }
                    );
                    var attempt = FailOnAppErrorKit.ResultOf(outcome, parent, "approve on phone").Attempts[0];
                    Assert.True(
                        attempt.Status == R.AttemptStatus.Passed,
                        attempt.Error?.Code + ": " + attempt.Error?.Message
                    );
                    Assert.Equal("buyer", attempt.Steps.First(step => step.Api == "agent.act").Actor);
                    Assert.Equal(overrides, Assert.IsType<Dictionary<string, object?>>(phone.OpenOverrides[^1]));
                }

                Assert.Equal(2, calls.Count);
            }

            Assert.Equal(
                [("buyer", "phone"), ("buyer", "phone")],
                TraceCacheFlows
                    .ReadEntries(Path.Combine(project.Dir, ".e2e", "cache"))
                    .Select(item => (item.Entry.Actor, item.Entry.TargetId))
                    .ToList()
            );
            Assert.Equal((4, 4, 4, 4), phone.Stats());
            var sites = (site.Stats(), upgraded.Stats());
            Assert.Equal(
                (4, 6, 6),
                (
                    sites.Item1.Starts + sites.Item2.Starts,
                    sites.Item1.Opens + sites.Item2.Opens,
                    sites.Item1.Closes + sites.Item2.Closes
                )
            );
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

    // Partial: upstream reads the services each admin engine start got, which the port's engines are not handed (#4421); the context's
    // own tools stand for them.
    // The admin target's app is served by its own service, where upstream's engine holds it: the context opens at the service's URL.
    [Fact]
    public async Task Partial_Allows_cross_target_launch_when_the_destination_target_is_active_with_an_autoStart_false_service_and_passes_only_the_destination_services()
    {
        var project = RunProject.CreateProject();
        var seen = "";
        var model = new FakeLoopModel(call =>
            call.ToolResults is { Count: 0 }
                ? ModelResponses.Call("read_services", new { })
                : ModelResponses.Done("passed", call.LastToolResult ?? "nothing read")
        );
        // The tool answers with the services its factory got: the ones of the client that offers it.
        AgentToolFactory readServices = services => new AgentTool(
            "reads the services",
            JsonNode.Parse("""{ "type": "object", "properties": {} }""")!.AsObject(),
            false,
            (_, _) =>
                Task.FromResult(
                    string.Join(",", services.Keys.Order(StringComparer.Ordinal))
                        + " "
                        + services.Get<Labelled>(services.Keys.Order(StringComparer.Ordinal).First()).Label
                )
        );
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("launches active admin target", async session =>
                        {
                            var guest = await session.LaunchAsync(
                                new TestLaunchOptions { Name = "admin-guest", Target = "admin" }
                            );
                            await guest.App.OpenAsync();
                            Assert.Equal(session.Context.Context!.Platform, guest.Platform);
                            seen = (await guest.Agent.ActAsync("read the services")).Summary;
                        }) { Targets = ["site"] }, new("keeps admin active in the run", async session => await session.App.OpenAsync()) { Targets = ["admin"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Definition: new CoreFakeEngine().Engine),
                        ["admin"] = new(Definition: new CoreFakeEngine().Engine),
                    },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new()
                        {
                            Model = model.Model,
                            ToolFactories = new Dictionary<string, AgentToolFactory>
                            {
                                ["read_services"] = readServices,
                            },
                        },
                    },
                    Services = new Dictionary<string, Service>(StringComparer.Ordinal)
                    {
                        ["siteOnly"] = Define.DefineService<object>(
                            _ => Yielding(new Labelled("site-only", "https://site.test")),
                            autoStart: false
                        ),
                        ["adminOnly"] = Define.DefineService<object>(
                            _ => Yielding(new Labelled("admin-only", "https://admin.test")),
                            autoStart: false
                        ),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" }, "needs": { "siteOnly": {} } },
                        { "name": "admin", "app": { "service": "adminOnly" }, "needs": { "adminOnly": {} } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            var attempt = FailOnAppErrorKit.ResultOf(outcome, "site", "launches active admin target").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Equal("adminOnly admin-only", seen);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private sealed record Labelled(string Label, string Url);

    private static async IAsyncEnumerable<object> Yielding(object value)
    {
        await Task.Yield();
        yield return value;
    }

    [Fact]
    public async Task Reserves_the_target_limit_until_a_dedicated_host_closes_and_releases_it_after_a_failed_start()
    {
        var starts = 0;
        var deskEngine = new CoreFakeEngine
        {
            OnPrepareResult = _ => new EnginePrepareResult<object> { ReservedResources = ["desktop"], Limit = 1 },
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
                                await session.LaunchAsync(new TestLaunchOptions { Name = name, Target = target });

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
                        ["site"] = new(Definition: new CoreFakeEngine(state: true).Engine),
                        ["desk"] = new(Definition: deskEngine.Engine),
                        ["alias"] = new(Definition: deskEngine.Engine),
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
        var deskEngine = new CoreFakeEngine { OnPrepareResult = _ => new EnginePrepareResult<object> { Limit = 1 } };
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
                                session.LaunchAsync(new TestLaunchOptions { Name = "other", Target = "desk" })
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
                        ["site"] = new(Definition: new CoreFakeEngine().Engine),
                        ["desk"] = new(Definition: deskEngine.Engine),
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

    [Fact]
    public async Task Keeps_numeric_client_names_separate_from_the_main_video_segments()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Video = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("numeric names", async session =>
                        {
                            foreach (var name in new[] { "001", "002", "1000", "01", "a001", "001a" })
                            {
                                await using var client = await session.LaunchAsync(
                                    new TestLaunchOptions { Name = name }
                                );
                            }
                        })],
                    EngineDefinition = engine.Engine,
                    Config = """{ "cache": "off", "video": "on" }""",
                }
            );

            var result = RunProject.ResultByTitle(outcome, "numeric names");
            Assert.Equal(R.ResultStatus.Passed, result.Status);
            var videos = result.Attempts[0].Artifacts.Where(artifact => artifact.Kind == R.ArtifactKind.Video).ToList();
            Assert.Equal(
                [
                    (null, "001.webm"),
                    ("001", "~001.webm"),
                    ("002", "~002.webm"),
                    ("1000", "~1000.webm"),
                    ("01", "01.webm"),
                    ("a001", "a001.webm"),
                    ("001a", "001a.webm"),
                ],
                videos.Select(video => ((string?)video.Actor, Path.GetFileName(video.Path!)))
            );
            foreach (var video in videos)
            {
                Assert.True(File.Exists(Path.Combine(project.Dir, ".e2e", "results", video.Path!)));
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Includes_late_client_failures_in_the_verdict_before_deciding_retries_and_video_retention()
    {
        var engine = new FakeScreensEngine(new FakeEngineBehavior { Video = true, Navigation = true });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("late callback", async session =>
                        {
                            var bob = await session.LaunchAsync(new TestLaunchOptions { Name = "bob" });
                            engine.Emit(
                                1,
                                new EngineEvent.Failure(new TestException("ASSERTION_FAILED", "late route failure"))
                            );
                            await bob.Screen.NavigateAsync("/");
                        })],
                    EngineDefinition = engine.Engine,
                    Config = """{ "cache": "off", "retries": 1, "video": "retain-on-failure" }""",
                }
            );
            var result = RunProject.ResultByTitle(outcome, "late callback");
            Assert.Equal(
                [R.AttemptStatus.Failed, R.AttemptStatus.Passed],
                result.Attempts.Select(attempt => attempt.Status)
            );
            var first = result.Attempts[0];
            Assert.Equal(R.AttemptCleanup.Complete, first.Cleanup);
            Assert.Equal(R.ErrorPhase.Body, first.Error?.Phase);
            Assert.Contains("late route failure", first.Error?.Message, StringComparison.Ordinal);
            Assert.Contains(first.Artifacts, artifact =>
                artifact.Kind == R.ArtifactKind.Video && artifact.Actor == "bob"
            );
            Assert.DoesNotContain(result.Attempts[1].Artifacts, artifact => artifact.Kind == R.ArtifactKind.Video);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("site")]
    [InlineData("other")]
    public async Task Keeps_notices_and_artifacts_under_the_client_name_after_it_closes_on(string target)
    {
        FakeScreensEngine? engine = null;
        engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Artifacts = true,
                Video = true,
                Navigation = true,
                Counter = true,
                OnOpen = index =>
                {
                    engine!.Emit(index, new EngineEvent.Notice("browser ready"));
                    return Task.CompletedTask;
                },
                OnNavigate = index => engine!.EmitDownloadAsync(index, "report body", "report.txt"),
            }
        );
        var notices = new List<string>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("notices", runEvent =>
            {
                if (runEvent.Fact is R.NoticeEvent { Message: var message })
                {
                    lock (notices)
                    {
                        notices.Add(message);
                    }
                }
            }));
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("receipt", async session =>
                        {
                            var buyer = await session.LaunchAsync(
                                new TestLaunchOptions { Name = "buyer", Target = target }
                            );
                            await buyer.Screen.NavigateAsync("/");
                            await buyer.Screen.ScreenshotAsync("receipt");
                            await buyer.CloseAsync();
                        }) { Targets = ["site"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Definition: engine.Engine),
                        ["other"] = new(Definition: engine.Engine),
                    },
                    Config = """
                    {
                      "video": "on",
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "other", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                }
            );

            var attempt = FailOnAppErrorKit.ResultOf(outcome, "site", "receipt").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            lock (notices)
            {
                Assert.Contains(notices, notice =>
                    notice.EndsWith("context \"buyer\": browser ready", StringComparison.Ordinal)
                );
            }

            var files = attempt
                .Artifacts.Where(artifact => artifact.Actor == "buyer")
                .Select(artifact => artifact.Path!)
                .Order(StringComparer.Ordinal)
                .ToList();
            Assert.Collection(
                files,
                file => Assert.Matches(@"/contexts/buyer/downloads/001\.txt\z", file),
                file => Assert.Matches(@"/contexts/buyer/screenshots/001-receipt\.png\z", file),
                file => Assert.Matches(@"/video/buyer\.webm\z", file)
            );
            var results = Path.Combine(project.Dir, ".e2e", "results");
            foreach (var file in files)
            {
                Assert.True(File.Exists(Path.Combine(results, file)));
            }

            Assert.Equal(
                "report body",
                await File.ReadAllTextAsync(
                    Path.Combine(results, files.Single(file => file.EndsWith(".txt", StringComparison.Ordinal)))
                )
            );
            ReportSchema.AssertValidReport(outcome.Document!);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Reports_a_failed_release_even_if_the_test_catches_a_startup_failure_on_another_target()
    {
        var phone = new CoreFakeEngine
        {
            OnPrepareResult = _ => new EnginePrepareResult<object> { Workers = [new object()] },
            OnEngineStart = () => throw new InvalidOperationException("startup failed"),
            OnPrepareDispose = () => throw new InvalidOperationException("could not release device"),
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("caught startup", async session =>
                        {
                            var failed = await Assert.ThrowsAnyAsync<Exception>(() =>
                                session.LaunchAsync(new TestLaunchOptions { Name = "buyer", Target = "phone" })
                            );
                            Assert.Contains("startup failed", failed.Message, StringComparison.Ordinal);
                        }) { Targets = ["site"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["site"] = new(Definition: new CoreFakeEngine().Engine),
                        ["phone"] = new(Definition: phone.Engine),
                    },
                    Config = """
                    {
                      "targets": [
                        { "name": "site", "app": { "url": "https://counter.test" } },
                        { "name": "phone", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                }
            );

            var attempt = FailOnAppErrorKit.ResultOf(outcome, "site", "caught startup").Attempts[0];
            Assert.Null(attempt.Error);
            Assert.Equal(R.AttemptCleanup.Failed, attempt.Cleanup);
            Assert.Contains(attempt.SecondaryErrors, error =>
                error.Message.Contains("could not release device", StringComparison.Ordinal)
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Closing_another_context_leaves_unfinished_uploads_with_the_attempt()
    {
        var primaryClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Artifacts = true,
                Navigation = true,
                OnClose = index =>
                {
                    if (index == 0)
                    {
                        primaryClosed.TrySetResult();
                    }
                },
            }
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("upload", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.ScreenshotAsync("primary");
                            var other = await session.LaunchAsync(new TestLaunchOptions { Name = "other" });
                            await other.CloseAsync();
                        })],
                    EngineDefinition = engine.Engine,
                    ArtifactStore = new GatedStore(primaryClosed.Task),
                    Config = """{ "timeout": 2000, "cleanupTimeout": 1000 }""",
                }
            );

            var attempt = RunProject.ResultByTitle(outcome, "upload").Attempts[0];
            Assert.True(attempt.Status == R.AttemptStatus.Passed, attempt.Error?.Code + ": " + attempt.Error?.Message);
            Assert.Equal(R.AttemptCleanup.Complete, attempt.Cleanup);
            Assert.Equal(
                "store://primary",
                attempt.Artifacts.First(artifact => artifact.Kind == R.ArtifactKind.Screenshot).Ref
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    // Upstream's `store`, whose `put` answers once the test's own context closed.
    private sealed class GatedStore(Task primaryClosed) : IArtifactStore
    {
        public async Task<string> PutAsync(StoredArtifact artifact, CancellationToken cancellationToken)
        {
            await primaryClosed.WaitAsync(cancellationToken);
            return "store://primary";
        }
    }
}
