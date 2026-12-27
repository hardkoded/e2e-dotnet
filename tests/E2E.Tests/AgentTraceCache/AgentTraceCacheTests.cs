// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentTraceCache;

/// <summary>
/// The tests outside any <c>describe</c> of <c>tests/integration/agent-trace-cache.test.ts</c>. Upstream runs a test project
/// through the runner. The port runs the same step in a launched context.
/// </summary>
public sealed class AgentTraceCacheTests
{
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
