// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.Core;

/// <summary>Upstream's <c>describe('context.agent')</c> (<c>tests/integration/core.test.ts</c>): the agent of a launched context and the replay cache it keeps by context name.</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ContextAgentTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-agent-tests-").FullName;

    private readonly List<Context> _hosts = [];
    private readonly List<PreparedEngine> _runtimes = [];

    private readonly List<Exception> _cleanupErrors = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var prepared in _runtimes)
        {
            await prepared.DisposeAsync();
        }

        foreach (var opened in _hosts)
        {
            try
            {
                await opened.DisposeAsync();
            }
            catch (Exception ex)
            {
                // Closing is checked by the tests that look at it; a cleanup failure here is not the test's to report.
                _cleanupErrors.Add(ex);
            }
        }

        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException ex)
        {
            // A directory a process still holds is the system's to clean.
            _cleanupErrors.Add(ex);
        }
    }

    /// <summary>Upstream's <c>shop()</c>: a product page whose button leads to a cart with a coupon and a payment button.</summary>
    internal static DocumentWorld Shop() => Shop(null);

    /// <summary><see cref="Shop()"/> that tells <paramref name="onAddToCart"/> when the "Add to cart" button is tapped, as the engine runs the tap.</summary>
    internal static DocumentWorld Shop(Action? onAddToCart) => Shop(onAddToCart, null);

    /// <summary><see cref="Shop()"/> with an echo of <paramref name="echoed"/> on a paragraph, beside a password field.</summary>
    internal static DocumentWorld Shop(Action? onAddToCart, string? echoed) => new DocumentWorld().Map("/", page =>
        {
            var paid = new DocumentElement
            {
                Role = "status",
                Name = "Paid",
                Hidden = true,
            };
            var coupon = new DocumentElement { Role = "checkbox", Name = "Apply coupon SAVE10" };
            var pay = new DocumentElement
            {
                Role = "button",
                Name = "Pay now",
                OnTap = () => paid.Hidden = false,
            };
            var cart = new DocumentElement
            {
                Role = "region",
                Name = "Cart",
                Hidden = true,
            };
            cart.Children.Add(coupon);
            cart.Children.Add(pay);
            page.Roots.Add(
                new DocumentElement
                {
                    Role = "button",
                    Name = "Add to cart",
                    OnTap = () =>
                    {
                        cart.Hidden = false;
                        onAddToCart?.Invoke();
                    },
                }
            );
            page.Roots.Add(
                new DocumentElement
                {
                    Role = "paragraph",
                    Text = "39,000",
                    TestId = "sale-price",
                }
            );
            page.Roots.Add(cart);
            page.Roots.Add(paid);
            if (echoed is not null)
            {
                page.Roots.Add(
                    new DocumentElement
                    {
                        Role = "textbox",
                        Name = "Password",
                        Value = "",
                    }
                );
                page.Roots.Add(new DocumentElement { Role = "paragraph", Text = echoed });
            }
        });

    /// <summary>Upstream's <c>scripted()</c>: a brain that adds to cart, checks the coupon, and pays.</summary>
    internal static (TestExecutor Brain, Func<int> Calls) Scripted()
    {
        var calls = 0;
        var brain = new TestExecutor("scripted", async (context, _) =>
        {
            Interlocked.Increment(ref calls);
            await Tap(context, "button \"Add to cart\"");
            var observation = await context.ObserveAsync();
            await context.Actions.CheckAsync(TargetFor(observation.Text, "checkbox \"Apply coupon SAVE10\""), true);
            await Tap(context, "button \"Pay now\"");
            return Passed("paid", StatusVisible("Paid"));
        });
        return (brain, () => Volatile.Read(ref calls));
    }

    private static async Task Tap(StepExecutorContext context, string description)
    {
        var observation = await context.ObserveAsync();
        await context.Actions.TapAsync(TargetFor(observation.Text, description));
    }

    private static string[] Recordings(string cacheDir) =>
        Directory.Exists(cacheDir)
            ? [.. Directory.EnumerateFiles(cacheDir, RecordingFiles.Pattern, SearchOption.AllDirectories)]
            : [];

    private async Task<Context> HostOf(Engine<object> engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            (options ?? new LaunchOptions()) with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _hosts.Add(opened);
        return opened;
    }

    private PreparedEngine PreparedOf(Engine<object> engine, LaunchOptions options)
    {
        var prepared = Launch.Prepare(
            engine,
            options with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _runtimes.Add(prepared);
        return prepared;
    }

    private static LaunchOptions Cached(TestExecutor brain, string cacheDir) =>
        new()
        {
            Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Executor = brain } },
            Cache = new CacheConfig { Mode = CacheMode.ReadWrite, Directory = cacheDir },
        };

    [Fact]
    public async Task Records_a_flow_under_its_context_name_and_replays_it_with_no_model()
    {
        var (brain, calls) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        var opened = PreparedOf(DocumentEngine.Create(Shop()), Cached(brain, cacheDir));
        foreach (var round in new[] { 1, 2 })
        {
            var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "checkout" });
            await session.Screen.NavigateAsync("/");
            var result = await session.Agent.ActAsync("checkout with the coupon");
            Assert.True(await session.Screen.GetByRole("checkbox").IsCheckedAsync());
            // A check after the step confirms its recording.
            await session.Screen.GetByRole("status", "Paid").WaitForAsync();
            Assert.Equal(round == 1 ? "missed" : "self-finalized", result.Cache?.Mode);
            await session.CloseAsync();
            Assert.Equal(1, calls());
        }

        Assert.Single(Recordings(cacheDir));
    }

    [Fact]
    public async Task Replays_a_recording_another_host_made_since_a_hosts_token_is_not_part_of_the_key()
    {
        var (brain, calls) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        foreach (var round in new[] { 1, 2 })
        {
            var opened = PreparedOf(DocumentEngine.Create(Shop()), Cached(brain, cacheDir));
            await using var session = await Launch.LaunchAsync(opened, new ContextOptions { Name = "checkout" });
            await session.Screen.NavigateAsync("/");
            var result = await session.Agent.ActAsync("checkout with the coupon");
            await session.Screen.GetByRole("status", "Paid").WaitForAsync();
            Assert.Equal(round == 1 ? "missed" : "self-finalized", result.Cache?.Mode);
            await opened.DisposeAsync();
        }

        Assert.Equal(1, calls());
        var entry = Assert.Single(Recordings(cacheDir));
        Assert.Matches(@"(?m)^target: document\r?$", File.ReadAllText(entry));
    }

    [Fact]
    public async Task Replays_a_local_checkout_on_a_preview_host_only_in_the_same_app_environment()
    {
        var (brain, calls) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        var engine = DocumentEngine.Create(Shop());
        var local = await Launch.LaunchAsync(
            engine,
            Cached(brain, cacheDir) with
            {
                App = new LaunchApp { Url = FakeApp.Url },
                AppIdentity = "shop",
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _hosts.Add(local);
        await local.Screen.NavigateAsync("/");
        await local.Agent.ActAsync("checkout with the coupon");
        await local.Screen.GetByRole("status", "Paid").WaitForAsync();
        await local.DisposeAsync();

        var preview = new LaunchApp { Url = "https://preview.example.com" };
        var readOnly = Cached(brain, cacheDir) with
        {
            Cache = new CacheConfig
            {
                Mode = CacheMode.ReadOnly,
                Strict = true,
                Directory = cacheDir,
            },
            Cwd = _dir,
            Env = new Dictionary<string, string?>(),
        };
        await using var runtime = Launch.Prepare(
            engine,
            new PrepareOptions
            {
                App = preview,
                AppIdentity = "shop",
                Environment = "test",
                Cwd = readOnly.Cwd,
                Env = readOnly.Env,
                Agents = readOnly.Agents,
                Cache = readOnly.Cache,
            }
        );
        var session = await Launch.LaunchAsync(runtime);
        _hosts.Add(session);
        await session.Screen.NavigateAsync("/");
        Assert.Equal("self-finalized", (await session.Agent.ActAsync("checkout with the coupon")).Cache?.Mode);
        await session.Screen.GetByRole("status", "Paid").WaitForAsync();
        Assert.Equal(1, calls());

        var production = await Launch.LaunchAsync(engine, readOnly with { App = preview });
        _hosts.Add(production);
        await production.Screen.NavigateAsync("/");
        var stale = await Assert.ThrowsAsync<AgentException>(() =>
            production.Agent.ActAsync("checkout with the coupon")
        );
        Assert.Equal("REPLAY_STALE", stale.Code);
        Assert.Contains("environment changed", stale.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("assertion", "ASSERTION_FAILED")]
    [InlineData("locator.waitFor", "LOCATOR_NOT_FOUND")]
    public async Task Withholds_a_new_recording_when_standalone_api_fails_before_close(string api, string code)
    {
        var (brain, _) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        var session = await HostOf(DocumentEngine.Create(Shop()), Cached(brain, cacheDir));
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync("checkout with the coupon");
        E2EException failure;
        if (api == "assertion")
        {
            failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
                Expect
                    .That(session.Screen.GetByRole("status", "Paid"))
                    .ToHaveTextAsync("Refunded", timeout: TimeSpan.FromMilliseconds(100))
            );
        }
        else
        {
            failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
                session
                    .Screen.GetByRole("status", "Refunded")
                    .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromMilliseconds(100) })
            );
        }

        Assert.Equal(code, failure.Code);
        await session.CloseAsync();

        Assert.Empty(Recordings(cacheDir));
    }

    [Fact]
    public async Task Replays_a_read_only_custom_store_without_writing_or_evicting_entries()
    {
        var (brain, _) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        var original = await HostOf(DocumentEngine.Create(Shop()), Cached(brain, cacheDir));
        await original.Screen.NavigateAsync("/");
        await original.Agent.ActAsync("checkout with the coupon");
        await original.Screen.GetByRole("status", "Paid").WaitForAsync();
        await original.CloseAsync();

        var store = new ReadOnlySpy(new FileStepCache(cacheDir));
        var options = new LaunchOptions
        {
            Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Executor = brain } },
            Cache = new CacheConfig { Store = store },
        };
        var replay = await HostOf(DocumentEngine.Create(Shop()), options);
        await replay.Screen.NavigateAsync("/");
        Assert.Equal("self-finalized", (await replay.Agent.ActAsync("checkout with the coupon")).Cache?.Mode);
        var missing = await Assert.ThrowsAnyAsync<E2EException>(() =>
            replay
                .Screen.GetByRole("status", "Refunded")
                .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromMilliseconds(100) })
        );
        Assert.Equal("LOCATOR_NOT_FOUND", missing.Code);
        await replay.CloseAsync();

        var fresh = await HostOf(DocumentEngine.Create(Shop()), options);
        await fresh.Screen.NavigateAsync("/");
        await fresh.Agent.ActAsync("checkout with the coupon");
        await fresh.Screen.GetByRole("status", "Paid").WaitForAsync();
        await fresh.CloseAsync();

        Assert.Equal(0, store.Writes);
        Assert.Equal(0, store.Deletes);
        Assert.Single(Recordings(cacheDir));
    }

    [Fact]
    public async Task Withholds_a_staged_trace_containing_a_secret_that_resolves_before_flush()
    {
        const string value = "spring invoice token";
        var (brain, _) = Scripted();
        var executor = new TestExecutor("scripted", async (context, token) =>
        {
            var verdict = await brain.RunStepAsync(context, token);
            return verdict with { Summary = "paid using " + value };
        });
        var cacheDir = Path.Combine(_dir, "cache");
        var options = Cached(executor, cacheDir) with
        {
            SecretProviders = new Dictionary<string, SecretProvider>
            {
                ["INVOICE_TOKEN"] = _ => Task.FromResult(value),
            },
        };
        var session = await HostOf(DocumentEngine.Create(Shop(null, value)), options);
        await session.Screen.NavigateAsync("/");
        var result = await session.Agent.ActAsync("checkout with the coupon");
        Assert.Contains(value, result.Summary, StringComparison.Ordinal);
        await session.Screen.GetByLabel("Password").FillAsync(session.Secrets.Get("INVOICE_TOKEN"));
        var tree = await session.Screen.TreeAsync();
        Assert.Contains("<secret:INVOICE_TOKEN>", tree, StringComparison.Ordinal);
        Assert.DoesNotContain(value, tree, StringComparison.Ordinal);
        await session.Screen.GetByRole("status", "Paid").WaitForAsync();
        await session.CloseAsync();

        Assert.Empty(Recordings(cacheDir));
    }

    [Fact]
    public async Task Keeps_a_confirmed_recording_when_the_context_closes_after_a_failure_the_program_caught()
    {
        var (brain, _) = Scripted();
        var cacheDir = Path.Combine(_dir, "cache");
        var session = await HostOf(DocumentEngine.Create(Shop()), Cached(brain, cacheDir));
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync("checkout with the coupon");
        await session.Screen.GetByRole("button", "Pay now").WaitForAsync();
        var caught = await Assert.ThrowsAnyAsync<E2EException>(() =>
            session
                .Screen.GetByRole("button", "Missing")
                .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromMilliseconds(100) })
        );
        Assert.Equal("LOCATOR_NOT_FOUND", caught.Code);
        await session.CloseAsync();

        Assert.Single(Recordings(cacheDir));
    }

    [Fact]
    public async Task Drops_only_what_a_caught_agent_failure_found_unconfirmed_and_evicts_nothing_when_a_context_closes_before_its_check()
    {
        var (brain, calls) = Scripted();
        var flaky = new TestExecutor("scripted", (context, token) =>
            context.Step.Instruction.StartsWith("find", StringComparison.Ordinal)
                ? Task.FromResult(Failed("there is no sale"))
                : brain.RunStepAsync(context, token)
        )
        { };
        var cacheDir = Path.Combine(_dir, "cache");
        var cached = Cached(flaky, cacheDir);
        await using var runtime = Launch.Prepare(
            DocumentEngine.Create(Shop()),
            new PrepareOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Agents = cached.Agents,
                Cache = cached.Cache,
            }
        );
        async Task Round(Func<global::E2E.Agent, Context, Task> steps, string name = "checkout")
        {
            var session = await Launch.LaunchAsync(runtime, new ContextOptions { Name = name });
            await session.Screen.NavigateAsync("/");
            await steps(session.Agent, session);
            await session.CloseAsync();
        }

        static async Task Fails(global::E2E.Agent agent) =>
            Assert.Equal(
                "ACTION_FAILED",
                (await Assert.ThrowsAsync<AgentException>(() => agent.ActAsync("find the sale"))).Code
            );

        // A recording made after a failure the program caught is confirmed by the check after it.
        await Round(
            async (agent, session) =>
            {
                await Fails(agent);
                Assert.Equal("missed", (await agent.ActAsync("checkout with the coupon")).Cache?.Mode);
                await session.Screen.GetByRole("button", "Pay now").WaitForAsync();
            }
        );
        Assert.Single(Recordings(cacheDir));
        // A context that closes between a replay and its check leaves the recording alone.
        await Round(
            async (agent, _) =>
            {
                await Fails(agent);
                Assert.Equal("self-finalized", (await agent.ActAsync("checkout with the coupon")).Cache?.Mode);
            }
        );
        Assert.Single(Recordings(cacheDir));
        // So does a replay that a check confirms after a failure.
        await Round(
            async (agent, session) =>
            {
                await Fails(agent);
                Assert.Equal("self-finalized", (await agent.ActAsync("checkout with the coupon")).Cache?.Mode);
                await session.Screen.GetByRole("button", "Pay now").WaitForAsync();
            }
        );
        Assert.Single(Recordings(cacheDir));
        // A recording still unconfirmed when a step fails is dropped, whatever passes later.
        await Round(
            async (agent, session) =>
            {
                Assert.Equal("missed", (await agent.ActAsync("checkout with the coupon")).Cache?.Mode);
                await Fails(agent);
                await session.Screen.GetByRole("button", "Pay now").WaitForAsync();
            },
            "again"
        );
        Assert.Single(Recordings(cacheDir));
        Assert.Equal(2, calls());
    }

    // Partial: C# has no member for the removed cacheKey and cache act options, so upstream's two INVALID_ARGUMENT refusals cannot be passed.
    [Fact]
    public async Task Partial_Rejects_removed_act_options_and_runs_a_named_agent_without_a_default_model()
    {
        var context = await HostOf(
            DocumentEngine.Create(Shop()),
            new LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["checkout"] = new AgentOptions { Executor = Scripted().Brain },
                },
            }
        );
        await context.Screen.NavigateAsync("/");

        // The removed cacheKey/cache act options have no member to pass: a named agent runs live, and the default has no model.
        var result = await context.Agent.ActAsync("checkout", new ActOptions { Agent = "checkout" });
        Assert.Null(result.Cache);
        var noModel = await Assert.ThrowsAsync<AgentException>(() => context.Agent.ActAsync("anything"));
        Assert.Equal("MODEL_UNAVAILABLE", noModel.Code);
        await context.CloseAsync();
    }

    private sealed class ReadOnlySpy(FileStepCache inner) : IStepCache
    {
        public bool Writable => false;

        public int Writes { get; private set; }

        public int Deletes { get; private set; }

        public CacheLookup Read(string key) => inner.Read(key);

        public int? Write(string key, CacheEntry entry)
        {
            Writes++;
            return inner.Write(key, entry);
        }

        public void Delete(string key)
        {
            Deletes++;
            inner.Delete(key);
        }
    }
}
