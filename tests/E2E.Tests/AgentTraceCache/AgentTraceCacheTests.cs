// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentTraceCache;

/// <summary>
/// The tests outside any <c>describe</c> of <c>tests/integration/agent-trace-cache.test.ts</c>. Upstream runs a test project
/// through the runner. The port runs the same step in a launched context for the partial trace, and the probe project's suite
/// through the runner for the assertion cache tests.
/// </summary>
public sealed class AgentTraceCacheTests
{
    private static readonly byte[] TinyPng = CreateTinyPng();

    [Fact]
    public async Task Keeps_unique_values_and_registered_secrets_out_of_assertion_recordings()
    {
        var project = RunProject.CreateProject();
        var model = new ScriptedModel(request => AssertionHolds(request, "Increment is visible"));
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("counter", async session =>
                        {
                            await session.Screen.NavigateAsync("/");
                            await session.Agent.AssertAsync(
                                "The Increment button is visible for account private-token-987"
                            );
                            await session.Agent.AssertAsync(
                                "The Increment button is visible",
                                new AssertOptions { Agent = "account" }
                            );
                            await session.Agent.AssertAsync(
                                "The {control} button is visible",
                                new AssertOptions
                                {
                                    Params = new Dictionary<string, object?>
                                    {
                                        ["control"] = Values.Unique("Increment"),
                                    },
                                }
                            );
                            await Expect.That(session.Screen.GetByRole("button", "Increment")).ToBeVisibleAsync();
                        })],
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                    Config = """{ "secrets": { "account": "private-token-987" }, "cache": { "mode": "read-write" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Model = model },
                        ["account"] = new AgentOptions { Model = model, Context = "Account private-token-987" },
                    },
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            Assert.Empty(Entries(project));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Leaves_the_judge_time_to_verify_an_assertion_when_the_cache_store_stalls()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-stalled-assertion-").FullName;
        using var release = new ManualResetEventSlim();
        var reads = 0;
        try
        {
            var model = new ScriptedModel(_ => AssertionJudgment("holds", "The counter shows 0"));
            await using var session = await Launch.LaunchAsync(
                DocumentEngine.Create(CounterPage.World()),
                new LaunchOptions
                {
                    App = new LaunchApp { Url = "https://counter.test" },
                    Cwd = directory,
                    Env = new Dictionary<string, string?>(),
                    Cache = new CacheConfig
                    {
                        Directory = Path.Combine(directory, "cache"),
                        Mode = CacheMode.ReadWrite,
                        Store = new StalledCache(release, () => Interlocked.Increment(ref reads)),
                    },
                    Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model } },
                }
            );

            await session.Screen.NavigateAsync("/");
            await session.Agent.AssertAsync(
                "The counter is zero",
                new AssertOptions { Timeout = TimeSpan.FromMilliseconds(4000) }
            );

            Assert.Equal(1, reads);
        }
        finally
        {
            release.Set();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rechecks_a_cached_assertion_when_an_unselected_part_of_the_evidence_changes()
    {
        var project = RunProject.CreateProject();
        const string statement = "Increment is visible and the counter is zero";
        var calls = 0;
        var tapped = false;
        var expectedText = "0";
        var model = new ScriptedModel(request =>
        {
            calls++;
            return calls == 2
                ? AssertionJudgment("fails", "The counter has changed")
                : AssertionHolds(request, "Increment is visible with a zero count");
        });
        InMemoryTest Test() => new("counter", async session =>
            {
                await session.Screen.NavigateAsync("/");
                if (tapped)
                {
                    await session.Screen.GetByRole("button", "Increment").TapAsync();
                }

                await session.Agent.AssertAsync(statement);
                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync(expectedText);
            });
        RunProjectOptions Options(bool strict) =>
            new()
            {
                Tests = [Test()],
                EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                Config = strict
                    ? """{ "cache": { "mode": "read-write", "strict": true } }"""
                    : """{ "cache": { "mode": "read-write" } }""",
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model } },
            };
        try
        {
            var first = await RunProject.RunExistingAsync(project, Options(strict: false));
            Assert.Equal(0, first.ExitCode);
            var file = Assert.Single(Entries(project));
            var recorded = (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file));
            var yaml = recorded.Text;
            Assert.Contains("prompt: " + statement, yaml, StringComparison.Ordinal);
            Assert.Contains("  evidence: ", yaml, StringComparison.Ordinal);
            Assert.DoesNotMatch(
                new Regex(
                    "^(?:steps|summary|executor|recordedFor|keyedBy|  call|  context):",
                    RegexOptions.Multiline | RegexOptions.CultureInvariant
                ),
                yaml
            );

            var hit = await RunProject.RunExistingAsync(project, Options(strict: true));
            Assert.Equal(0, hit.ExitCode);
            ReportSchema.AssertValidReport(hit.Document!);
            Assert.Equal(1, calls);

            tapped = true;
            var changed = await RunProject.RunExistingAsync(project, Options(strict: true));
            Assert.Contains(
                "The counter has changed",
                RunProject.ResultByTitle(changed, "counter").Attempts[0]?.Error?.Message,
                StringComparison.Ordinal
            );
            Assert.Equal(2, calls);
            Assert.Equal(recorded, (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file)));

            expectedText = "1";
            var varied = await RunProject.RunExistingAsync(project, Options(strict: false));
            Assert.Equal(0, varied.ExitCode);
            Assert.Equal(3, calls);
            var cached = Assert
                .Single(RunProject.ResultByTitle(varied, "counter").Attempts[0].Steps, step =>
                    step.Api == "agent.assert"
                )
                .Cache;
            Assert.Equal(
                (E2E.Reports.CacheMode.Missed, E2E.Reports.CacheMissReason.EndMismatch),
                (cached?.Mode, cached?.Reason)
            );
            Assert.Contains("Delete the recording", cached?.Detail, StringComparison.Ordinal);
            Assert.Equal(recorded, (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file)));

            var failedOnce = false;
            var retryModel = new ScriptedModel(request =>
            {
                calls++;
                if (!failedOnce)
                {
                    failedOnce = true;
                    return AssertionJudgment("fails", "transient mismatch");
                }

                return AssertionHolds(request, "Increment is visible");
            });
            var retried = await RunProject.RunExistingAsync(
                project,
                Options(strict: false) with
                {
                    Config = """{ "cache": { "mode": "read-write" }, "retries": 1 }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Model = retryModel },
                    },
                }
            );
            Assert.Equal(0, retried.ExitCode);
            Assert.Equal(2, RunProject.ResultByTitle(retried, "counter").Attempts.Count);
            Assert.Equal(recorded, (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file)));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Writes_an_assertion_recording_only_for_a_passing_judgment_in_read_write_mode_and_judges_a_screenshot_only_assertion_live()
    {
        var project = RunProject.CreateProject();
        var holds = false;
        var calls = 0;
        var visionOnly = false;
        var model = new ScriptedModel(request =>
        {
            calls++;
            var prompt = request.Messages.Count > 0 ? request.Messages[0].Content ?? "" : "";
            if (!prompt.Contains("button \"Increment\"", StringComparison.Ordinal))
            {
                return AssertionJudgment("holds", "The screenshot shows Increment");
            }

            return AssertionJudgment(
                holds ? "holds" : "fails",
                "Looked for Increment",
                NodeIdFor(prompt, "button \"Increment\""),
                "exact"
            );
        });
        InMemoryTest Test() => new("counter", async session =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.AssertAsync(
                    "The Increment button is visible",
                    visionOnly ? new AssertOptions { Vision = VisionMode.Only } : null
                );
                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("0");
            });
        async Task<(int ExitCode, int Calls, int Recordings)> RunAsync(CacheMode mode)
        {
            calls = 0;
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [Test()],
                    EngineDefinition = WithPixels(DocumentEngine.Create(CounterPage.World())),
                    Config =
                        mode == CacheMode.ReadWrite
                            ? """{ "cache": { "mode": "read-write" } }"""
                            : """{ "cache": { "mode": "read-only" } }""",
                    Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Model = model } },
                }
            );
            return (outcome.ExitCode, calls, Entries(project).Length);
        }

        try
        {
            Assert.Equal((1, 1, 0), await RunAsync(CacheMode.ReadWrite));
            holds = true;
            Assert.Equal((0, 1, 0), await RunAsync(CacheMode.ReadOnly));
            Assert.Equal((0, 1, 1), await RunAsync(CacheMode.ReadWrite));
            Assert.Equal((0, 0, 1), await RunAsync(CacheMode.ReadOnly));

            var file = Assert.Single(Entries(project));
            var recorded = (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file));
            visionOnly = true;
            Assert.Equal((0, 1, 1), await RunAsync(CacheMode.ReadWrite));
            Assert.Equal(recorded, (Text: File.ReadAllText(file), Written: File.GetLastWriteTimeUtc(file)));
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Does_not_save_a_partial_trace_when_the_engine_lost_the_first_tap_acknowledgement()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-lost-ack-").FullName;
        try
        {
            var taps = 0;
            var count = 0;
            var engine = new Engine<object>
            {
                Name = "counter",
                Version = "1",
                Platform = "fixture",
                AppIdentity = (_, _) => "counter",
                Start = _ =>
                    Task.FromResult(
                        new EngineWorker
                        {
                            Open = _ =>
                                Task.FromResult(
                                    new EngineSessionHandle
                                    {
                                        Observe = (_, _) => Task.FromResult(Counter(count)),
                                        Locate = (_, _) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
                                        Actions = new EngineActions { Kinds = ["tap"] },
                                        Perform = (_, _, _) =>
                                        {
                                            if (++taps == 1)
                                            {
                                                throw new EngineException(
                                                    "ENGINE_FAILURE",
                                                    "Lost acknowledgement",
                                                    retryable: false
                                                );
                                            }

                                            count++;
                                            return Task.CompletedTask;
                                        },
                                    }
                                ),
                            Dispose = _ => Task.CompletedTask,
                        }
                    ),
            };
            var executor = new TestExecutor("recover-counter", async (context, _) =>
            {
                async Task Tap() =>
                    await context.Actions.TapAsync(
                        ExecutorKit.TargetFor((await context.ObserveAsync()).Text, "button \"Increment\"")
                    );
                await Assert.ThrowsAnyAsync<Exception>(Tap);
                await Tap();
                return ExecutorKit.Passed("Counter reached two");
            });
            await using var session = await Launch.LaunchAsync(
                engine,
                new LaunchOptions
                {
                    App = new LaunchApp { Url = "http://127.0.0.1:4500" },
                    Cwd = directory,
                    Env = new Dictionary<string, string?>(),
                    Cache = new CacheConfig
                    {
                        Directory = Path.Combine(directory, "cache"),
                        Mode = CacheMode.ReadWrite,
                    },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );

            var result = await session.Agent.ActAsync("increment the counter");

            Assert.Contains("could not confirm an action", result.Cache?.Detail, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(directory, "cache")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string[] Entries(FixtureProject project)
    {
        var directory = Path.Combine(project.Dir, ".e2e", "cache");
        return
        [
            .. Directory.Exists(directory)
                ? Directory.GetFiles(directory, RecordingFiles.Pattern, SearchOption.AllDirectories)
                : [],
        ];
    }

    private static string NodeIdFor(string prompt, string description)
    {
        var match = Regex.Match(
            prompt,
            @"^\s*#(?<id>\S+) " + Regex.Escape(description),
            RegexOptions.Multiline | RegexOptions.CultureInvariant
        );
        Assert.True(match.Success, "no observed node reads " + description + ":\n" + prompt);
        return match.Groups["id"].Value;
    }

    private static ModelResponse AssertionHolds(ModelRequest request, string explanation)
    {
        var prompt = request.Messages.Count > 0 ? request.Messages[0].Content ?? "" : "";
        return AssertionJudgment("holds", explanation, NodeIdFor(prompt, "button \"Increment\""), "exact");
    }

    private static ModelResponse AssertionJudgment(
        string verdict,
        string explanation,
        string? node = null,
        string? check = null
    )
    {
        var body = new JsonObject
        {
            ["protocolVersion"] = "agent-judgment-2",
            ["verdict"] = verdict,
            ["explanation"] = explanation,
        };
        if (node is not null && check is not null)
        {
            body["verify"] = new JsonArray(new JsonObject { ["node"] = node, ["check"] = check });
        }

        return new ModelResponse { Content = body.ToJsonString() };
    }

    private static byte[] CreateTinyPng()
    {
        var data = new byte[2 * 2 * 4];
        for (var at = 0; at < data.Length; at += 4)
        {
            data[at + 3] = 255;
        }

        return ImageOps.EncodePng(new RgbaImage(2, 2, data));
    }

    // An engine over the document engine that answers a look asking for pixels with a tiny screenshot of its own.
    private static Engine<object> WithPixels(Engine<object> inner) => EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            return handle with
            {
                Observe = async (options, call) =>
                {
                    var snapshot = await observe(options, call).ConfigureAwait(false);
                    return options?.Pixels == true && snapshot.Pixels is null
                        ? snapshot with
                        {
                            Pixels = new ObservationPixels(TinyPng, "image/png", 2, 2, 1),
                            MaskedRegionCount = 0,
                        }
                        : snapshot;
                },
            };
        });

    /// <summary>A store whose read blocks until the test releases it (upstream's never-resolving read).</summary>
    private sealed class StalledCache(ManualResetEventSlim release, Action onRead) : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key)
        {
            onRead();
            release.Wait(TimeSpan.FromSeconds(60));
            return new CacheLookup { Reason = "no-entry" };
        }

        public int? Write(string key, CacheEntry entry) => null;

        public void Delete(string key) { }
    }

    private static EngineSnapshot Counter(int count) =>
        new(
            new SemanticNode(
                new NodeRef("root", ""),
                "document",
                Children:
                [
                    new SemanticNode(new NodeRef("increment", ""), "button", "Increment"),
                    new SemanticNode(
                        new NodeRef("counter", ""),
                        "status",
                        "Counter",
                        Text: count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    ),
                ]
            ),
            new E2E.Reports.ViewportSize { Width = 390, Height = 844 }
        )
        {
            Location = "fixture:counter",
        };
}
