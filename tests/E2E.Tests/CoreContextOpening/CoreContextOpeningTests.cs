// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.CoreContextOpening;

/// <summary>
/// Upstream's <c>describe('@e2e-dev/core context opening')</c> (<c>tests/integration/core-context-opening.test.ts</c>): contexts as they open, the
/// secrets a storage Blob carries, opening failures, and a dispose that races an opening. Upstream's <c>it('refuses a signal that is no AbortSignal
/// with INVALID_ARGUMENT, before the engine prepares')</c> is not ported: a <see cref="CancellationToken"/> is a struct, so no other value can be passed.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class CoreContextOpeningTests : IAsyncLifetime
{
    private const string Token = "carried-token-7741";

    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4599" };

    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-opening-").FullName;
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
            catch (Exception cause) when (cause is E2EException or AggregateException)
            {
                // Closing is checked by the tests that look at it.
                _ = cause;
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A screen that shows the token, as an app echoes a value its stored session holds.</summary>
    private static List<SemanticNode> Echoing() =>
        [new SemanticNode(new NodeRef("echo", ""), Role: "paragraph", Name: "", Text: $"signed in as {Token}")];

    private static LaunchOptions Options(LaunchOptions? options = null) =>
        (options ?? new LaunchOptions()) with
        {
            Env = new Dictionary<string, string?>(),
        };

    private async Task<Context> Host(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(engine, Options(options) with { Cwd = _dir });
        _launched.Add(opened);
        return opened;
    }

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

    /// <summary>Storage read on a context configured with <c>TOKEN</c>, which is disposed of before the Blob is restored anywhere.</summary>
    private async Task<Blob> SavedStorage()
    {
        var saving = await Launch.LaunchAsync(
            new CoreFakeEngine(Echoing(), state: true),
            Options() with
            {
                Cwd = _dir,
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["TOKEN"] = Token },
            }
        );
        var storage = await saving.Storage.GetAsync();
        await saving.CloseAsync();
        return storage;
    }

    private static async Task<Exception?> Failure<T>(Task<T> attempt)
    {
        try
        {
            await attempt.WaitAsync(Bound);
            return null;
        }
        catch (Exception cause) when (cause is not TimeoutException)
        {
            return cause;
        }
    }

    [Fact]
    public async Task RedactsTheSecretsAStorageBlobCarriesInAContextRestoredWithItThroughLaunchStorage()
    {
        var storage = await SavedStorage();
        var restored = await Host(
            new CoreFakeEngine(Echoing(), state: true),
            new LaunchOptions { App = FakeApp, Storage = storage }
        );
        await restored.Screen.NavigateAsync("/");
        var tree = await restored.Screen.TreeAsync();
        Assert.Contains("signed in as <secret:TOKEN>", tree, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, tree, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedactsThemAfterStorageSetAndOnAnotherLaunchWithTheSameStorage()
    {
        var storage = await SavedStorage();
        await using var runtime = Prepare(new CoreFakeEngine(Echoing(), state: true));
        var plain = await Launch.LaunchAsync(runtime);
        await plain.Screen.NavigateAsync("/");
        Assert.Contains(Token, await plain.Screen.TreeAsync(), StringComparison.Ordinal);

        var sibling = await Launch.LaunchAsync(runtime, new ContextOptions { Storage = storage });
        await sibling.Screen.NavigateAsync("/");
        Assert.DoesNotContain(Token, await sibling.Screen.TreeAsync(), StringComparison.Ordinal);
        await sibling.CloseAsync();
        Assert.Contains("signed in as <secret:TOKEN>", await plain.Screen.TreeAsync(), StringComparison.Ordinal);
        await plain.CloseAsync();
        await runtime.DisposeAsync();

        var other = await Host(new CoreFakeEngine(Echoing(), state: true), new LaunchOptions { App = FakeApp });
        await other.Storage.SetAsync(storage);
        await other.Screen.NavigateAsync("/");
        Assert.Contains("signed in as <secret:TOKEN>", await other.Screen.TreeAsync(), StringComparison.Ordinal);
    }

    // .NET-only: the same through context.CreateAsync, which upstream removed.
    [Fact]
    public async Task RedactsThemAfterStorageSetAndInASiblingCreateStorageOpened()
    {
        var storage = await SavedStorage();
        var plain = await Host(new CoreFakeEngine(Echoing(), state: true), new LaunchOptions { App = FakeApp });
        await plain.Screen.NavigateAsync("/");
        // Nothing configured or shared names the value yet.
        Assert.Contains(Token, await plain.Screen.TreeAsync(), StringComparison.Ordinal);

        var sibling = await plain.CreateAsync(new ContextOptions { Storage = storage });
        await sibling.Screen.NavigateAsync("/");
        Assert.DoesNotContain(Token, await sibling.Screen.TreeAsync(), StringComparison.Ordinal);
        await sibling.CloseAsync();
        Assert.Contains("signed in as <secret:TOKEN>", await plain.Screen.TreeAsync(), StringComparison.Ordinal);
        await plain.CloseAsync();

        var other = await Host(new CoreFakeEngine(Echoing(), state: true), new LaunchOptions { App = FakeApp });
        await other.Storage.SetAsync(storage);
        await other.Screen.NavigateAsync("/");
        Assert.Contains("signed in as <secret:TOKEN>", await other.Screen.TreeAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedactsTheScreenshotPathOfAnAgentErrorAnOpeningThrows()
    {
        const string secret = "opening-secret-5521";
        var fake = new CoreFakeEngine
        {
            OnOpenAt = _ =>
                throw new AgentException("ACTION_FAILED", "opening failed", false)
                {
                    Screenshot = $"/artifacts/{secret}.png",
                },
        };

        var error = await Failure(
            Launch.LaunchAsync(
                fake,
                Options() with
                {
                    Cwd = _dir,
                    App = FakeApp,
                    Secrets = new Dictionary<string, string?> { ["SECRET"] = secret },
                }
            )
        );

        var agent = Assert.IsType<AgentException>(error);
        Assert.Equal("ACTION_FAILED", agent.Code);
        Assert.Equal("/artifacts/<secret:SECRET>.png", agent.Screenshot);
    }

    [Fact]
    public async Task FailsLaunchAndCreateWithAnEngineOpenFailureSanitizedItsCauseLeftBehind()
    {
        const string secret = "proxy-password-90210";
        CoreFakeEngine Failing(int index) =>
            new()
            {
                OnOpenAt = opened =>
                {
                    if (opened == index)
                    {
                        throw new InvalidOperationException(
                            $"proxy refused user:{secret}",
                            new InvalidOperationException(secret)
                        )
                        {
                            Data = { ["cookie"] = secret },
                        };
                    }

                    return Task.CompletedTask;
                },
            };

        var first = await Failure(
            Launch.LaunchAsync(
                Failing(0),
                Options() with
                {
                    Cwd = _dir,
                    App = FakeApp,
                    Secrets = new Dictionary<string, string?> { ["SECRET"] = secret },
                }
            )
        );
        Assert.NotNull(first);
        Assert.Contains("<secret:SECRET>", first.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, first.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, string.Join(' ', first.Data.Values.Cast<object?>()), StringComparison.Ordinal);
        Assert.Null(first.InnerException);

        var context = await Host(
            Failing(1),
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SECRET"] = secret },
            }
        );
        var sibling = await Failure(context.CreateAsync(new ContextOptions()));
        Assert.NotNull(sibling);
        Assert.DoesNotContain(secret, sibling.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, string.Join(' ', sibling.Data.Values.Cast<object?>()), StringComparison.Ordinal);
        Assert.Null(sibling.InnerException);
    }

    [Fact]
    public async Task FailsLaunchAndCreateWithAnExtendFailureSanitizedItsCauseLeftBehind()
    {
        const string secret = "extend-password-31337";
        CoreFakeEngine Throwing(int index) =>
            new()
            {
                OnFixturesAt = opened =>
                {
                    if (opened == index)
                    {
                        throw new InvalidOperationException(
                            $"members refused user:{secret}",
                            new InvalidOperationException(secret)
                        )
                        {
                            Data = { ["cookie"] = secret },
                        };
                    }
                },
            };

        static void Sanitized(Exception? error)
        {
            Assert.NotNull(error);
            Assert.Contains("<secret:SECRET>", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, error.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(
                secret,
                string.Join(' ', error.Data.Values.Cast<object?>()),
                StringComparison.Ordinal
            );
            Assert.Null(error.InnerException);
        }

        var first = Throwing(0);
        Sanitized(
            await Failure(
                Launch.LaunchAsync(
                    first,
                    Options() with
                    {
                        Cwd = _dir,
                        App = FakeApp,
                        Secrets = new Dictionary<string, string?> { ["SECRET"] = secret },
                    }
                )
            )
        );
        Assert.Equal(1, first.Starts);
        Assert.Equal(1, first.Disposes);
        Assert.Equal(1, first.WorkerDisposes);

        var second = Throwing(1);
        var context = await Host(
            second,
            new LaunchOptions
            {
                App = FakeApp,
                Secrets = new Dictionary<string, string?> { ["SECRET"] = secret },
            }
        );
        Sanitized(await Failure(context.CreateAsync(new ContextOptions())));
        Assert.Equal(2, second.Starts);
        Assert.Equal(1, second.Disposes);
    }

    [Fact]
    public async Task KeepsTheSuccessfulParallelLaunchOpenWhenAnotherRejectsUntilItsCallerClosesIt()
    {
        var fake = new CoreFakeEngine
        {
            OnOpenAt = index =>
                index == 1 ? Task.FromException(new InvalidOperationException("open refused")) : Task.CompletedTask,
        };
        await using var runtime = Prepare(fake);
        var first = await Launch.LaunchAsync(runtime);
        await first.Screen.NavigateAsync("/");
        var screenshot = await first.Screen.ScreenshotAsync("first");
        var results = await Task.WhenAll(Settled(Launch.LaunchAsync(runtime)), Settled(Launch.LaunchAsync(runtime)));
        await first.CloseAsync();
        Assert.Equal(
            ["fulfilled", "rejected"],
            results.Select(result => result.Context is null ? "rejected" : "fulfilled").Order()
        );
        foreach (var (context, reason) in results)
        {
            if (context is null)
            {
                Assert.Contains("open refused", reason!.Message, StringComparison.Ordinal);
                continue;
            }

            await using var sibling = context;
            Assert.Equal((3, 2, 0), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
            Assert.True(File.Exists(screenshot));
            await sibling.Screen.NavigateAsync("/");
        }

        Assert.Equal((3, 0), (fake.Disposes, fake.WorkerDisposes));
        await runtime.DisposeAsync();
        Assert.Equal(1, fake.WorkerDisposes);
        Assert.False(File.Exists(screenshot));

        static async Task<(Context? Context, Exception? Reason)> Settled(Task<Context> opening)
        {
            try
            {
                return (await opening.WaitAsync(Bound), null);
            }
            catch (Exception cause) when (cause is not TimeoutException)
            {
                return (null, cause);
            }
        }
    }

    // .NET-only: the same through context.CreateAsync, which upstream removed.
    [Fact]
    public async Task KeepsTheSuccessfulParallelCreateOpenWhenAnotherRejectsUntilItsCallerClosesIt()
    {
        var fake = new CoreFakeEngine
        {
            OnOpenAt = index =>
                index == 1 ? Task.FromException(new InvalidOperationException("open refused")) : Task.CompletedTask,
        };
        var first = await Host(fake, new LaunchOptions { App = FakeApp });
        await first.Screen.NavigateAsync("/");
        var screenshot = await first.Screen.ScreenshotAsync("first");
        var results = await Task.WhenAll(
            Settled(first.CreateAsync(new ContextOptions())),
            Settled(first.CreateAsync(new ContextOptions()))
        );
        await first.CloseAsync();
        Assert.Equal(
            ["fulfilled", "rejected"],
            results.Select(result => result.Context is null ? "rejected" : "fulfilled").Order()
        );
        foreach (var (context, reason) in results)
        {
            if (context is null)
            {
                Assert.Contains("open refused", reason!.Message, StringComparison.Ordinal);
                continue;
            }

            await using var sibling = context;
            Assert.Equal((3, 2, 0), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
            Assert.True(File.Exists(screenshot));
            await sibling.Screen.NavigateAsync("/");
        }

        Assert.Equal(3, fake.Disposes);
        Assert.Equal(1, fake.WorkerDisposes);
        Assert.False(File.Exists(screenshot));

        static async Task<(Context? Context, Exception? Reason)> Settled(Task<Context> opening)
        {
            try
            {
                return (await opening.WaitAsync(Bound), null);
            }
            catch (Exception cause) when (cause is not TimeoutException)
            {
                return (null, cause);
            }
        }
    }

    [Fact]
    public async Task LetsTheFirstCloseFinishWhileASiblingIsStillClosingAndWaitsForBothBeforeEndingTheRuntime()
    {
        var closing = new Gate();
        var release = new Gate();
        var fake = new CoreFakeEngine
        {
            OnClose = async index =>
            {
                if (index != 1)
                {
                    return;
                }

                closing.Open();
                await release.Task;
            },
        };
        await using var runtime = Prepare(fake);
        var context = await Launch.LaunchAsync(runtime);
        var sibling = await Launch.LaunchAsync(runtime);
        var pending = sibling.CloseAsync();
        Task ending;
        try
        {
            await closing.Task.WaitAsync(Bound);
            await context.CloseAsync().WaitAsync(Bound);
            ending = runtime.DisposeAsync().AsTask();
            Assert.Equal(0, fake.WorkerDisposes);
            Assert.Same(pending, sibling.CloseAsync());
        }
        finally
        {
            release.Open();
        }

        await pending.WaitAsync(Bound);
        await ending.WaitAsync(Bound);
        Assert.Equal((2, 1), (fake.Disposes, fake.WorkerDisposes));
    }

    // .NET-only: the same through context.CreateAsync, which upstream removed.
    [Fact]
    public async Task LetsTheFirstCloseFinishWhileASiblingIsStillClosingAndWaitsForBothBeforeEndingTheWorker()
    {
        var closing = new Gate();
        var release = new Gate();
        var fake = new CoreFakeEngine
        {
            OnClose = async index =>
            {
                if (index != 1)
                {
                    return;
                }

                closing.Open();
                await release.Task;
            },
        };
        var context = await Host(fake, new LaunchOptions { App = FakeApp });
        var sibling = await context.CreateAsync(new ContextOptions());
        var pending = sibling.CloseAsync();
        try
        {
            await closing.Task.WaitAsync(Bound);
            await context.CloseAsync().WaitAsync(Bound);
            Assert.Equal(0, fake.WorkerDisposes);
            Assert.Same(pending, sibling.CloseAsync());
        }
        finally
        {
            release.Open();
        }

        await pending.WaitAsync(Bound);
        Assert.Equal((2, 1), (fake.Disposes, fake.WorkerDisposes));
    }

    /// <summary>The temporary artifacts directory a launch made: the ancestor named after its prefix of the attempt's artifact directory.</summary>
    private static string OutputDirectoryOf(Context context)
    {
        var at = Path.GetFullPath(context.Screen.ArtifactsDir!);
        while (!Path.GetFileName(at).StartsWith("e2e-core-", StringComparison.Ordinal))
        {
            at = Path.GetDirectoryName(at)
                ?? throw new InvalidOperationException("the context has no temporary output directory");
        }

        return at;
    }

    [Theory]
    [InlineData("onEvent", false)]
    [InlineData("process", false)]
    [InlineData("onEvent", true)]
    public async Task Warns_via_channel_when_removal_fails_and_preserves_the_disposal_result(
        string channel,
        bool engineFails
    )
    {
        var onEvent = new List<SessionEvent>();
        var fake = new CoreFakeEngine
        {
            OnDispose = async () =>
            {
                if (engineFails)
                {
                    throw new InvalidOperationException("runtime cleanup failed");
                }

                await Task.CompletedTask;
            },
        };
        var context = await Host(
            fake,
            new LaunchOptions { App = FakeApp, OnEvent = channel == "onEvent" ? onEvent.Add : null }
        );
        var directory = OutputDirectoryOf(context);
        var blocked = Directory.CreateDirectory(Path.Combine(directory, "blocked")).FullName;
        var held = Path.Combine(blocked, "held.txt");
        await File.WriteAllTextAsync(held, "held");
        var handle = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(blocked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            if (engineFails)
            {
                var failure = await Assert.ThrowsAsync<AggregateException>(() => context.CloseAsync());
                Assert.Contains(
                    "runtime cleanup failed",
                    string.Join(' ', failure.InnerExceptions.Select(error => error.Message)),
                    StringComparison.Ordinal
                );
                Assert.Equal(1, ErrorSerializer.Classify(failure).Message.Split("runtime cleanup failed").Length - 1);
            }
            else
            {
                await context.CloseAsync();
            }

            if (channel == "onEvent")
            {
                var notice = Assert.Single(onEvent.OfType<SessionEvent.Notice>());
                Assert.Contains(directory, notice.Message, StringComparison.Ordinal);
                Assert.Matches(@"^Could not remove temporary artifacts directory "".+"" \(.+\)\z", notice.Message);
                Assert.DoesNotContain(directory, stderr.ToString(), StringComparison.Ordinal);
            }
            else
            {
                var warning = stderr.ToString();
                Assert.Contains(directory, warning, StringComparison.Ordinal);
                Assert.Matches(
                    $@"Could not remove temporary artifacts directory ""{Regex.Escape(directory)}"" \(.+\)",
                    warning
                );
            }
        }
        finally
        {
            Console.SetError(original);
            handle.Dispose();
            if (!OperatingSystem.IsWindows() && Directory.Exists(blocked))
            {
                File.SetUnixFileMode(
                    blocked,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task KeepsTemporaryArtifactsUntilThePreparedRuntimeCloses()
    {
        var fake = new CoreFakeEngine();
        await using var runtime = Prepare(fake);
        var first = await Launch.LaunchAsync(runtime);
        await first.Screen.NavigateAsync("/");
        var screenshot = await first.Screen.ScreenshotAsync("first");
        {
            await using var sibling = await Launch.LaunchAsync(runtime);
            await first.CloseAsync();
            Assert.True(File.Exists(screenshot));
            await sibling.Screen.NavigateAsync("/");
        }

        Assert.True(File.Exists(screenshot));
        await runtime.DisposeAsync();
        Assert.False(File.Exists(screenshot));
        Assert.Equal((2, 1), (fake.Disposes, fake.WorkerDisposes));
    }

    [Fact]
    public async Task AllowsAFreshLaunchAfterTheFirstLaunchRejectsStorageFromAnotherApp()
    {
        var source = await Host(
            new CoreFakeEngine(state: true),
            new LaunchOptions { App = new LaunchApp { Url = "http://127.0.0.1:9/other" } }
        );
        var storage = await source.Storage.GetAsync();
        var fake = new CoreFakeEngine(state: true);
        await using var runtime = Prepare(fake);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Storage = storage })
        );
        Assert.Equal("SESSION_MISMATCH", refused.Code);
        Assert.Empty(fake.Events);
        await using var context = await Launch.LaunchAsync(runtime);
        await context.Screen.NavigateAsync("/");
        Assert.Equal((1, 1), (fake.Stats().Inits, fake.Starts));
        Assert.Empty(fake.RestoredStates);
    }

    // .NET-only: the same through context.CreateAsync, which upstream removed.
    [Fact]
    public async Task KeepsTemporaryArtifactsUntilTheLastContextLeavesItsScope()
    {
        var fake = new CoreFakeEngine();
        var first = await Host(fake, new LaunchOptions { App = FakeApp });
        await first.Screen.NavigateAsync("/");
        var screenshot = await first.Screen.ScreenshotAsync("first");
        {
            await using var sibling = await first.CreateAsync(new ContextOptions());
            await first.CloseAsync();
            Assert.True(File.Exists(screenshot));
            await sibling.Screen.NavigateAsync("/");
        }

        Assert.False(File.Exists(screenshot));
        Assert.Equal((2, 1), (fake.Disposes, fake.WorkerDisposes));
    }

    [Fact]
    public async Task KeepsASiblingWhoseEngineMembersWereBeingBuiltWhenTheFirstContextClosed()
    {
        Task? disposing = null;
        Context? first = null;
        var fake = new CoreFakeEngine
        {
            // The dispose starts while the sibling's members are built.
            OnFixturesAt = index =>
            {
                if (index == 1)
                {
                    disposing = first!.CloseAsync();
                }
            },
        };
        first = await Host(fake, new LaunchOptions { App = FakeApp });
        var sibling = await first.CreateAsync(new ContextOptions()).WaitAsync(Bound);
        await disposing!.WaitAsync(Bound);
        Assert.Equal((2, 1, 0), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
        await sibling.CloseAsync();
        var rejected = await Assert.ThrowsAnyAsync<E2EException>(() => sibling.CreateAsync(new ContextOptions()));
        Assert.Equal("CANCELLED", rejected.Code);
        Assert.Equal((2, 2, 1), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
    }

    [Fact]
    public async Task FailsLaunchWithCANCELLEDAndClosesTheAttemptWhenItsSignalAbortsWhileTheEngineMembersAreBuilt()
    {
        using var controller = new CancellationTokenSource();
        var fake = new CoreFakeEngine { OnFixturesAt = _ => controller.Cancel() };
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Launch.LaunchAsync(fake, Options() with { Cwd = _dir, App = FakeApp, Signal = controller.Token })
        );
        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal((1, 1, 1), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
    }

    [Fact]
    public async Task RefusesAnExpiredOrMismatchedStorageBlobBeforeTheEnginePreparesOrStarts()
    {
        var expiring = new CoreFakeEngine(state: true) { StateExpiresAt = "2000-01-01T00:00:00Z" };
        var expired = await (await Host(expiring, new LaunchOptions { App = FakeApp })).Storage.GetAsync();
        var other = new CoreFakeEngine(state: true);
        var mismatched = await (
            await Host(other, new LaunchOptions { App = new LaunchApp { Url = "http://127.0.0.1:9/other" } })
        ).Storage.GetAsync();
        foreach (var (storage, code) in new[] { (expired, "SESSION_EXPIRED"), (mismatched, "SESSION_MISMATCH") })
        {
            var fresh = new CoreFakeEngine(state: true);
            var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Launch.LaunchAsync(fresh, Options() with { Cwd = _dir, App = FakeApp, Storage = storage })
            );
            Assert.Equal(code, refused.Code);
            Assert.Empty(fresh.Events);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KeepsTheWorkerWhileTheLastSiblingIsOpeningEvenIfOpeningFails(bool fail)
    {
        var started = new Gate();
        var release = new Gate();
        var fake = new CoreFakeEngine
        {
            OnOpenAt = async index =>
            {
                if (index != 1)
                {
                    return;
                }

                started.Open();
                await release.Task;
                if (fail)
                {
                    throw new InvalidOperationException("open refused");
                }
            },
        };
        var context = await Host(fake, new LaunchOptions { App = FakeApp });
        var opening = context.CreateAsync(new ContextOptions());
        try
        {
            await started.Task.WaitAsync(Bound);
            await context.CloseAsync().WaitAsync(Bound);
            Assert.Equal((1, 0), (fake.Disposes, fake.WorkerDisposes));
        }
        finally
        {
            release.Open();
        }

        if (fail)
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => opening.WaitAsync(Bound));
            Assert.Contains("open refused", failure.Message, StringComparison.Ordinal);
        }
        else
        {
            var sibling = await opening.WaitAsync(Bound);
            await sibling.Screen.NavigateAsync("/");
            await sibling.CloseAsync();
        }

        Assert.Equal((2, 2, 1), (fake.Starts, fake.Disposes, fake.WorkerDisposes));
    }
}
