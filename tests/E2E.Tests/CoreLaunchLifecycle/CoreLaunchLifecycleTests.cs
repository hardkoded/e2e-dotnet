// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.CoreLaunchLifecycle;

/// <summary>
/// Upstream's <c>describe('@e2e-dev/core launch lifecycle')</c> (<c>tests/integration/core-launch-lifecycle.test.ts</c>): cancellation, cleanup,
/// storage expiry, secrets and replay on launched contexts. Its nested <c>describe('context.agent cache')</c> is <see cref="ContextAgentCacheTests"/>.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class CoreLaunchLifecycleTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-lifecycle-").FullName;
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

    private LaunchOptions Options(LaunchOptions? options = null) =>
        (options ?? new LaunchOptions()) with
        {
            App = options?.App ?? FakeApp,
            Cwd = _dir,
            Env = options?.Env ?? new Dictionary<string, string?>(),
        };

    private async Task<Context> Host(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(engine, Options(options));
        _launched.Add(opened);
        return opened;
    }

    private async Task<Context> Host(Engine<object> engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(engine, Options(options));
        _launched.Add(opened);
        return opened;
    }

    /// <summary>The messages of what a close threw: upstream's <c>errors</c> of the <c>AggregateError</c>.</summary>
    private static string[] ErrorsOf(Exception failure) =>
        failure is AggregateException aggregate
            ? [.. aggregate.Flatten().InnerExceptions.Select(inner => inner.Message)]
            : [failure.Message];

    private static async Task<Exception> FailureOf(Task call)
    {
        try
        {
            await call.WaitAsync(TimeSpan.FromSeconds(20));
        }
        catch (TimeoutException)
        {
            throw;
        }
        catch (Exception cause)
        {
            return cause;
        }

        throw new Xunit.Sdk.XunitException("the call did not fail");
    }

    private static string CodeOf(Exception failure) => Assert.IsAssignableFrom<E2EException>(failure).Code;

    private PreparedEngine Prepare(RuntimeFake fake, TimeSpan timeout) =>
        Launch.Prepare(
            fake.Engine,
            new PrepareOptions
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Timeout = timeout,
            }
        );

    private PreparedEngine Prepare(CoreFakeEngine engine) =>
        Launch.Prepare(
            (IEngine)engine,
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );

    [Fact]
    public async Task RefusesAnAbortedSignalWithCANCELLEDBeforeTheEnginePreparesForDirectAndPreparedLaunches()
    {
        var fake = new CoreFakeEngine();
        var aborted = new CancellationToken(canceled: true);
        var direct = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Host(fake, new LaunchOptions { Signal = aborted })
        );
        Assert.Equal("CANCELLED", direct.Code);
        Assert.Empty(fake.Events);
        await using var runtime = Prepare(fake);
        var shared = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Signal = aborted })
        );
        Assert.Equal("CANCELLED", shared.Code);
        Assert.Empty(fake.Events);
        await Launch.LaunchAsync(runtime);
        Assert.Equal(1, fake.Starts);
    }

    [Fact]
    public async Task BlocksReuseWhileATimedOutLaunchStillHoldsItsSlot()
    {
        var resume = new Gate();
        var fake = new RuntimeFake { OnOpen = _ => resume.Task };
        var runtime = Prepare(fake, TimeSpan.FromMilliseconds(100));
        try
        {
            Assert.Equal("ENVIRONMENT_UNAVAILABLE", CodeOf(await FailureOf(Launch.LaunchAsync(runtime))));
            Assert.Equal("ENGINE_FAILURE", CodeOf(await FailureOf(Launch.LaunchAsync(runtime))));
            Assert.Equal(1, fake.Opens);
        }
        finally
        {
            resume.Open();
            await runtime.DisposeAsync();
        }

        Assert.Equal(1, fake.Closes);
    }

    // .NET-only: the same for an engine that is an IEngine, whose sessions the host does not keep between attempts.
    [Fact]
    public async Task BlocksReuseWhileATimedOutLaunchOfAnInTreeEngineStillHoldsItsSlot()
    {
        var resume = new Gate();
        var fake = new CoreFakeEngine { OnOpenAt = _ => resume.Task };
        var runtime = Launch.Prepare(
            (IEngine)fake,
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Timeout = TimeSpan.FromMilliseconds(100),
            }
        );
        try
        {
            await FailureOf(Launch.LaunchAsync(runtime));
            Assert.Equal("ENGINE_FAILURE", CodeOf(await FailureOf(Launch.LaunchAsync(runtime))));
            Assert.Equal(1, fake.Starts);
        }
        finally
        {
            resume.Open();
            // The cut-off attempt's own end is not what this test checks.
            await Record.ExceptionAsync(() => runtime.DisposeAsync().AsTask());
        }
    }

    [Fact]
    public async Task ReportsAFailedCloseWhenTheRuntimeArrivesAfterTheLaunchTimeout()
    {
        var fake = new RuntimeFake
        {
            // The start outlasts the launch timeout and hands the runtime over once its token is cancelled.
            OnStart = async token =>
            {
                var aborted = new Gate();
                await using var registration = token.Register(aborted.Open);
                await aborted.Task;
            },
            OnDispose = () => throw new InvalidOperationException("late close failed"),
        };
        var runtime = Prepare(fake, TimeSpan.FromMilliseconds(200));
        Assert.Equal("ENVIRONMENT_UNAVAILABLE", CodeOf(await FailureOf(Launch.LaunchAsync(runtime))));
        var disposal = await FailureOf(runtime.DisposeAsync().AsTask());
        Assert.Contains(ErrorsOf(disposal), message => message.Contains("late close failed", StringComparison.Ordinal));
    }

    // .NET-only: upstream's lifecycle waits for an open a caller cancelled, so one that stops when told leaves the runtime usable.
    [Fact]
    public async Task KeepsTheRuntimeUsableWhenACancelledOpenStops()
    {
        var opening = new Gate();
        var block = true;
        var fake = new RuntimeFake
        {
            OnOpen = async token =>
            {
                if (!block)
                {
                    return;
                }

                opening.Open();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
        };
        await using var runtime = Prepare(fake, TimeSpan.FromSeconds(30));
        using var caller = new CancellationTokenSource();
        var first = Launch.LaunchAsync(runtime, new ContextOptions { Signal = caller.Token });
        await opening.Task.WaitAsync(TimeSpan.FromSeconds(10));
        block = false;
        await caller.CancelAsync();
        await FailureOf(first);
        await using var second = await Launch.LaunchAsync(runtime);
        Assert.Equal(2, fake.Opens);
    }

    [Fact]
    public async Task ReportsFailedStartupCleanupToTheRuntimeOwnerOrTheDirectCaller()
    {
        var fake = new CoreFakeEngine
        {
            OnPrepare = _ => throw new InvalidOperationException("startup failed"),
            OnDispose = () => throw new InvalidOperationException("release failed"),
        };
        var runtime = Prepare(fake);
        var startup = await FailureOf(Launch.LaunchAsync(runtime));
        Assert.Contains("startup failed", startup.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("release failed", startup.Message, StringComparison.Ordinal);
        var disposal = await FailureOf(runtime.DisposeAsync().AsTask());
        Assert.Contains(ErrorsOf(disposal), message => message.Contains("release failed", StringComparison.Ordinal));
        // A fresh engine: the port refuses to reuse an instance whose last shutdown failed.
        var direct = await FailureOf(
            Host(new CoreFakeEngine { OnPrepare = fake.OnPrepare, OnDispose = fake.OnDispose })
        );
        Assert.Contains("startup failed", direct.Message, StringComparison.Ordinal);
        Assert.Contains("release failed", direct.Message, StringComparison.Ordinal);
        var message = ErrorSerializer.Classify(direct).Message;
        Assert.Equal(1, message.Split("startup failed").Length - 1);
        Assert.Contains("release failed", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepsStartingTheSharedEngineWhenTheFirstCallerCancels()
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var fake = new CoreFakeEngine
        {
            OnPrepare = _ =>
            {
                starting.SetResult();
                release.Wait(TimeSpan.FromSeconds(20));
            },
        };
        await using var runtime = Prepare(fake);
        using var controller = new CancellationTokenSource();
        var first = Launch.LaunchAsync(runtime, new ContextOptions { Signal = controller.Token });
        await starting.Task;
        var second = Launch.LaunchAsync(runtime);
        await controller.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAnyAsync<E2EException>(() => first)).Code);
        release.Set();
        await using var context = await second;
        await context.App.OpenAsync();
        Assert.Single(fake.Events, name => name == "init");
        Assert.Equal(1, fake.Starts);
        Assert.Equal(0, fake.Stats().Disposes);
    }

    [Fact]
    public async Task CancelsOnlyTheAffectedContextBeforeAndAfterItsMembersAreBuilt()
    {
        using var aborting = new CancellationTokenSource();
        var fake = new CoreFakeEngine
        {
            OnExtend = index =>
            {
                if (index == 3)
                {
                    aborting.Cancel();
                }
            },
        };
        await using var runtime = Launch.Prepare(
            fake,
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        var context = await Launch.LaunchAsync(runtime);
        using var cancelled = new CancellationTokenSource();
        await using var sibling = await Launch.LaunchAsync(runtime, new ContextOptions { Signal = cancelled.Token });
        // .NET-only: the token the launch call takes reaches the context after it returned, as Signal does.
        using var called = new CancellationTokenSource();
        await using var third = await Launch.LaunchAsync(runtime, cancellationToken: called.Token);
        await cancelled.CancelAsync();
        await called.CancelAsync();
        // A cancelled context's calls surface as a .NET cancellation, where upstream's fail with CANCELLED.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sibling.App.OpenAsync());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => third.App.OpenAsync());
        await context.App.OpenAsync();
        Assert.Equal(3, fake.Starts);
        var building = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Signal = aborting.Token })
        );
        Assert.Equal("CANCELLED", building.Code);
        Assert.Equal(4, fake.Starts);
        Assert.Equal(1, fake.Disposes);
    }

    [Fact]
    public async Task ReportsAQueuedEngineErrorWhenRuntimeDisposeClosesAnOutstandingContext()
    {
        var fake = new CoreFakeEngine();
        var runtime = Prepare(fake);
        var first = await Launch.LaunchAsync(runtime);
        await Launch.LaunchAsync(runtime);
        await first.DisposeAsync();
        fake.Emit(1, new EngineEvent.Failure(new InvalidOperationException("queued route failed")));
        var closing = runtime.DisposeAsync().AsTask();
        var failure = await FailureOf(closing);
        Assert.Contains(ErrorsOf(failure), message =>
            message.Contains("queued route failed", StringComparison.Ordinal)
        );
        Assert.Same(closing, runtime.DisposeAsync().AsTask());
        Assert.Equal(2, fake.Disposes);
        Assert.Equal(1, fake.Stats().Disposes);
    }

    [Fact]
    public async Task RefusesAnAbortedSignalWithCANCELLEDBeforeTheEnginePreparesInLaunchAndCreate()
    {
        var engine = new CoreFakeEngine();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var launch = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Launch.LaunchAsync(engine, Options(new LaunchOptions { Signal = aborted.Token }))
        );
        Assert.Equal("CANCELLED", launch.Code);
        Assert.Empty(engine.Events);
        var context = await Host(engine);
        var create = await Assert.ThrowsAsync<InfrastructureException>(() =>
            context.CreateAsync(new ContextOptions { Signal = aborted.Token })
        );
        Assert.Equal("CANCELLED", create.Code);
        Assert.Equal(1, engine.Starts);
    }

    [Fact]
    public async Task RefusesCreateOnAContextWhoseSignalAbortedAndClosesOneWhoseSignalAbortsWhileItsMembersAreBuilt()
    {
        using var aborting = new CancellationTokenSource();
        var engine = new CoreFakeEngine
        {
            OnExtend = index =>
            {
                if (index == 2)
                {
                    aborting.Cancel();
                }
            },
        };
        var context = await Host(engine);
        using var cancelled = new CancellationTokenSource();
        await using var sibling = await context.CreateAsync(new ContextOptions { Signal = cancelled.Token });
        await cancelled.CancelAsync();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() => sibling.CreateAsync(new ContextOptions()));
        Assert.Equal("CANCELLED", refused.Code);
        Assert.Equal(2, engine.Starts);
        var aborted = await Assert.ThrowsAnyAsync<E2EException>(() =>
            context.CreateAsync(new ContextOptions { Signal = aborting.Token })
        );
        Assert.Equal("CANCELLED", aborted.Code);
        Assert.Equal(3, engine.Starts);
        Assert.Equal(1, engine.Disposes);
    }

    [Fact]
    public async Task JoinsTheCloseAnAbortListenerStartsWhileTheCloseCancelsARunningCall()
    {
        Context? opened = null;
        Task? joined = null;
        var locating = new TaskCompletionSource();
        var engine = new CoreFakeEngine(locate: true)
        {
            OnLocate = (_, call) =>
            {
                var cut = new TaskCompletionSource<IReadOnlyList<SemanticNode>>();
                locating.TrySetResult();
                call.Signal.Register(() =>
                {
                    joined = opened?.CloseAsync();
                    cut.TrySetCanceled(call.Signal);
                });
                return cut.Task;
            },
        };
        var context = await Host(engine);
        opened = context;
        await context.Screen.NavigateAsync("/");
        var running = FailureOf(context.Screen.GetByRole("button", "Send").TapAsync());
        await locating.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var closing = context.CloseAsync();
        await closing;
        var cut = Assert.IsAssignableFrom<E2EException>(await running);
        Assert.Equal("CANCELLED", cut.Code);
        Assert.Same(closing, joined);
        Assert.Equal(1, engine.Disposes);
        Assert.Equal(1, engine.WorkerDisposes);
    }

    [Fact]
    public async Task ReportsEachContextsFailuresOnItsOwnCloseAndWorkerFailuresOnTheLastClose()
    {
        var engine = new CoreFakeEngine
        {
            OnDispose = () => throw new InvalidOperationException("worker cleanup failed"),
        };
        var first = await Host(engine);
        var second = await first.CreateAsync(new ContextOptions());
        engine.Emit(0, new EngineEvent.Failure(new InvalidOperationException("first route failed")));
        engine.Emit(1, new EngineEvent.Failure(new InvalidOperationException("second route failed")));
        var firstErrors = ErrorsOf(await FailureOf(first.CloseAsync()));
        Assert.Single(firstErrors);
        Assert.Contains("first route failed", firstErrors[0], StringComparison.Ordinal);
        Assert.Equal(0, engine.WorkerDisposes);
        var last = second.CloseAsync();
        var lastErrors = ErrorsOf(await FailureOf(last));
        Assert.Equal(2, lastErrors.Length);
        Assert.Contains("second route failed", lastErrors[0], StringComparison.Ordinal);
        Assert.Contains("worker cleanup failed", lastErrors[1], StringComparison.Ordinal);
        Assert.Same(last, second.CloseAsync());
        Assert.Equal(2, engine.Disposes);
        Assert.Equal(1, engine.WorkerDisposes);
    }

    [Fact]
    public async Task ReportsAFailedHandleCloseOnlyToItsOwnerAndKeepsTheSiblingUsable()
    {
        var engine = new CoreFakeEngine
        {
            OnClose = index =>
                index == 0 ? throw new InvalidOperationException("first handle failed to close") : Task.CompletedTask,
        };
        var first = await Host(engine);
        await using var sibling = await first.CreateAsync(new ContextOptions());
        var closing = first.CloseAsync();
        var errors = ErrorsOf(await FailureOf(closing));
        Assert.Single(errors);
        Assert.Contains("first handle failed to close", errors[0], StringComparison.Ordinal);
        Assert.Same(closing, first.CloseAsync());
        Assert.Equal(0, engine.WorkerDisposes);
        await sibling.Screen.NavigateAsync("/");
        await sibling.CloseAsync();
        Assert.Equal(2, engine.Disposes);
        Assert.Equal(1, engine.WorkerDisposes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReportsCleanupOfAFailedCreateOnceWithAnotherContextOpen(bool otherOpen)
    {
        var closing = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var engine = new CoreFakeEngine
        {
            OnExtend = index =>
            {
                if (index == 1)
                {
                    throw new InvalidOperationException("members refused");
                }
            },
            OnClose = async index =>
            {
                if (index != 1)
                {
                    return;
                }

                closing.TrySetResult();
                await release.Task;
                throw new InvalidOperationException("the handle did not close");
            },
        };
        var context = await Host(engine);
        var opening = context.CreateAsync(new ContextOptions());
        await closing.Task.WaitAsync(TimeSpan.FromSeconds(20));
        if (!otherOpen)
        {
            await context.CloseAsync().WaitAsync(TimeSpan.FromSeconds(20));
        }

        release.TrySetResult();
        if (otherOpen)
        {
            var refused = await FailureOf(opening);
            Assert.Contains("members refused", refused.Message, StringComparison.Ordinal);
            await context.Screen.NavigateAsync("/");
            var protocol = await Assert.ThrowsAnyAsync<E2EException>(() => context.CreateAsync(new ContextOptions()));
            Assert.Equal("ENGINE_FAILURE", protocol.Code);
            var errors = ErrorsOf(await FailureOf(context.CloseAsync()));
            Assert.Single(errors);
            Assert.Contains("the handle did not close", errors[0], StringComparison.Ordinal);
        }
        else
        {
            var errors = ErrorsOf(await FailureOf(opening));
            Assert.Equal(2, errors.Length);
            Assert.Contains("members refused", errors[0], StringComparison.Ordinal);
            Assert.Contains("the handle did not close", errors[1], StringComparison.Ordinal);
        }

        Assert.Equal(2, engine.Disposes);
        Assert.Equal(1, engine.WorkerDisposes);
    }

    [Fact]
    public async Task KeepsACaughtModelFailureToItsCallTheCloseSucceedsAndAnotherAgentStillRuns()
    {
        var (brain, _) = ContextAgentTests.Scripted();
        var cacheless = await Host(
            DocumentEngine.Create(ContextAgentTests.Shop()),
            new LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions(),
                    ["working"] = new AgentOptions { Executor = brain },
                },
            }
        );
        await cacheless.Screen.NavigateAsync("/");
        var unavailable = await Assert.ThrowsAnyAsync<E2EException>(() => cacheless.Agent.ActAsync("checkout"));
        Assert.Equal("MODEL_UNAVAILABLE", unavailable.Code);
        Assert.NotNull(await cacheless.Agent.ActAsync("checkout", new ActOptions { Agent = "working" }));
        await cacheless.CloseAsync();
    }

    [Fact]
    public async Task RefusesAToolFactoryInLaunchAgentsSinceAProgramStartsNoServicesForOneToRead()
    {
        var lookup = new AgentTool(
            "looks up",
            new System.Text.Json.Nodes.JsonObject { ["type"] = "object" },
            mutates: false,
            (_, _) => Task.FromResult("found")
        );

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(
                new CoreFakeEngine(),
                Options(
                    new LaunchOptions
                    {
                        Agents = new Dictionary<string, AgentOptions>
                        {
                            ["default"] = new AgentOptions
                            {
                                ToolFactories = new Dictionary<string, AgentToolFactory> { ["lookup"] = _ => lookup },
                            },
                        },
                    }
                )
            )
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("agents.default", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TakesASecretProviderPrefersAValueItWasGivenOverE2ESecretNameAndNamesLaunchSecretsForOneItLacks()
    {
        var fields = new[] { "Token", "Key", "Pin" }.Select(name => new SemanticNode(
            new NodeRef(name.ToLowerInvariant(), ""),
            Role: "textbox",
            Name: name,
            Value: ""
        ));
        var engine = new CoreFakeEngine([.. fields]);
        // An entry left null still reads its E2E_SECRET_<NAME>, beside ones given in code.
        var context = await Host(
            engine,
            new LaunchOptions
            {
                Env = new Dictionary<string, string?>
                {
                    ["E2E_SECRET_TOKEN"] = "from-the-environment",
                    ["E2E_SECRET_KEY"] = "overridden-provider",
                    ["E2E_SECRET_PIN"] = "pin-from-the-environment",
                },
                Secrets = new Dictionary<string, string?> { ["TOKEN"] = "given-in-code", ["PIN"] = null },
                SecretProviders = new Dictionary<string, SecretProvider>
                {
                    ["KEY"] = _ => Task.FromResult("from-a-provider"),
                },
            }
        );
        await context.Screen.NavigateAsync("/");
        await context.Screen.GetByRole("textbox", "Token").FillAsync(context.Secrets.Get("TOKEN"));
        await context.Screen.GetByRole("textbox", "Key").FillAsync(context.Secrets.Get("KEY"));
        await context.Screen.GetByRole("textbox", "Pin").FillAsync(context.Secrets.Get("PIN"));
        Assert.Equal(
            ["given-in-code", "from-a-provider", "pin-from-the-environment"],
            engine.Performed.Select(call => call.Action).OfType<LocatorAction.Fill>().Select(fill => fill.Value)
        );
        var missing = await Assert.ThrowsAsync<TestException>(() =>
            context.Screen.GetByRole("textbox", "Token").FillAsync(context.Secrets.Get("MISSING"))
        );
        Assert.Equal("SECRET_UNAVAILABLE", missing.Code);
        Assert.Contains("launch({ secrets })", missing.Message, StringComparison.Ordinal);
    }

    // .NET-only (no upstream it): the launch's own refusals of a secret given twice, or one left null with no variable set.
    [Fact]
    public async Task RefusesALaunchSecretGivenTwiceOrLeftNullWithNoVariable()
    {
        var twice = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(
                new CoreFakeEngine(),
                Options(
                    new LaunchOptions
                    {
                        Secrets = new Dictionary<string, string?> { ["CODE"] = "one-time-code-1" },
                        SecretProviders = new Dictionary<string, SecretProvider>
                        {
                            ["CODE"] = _ => Task.FromResult("one-time-code-2"),
                        },
                    }
                )
            )
        );
        Assert.Equal("INVALID_CONFIG", twice.Code);
        var unset = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(
                new CoreFakeEngine(),
                Options(
                    new LaunchOptions
                    {
                        Env = new Dictionary<string, string?>(),
                        Secrets = new Dictionary<string, string?> { ["PIN"] = null },
                    }
                )
            )
        );
        Assert.Equal("INVALID_CONFIG", unset.Code);
        Assert.Contains("E2E_SECRET_PIN", unset.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepsAProviderValueRedactedForExistingAndNewContextsUntilRuntimeDispose()
    {
        const string code = "one-time-code-73819";
        var engine = new CoreFakeEngine([
            new SemanticNode(new NodeRef("code", ""), Role: "textbox", Name: "Code", Value: ""),
            new SemanticNode(new NodeRef("echo", ""), Role: "paragraph", Name: "", Text: $"Your code is {code}"),
        ]);
        var observer = await Host(engine);
        await observer.Screen.NavigateAsync("/");
        var first = await Host(
            engine,
            new LaunchOptions
            {
                SecretProviders = new Dictionary<string, SecretProvider> { ["CODE"] = _ => Task.FromResult(code) },
            }
        );
        await using var second = await first.CreateAsync(new ContextOptions());
        await first.Screen.NavigateAsync("/");
        await second.Screen.NavigateAsync("/");
        await first.Screen.GetByRole("textbox", "Code").FillAsync(first.Secrets.Get("CODE"));
        const string masked = "Your code is <secret:CODE>";
        Assert.Contains(masked, await second.Screen.TreeAsync(), StringComparison.Ordinal);
        await first.CloseAsync();
        Assert.Contains(masked, await second.Screen.TreeAsync(), StringComparison.Ordinal);

        await using var third = await second.CreateAsync(new ContextOptions());
        await second.CloseAsync();
        await third.Screen.NavigateAsync("/");
        Assert.Contains(masked, await third.Screen.TreeAsync(), StringComparison.Ordinal);
        Assert.Contains(masked, await observer.Screen.TreeAsync(), StringComparison.Ordinal);
        await third.CloseAsync();
        Assert.Contains(code, await observer.Screen.TreeAsync(), StringComparison.Ordinal);
    }

    // Upstream mocks Date.now to pass the expiry; the port's launched contexts read LaunchOptions.Clock.
    [Theory]
    [InlineData("the engine prepares", 0)]
    [InlineData("the handle opens", 1)]
    public async Task RefusesAStorageBlobThatExpiresWhile(string label, int opens)
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var expiring = new CoreFakeEngine(state: true)
        {
            StateExpiresAt = clock.GetUtcNow().AddSeconds(1).ToString("O"),
        };
        var storage = await (await Host(expiring, new LaunchOptions { Clock = clock })).Storage.GetAsync();
        var expired = 0;
        void Expire()
        {
            Interlocked.Increment(ref expired);
            clock.Advance(TimeSpan.FromMilliseconds(1001));
        }

        var slow = new CoreFakeEngine(state: true)
        {
            OnPrepare = label == "the engine prepares" ? _ => Expire() : null,
            OnOpenAt =
                label == "the handle opens"
                    ? _ =>
                    {
                        Expire();
                        return Task.CompletedTask;
                    }
                    : null,
        };
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(slow, Options(new LaunchOptions { Storage = storage, Clock = clock }))
        );
        Assert.Equal("SESSION_EXPIRED", refused.Code);
        Assert.Equal(1, expired);
        Assert.Empty(slow.RestoredStates);
        Assert.Equal(opens, slow.Starts);
        Assert.Equal(1, slow.Stats().Disposes);
    }
}
