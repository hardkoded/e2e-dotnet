// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;

namespace E2E.Tests.CoreLaunchLifecycle;

/// <summary>
/// Upstream's <c>describe('context.agent cache')</c>, nested in <c>describe('@e2e-dev/core launch lifecycle')</c>
/// (<c>tests/integration/core-launch-lifecycle.test.ts</c>): the replay cache of a launched context's agent.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ContextAgentCacheTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-lifecycle-cache-").FullName;
    private readonly List<Context> _launched = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var opened in _launched)
        {
            try
            {
                await opened.CloseAsync();
            }
            catch (Exception cause)
            {
                // Closing is checked by the tests that look at it.
                _ = cause;
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    private async Task<Context> Host(Engine<object> engine, LaunchOptions options)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            options with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = options.Env ?? new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    private static string[] Recordings(string cacheDir) =>
        Directory.Exists(cacheDir)
            ? [.. Directory.EnumerateFiles(cacheDir, RecordingFiles.Pattern, SearchOption.AllDirectories)]
            : [];

    private static async Task<string?> Checkout(Context session, string agent = "default")
    {
        await session.Screen.NavigateAsync("/");
        var result = await session.Agent.ActAsync("checkout with the coupon", new ActOptions { Agent = agent });
        await session.Screen.GetByRole("status", "Paid").WaitForAsync();
        return result.Cache?.Mode;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReplaysTheRecoveryTapAfterARefusedDismissalAndStopsAfterAnUnverifiedOne(bool refused)
    {
        var taps = new List<string>();
        var engine = new Engine<object>
        {
            Name = "keyboard-drag",
            Version = "1",
            Platform = "fixture",
            AppIdentity = (_, _) => "keyboard-drag",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ => Task.FromResult(KeyboardHandle(refused, taps)),
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };
        var executor = new TestExecutor("keyboard-recovery", async (context, _) =>
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => context.Actions.DismissKeyboardAsync());
            Assert.Contains(
                refused ? "no safe drag point" : "keyboard still open after drag",
                failure.Message,
                StringComparison.Ordinal
            );
            Assert.Contains("Exposed", (await context.ObserveAsync()).Text, StringComparison.Ordinal);
            await context.Actions.TapAtAsync(new Point(100, 720));
            return new StepVerdict(
                StepVerdictStatus.Passed,
                "submitted",
                Verify:
                [
                    new ReplayCheck
                    {
                        Role = "status",
                        Name = "Submitted",
                        Check = "visible",
                    },
                ]
            );
        });
        var cacheDir = Path.Combine(_dir, "cache");

        foreach (var replay in new[] { false, true })
        {
            var strict = replay && refused;
            await using var session = await Host(
                engine,
                new LaunchOptions
                {
                    Cache = new CacheConfig
                    {
                        Directory = cacheDir,
                        Mode = CacheMode.ReadWrite,
                        Strict = strict,
                    },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );
            var result = await session.Agent.ActAsync("submit");
            await session.Screen.GetByRole("status", "Submitted").WaitForAsync();
            if (strict)
            {
                Assert.Equal("self-finalized", result.Cache?.Mode);
            }
            else
            {
                Assert.Equal("no-entry", result.Cache?.Reason);
            }
        }

        Assert.Equal(["Exposed", "Exposed"], taps);
    }

    // A form whose Submit sits under the keyboard: a refused dismissal changes nothing, an unverified one uncovers it.
    private static EngineSessionHandle KeyboardHandle(bool refused, List<string> taps)
    {
        var state = refused ? "Exposed" : "Covered";
        SemanticNode Status() => new(new NodeRef("status", ""), "status", state);
        return new EngineSessionHandle
        {
            Observe = (_, _) =>
                Task.FromResult(
                    new EngineSnapshot(Status(), new E2E.Reports.ViewportSize { Width = 390, Height = 844 })
                    {
                        Location = "fixture:form",
                    }
                ),
            Locate = (_, _) => Task.FromResult<IReadOnlyList<SemanticNode>>(state == "Submitted" ? [Status()] : []),
            PointerActions = new EnginePointerActions { Kinds = ["tap"] },
            PerformAt = (_, _, _) =>
            {
                taps.Add(state);
                state = "Submitted";
                return Task.CompletedTask;
            },
            Keyboard = new EngineKeyboard
            {
                Type = (_, _) => Task.CompletedTask,
                Press = (_, _) => Task.CompletedTask,
                Dismiss = _ =>
                {
                    if (refused)
                    {
                        throw new EngineException("UNSUPPORTED_CAPABILITY", "no safe drag point", retryable: false);
                    }

                    state = "Exposed";
                    throw new EngineException(
                        "UNSUPPORTED_CAPABILITY",
                        "keyboard still open after drag",
                        retryable: false,
                        new EngineException("ACTION_MAY_HAVE_COMMITTED", "drag sent", retryable: false)
                    );
                },
            },
        };
    }

    [Fact]
    public async Task IsolatesRecordingsByContextAndAgentNameIncludingOutsideATest()
    {
        var cacheDir = Path.Combine(_dir, "cache");
        var (executor, calls) = ContextAgentTests.Scripted();
        await using var runtime = Launch.Prepare(
            DocumentEngine.Create(ContextAgentTests.Shop()),
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Cache = new CacheConfig { Directory = cacheDir, Mode = CacheMode.ReadWrite },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = executor },
                    ["express"] = new AgentOptions { Executor = executor },
                },
            }
        );

        async Task<string?> Round(string? name = null, string? agent = null)
        {
            await using var session = await Launch.LaunchAsync(runtime, new ContextOptions { Name = name });
            return await Checkout(session, agent ?? "default");
        }

        foreach (var mode in new[] { "missed", "self-finalized" })
        {
            Assert.Equal(mode, await Round());
            Assert.Equal(mode, await Round("checkout"));
            Assert.Equal(mode, await Round("checkout", "express"));
            Assert.Equal(mode, await Round("coupon"));
        }

        Assert.Equal(4, calls());
        Assert.Equal(4, Recordings(cacheDir).Length);
    }

    [Fact]
    public async Task UsesTheLiveRedactionLedgerForTheAgentContext()
    {
        var cacheDir = Path.Combine(_dir, "cache");

        async Task<string?> Round(string token)
        {
            var (executor, _) = ContextAgentTests.Scripted();
            await using var opened = await Host(
                DocumentEngine.Create(ContextAgentTests.Shop()),
                new LaunchOptions
                {
                    Secrets = new Dictionary<string, string?> { ["TOKEN"] = token },
                    Cache = new CacheConfig { Directory = cacheDir, Mode = CacheMode.ReadWrite },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor, Context = $"Sign in with {token}." },
                    },
                }
            );
            return await Checkout(opened);
        }

        Assert.Equal("missed", await Round("first-token-1234"));
        Assert.Equal("self-finalized", await Round("second-token-5678"));
        Assert.Single(Recordings(cacheDir));
    }

    [Fact]
    public async Task HonorsCiDefaultsExplicitModesAndE2E_CACHE_DIR()
    {
        var cacheDir = Path.Combine(_dir, "from-env");
        var env = new Dictionary<string, string?> { ["CI"] = "true", ["E2E_CACHE_DIR"] = cacheDir };

        async Task<string?> Round(CacheConfig? cache)
        {
            var (executor, _) = ContextAgentTests.Scripted();
            await using var root = await Host(
                DocumentEngine.Create(ContextAgentTests.Shop()),
                new LaunchOptions
                {
                    Env = env,
                    Cache = cache,
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );
            await using var session = await root.CreateAsync(new ContextOptions());
            return await Checkout(session);
        }

        Assert.Equal("missed", await Round(new CacheConfig()));
        Assert.Empty(Recordings(cacheDir));
        Assert.Equal("missed", await Round(CacheMode.ReadWrite));
        Assert.Single(Recordings(cacheDir));
        Assert.Equal("self-finalized", await Round(new CacheConfig()));
        Assert.Null(await Round(CacheMode.Off));
    }
}
