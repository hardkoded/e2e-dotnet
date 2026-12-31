// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CoreStorageBlob;

/// <summary>
/// Upstream's <c>describe('storage Blob facts')</c> (<c>tests/integration/core-storage-blob.test.ts</c>): a storage Blob carries its expiry and whose
/// engine and app read it, in-process, and a restore past either is refused.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class StorageBlobFactsTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4599" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-storage-blob-").FullName;
    private readonly List<Context> _launched = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        try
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
        }
        finally
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private async Task<Context> Host(IEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    private PreparedEngine Prepare(IEngine engine, LaunchApp? app = null) =>
        Launch.Prepare(
            engine,
            new PrepareOptions
            {
                App = app ?? FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );

    private Task<Context> LaunchWith(IEngine engine, LaunchApp app, Blob storage) =>
        Launch.LaunchAsync(
            engine,
            new LaunchOptions
            {
                App = app,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Storage = storage,
            }
        );

    private async Task<Context> Host(Engine<object> engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    private PreparedEngine Prepare(Engine<object> engine, LaunchApp? app = null) =>
        Launch.Prepare(
            engine,
            new PrepareOptions
            {
                App = app ?? FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );

    private Task<Context> LaunchWith(Engine<object> engine, LaunchApp app, Blob storage) =>
        Launch.LaunchAsync(
            engine,
            new LaunchOptions
            {
                App = app,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Storage = storage,
            }
        );

    [Fact]
    public async Task RefusesStoragePastItsExpiresAtWithSESSIONEXPIREDInStorageSetAndBothFormsOfLaunch()
    {
        var fake = new CoreFakeEngine(state: true) { StateExpiresAt = "2000-01-01T00:00:00Z" };
        var context = await Host(fake.Engine, new LaunchOptions { App = FakeApp });
        var storage = await context.Storage.GetAsync();
        var set = await Assert.ThrowsAsync<ConfigurationException>(() => context.Storage.SetAsync(storage));
        var launch = await Assert.ThrowsAsync<ConfigurationException>(() => LaunchWith(fake.Engine, FakeApp, storage));
        await using var runtime = Prepare(fake.Engine);
        var shared = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Storage = storage })
        );
        foreach (var expired in new[] { set, launch, shared })
        {
            Assert.Equal("SESSION_EXPIRED", expired.Code);
            Assert.Contains("expired at 2000-01-01T00:00:00Z", expired.Message, StringComparison.Ordinal);
        }

        Assert.Empty(fake.RestoredStates);
    }

    [Fact]
    public async Task RefusesStorageAnotherAppReadWithSESSIONMISMATCHInStorageSetAndBothFormsOfLaunch()
    {
        var fake = new CoreFakeEngine(state: true);
        var other = await Host(
            fake.Engine,
            new LaunchOptions { App = new LaunchApp { Url = "http://127.0.0.1:9/other" } }
        );
        var storage = await other.Storage.GetAsync();
        var context = await Host(fake.Engine, new LaunchOptions { App = FakeApp });
        var set = await Assert.ThrowsAsync<ConfigurationException>(() => context.Storage.SetAsync(storage));
        var launch = await Assert.ThrowsAsync<ConfigurationException>(() => LaunchWith(fake.Engine, FakeApp, storage));
        await using var runtime = Prepare(fake.Engine);
        var shared = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Storage = storage })
        );
        foreach (var mismatch in new[] { set, launch, shared })
        {
            Assert.Equal("SESSION_MISMATCH", mismatch.Code);
            Assert.Contains("another engine, engine version, or app", mismatch.Message, StringComparison.Ordinal);
        }

        Assert.Empty(fake.RestoredStates);
        // The same app's own read restores, and bytes reloaded into a new Blob carry no facts to refuse.
        await context.Storage.SetAsync(await context.Storage.GetAsync());
        await context.Storage.SetAsync(Blob.FromBytes(await storage.ToArrayAsync()));
        Assert.Equal(2, fake.RestoredStates.Count);
        foreach (var restored in fake.RestoredStates)
        {
            Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(await restored.Data.ToArrayAsync()));
        }
    }

    [Fact]
    public async Task RefusesAMalformedStorageBlobOnTheWebEngineWithSESSIONINVALIDInStorageSetLaunchAndCreate()
    {
        var app = new LaunchApp { Url = "https://shop.example.test/" };
        var context = await Host(
            new WebEngineAdapter(new WebEngineOptions { Headless = true }),
            new LaunchOptions { App = app }
        );
        var web = Assert.IsType<WebContext>(context);
        await web.RouteAsync("**/*", route =>
            route.FulfillAsync(new RouteFulfillResponse { Body = "<title>Live tab</title>", ContentType = "text/html" })
        );
        await context.App.OpenAsync();
        var second = await web.NewScreenAsync("/second");
        static Blob Bytes(string text) => Blob.FromBytes(Encoding.UTF8.GetBytes(text));

        var invalid = await Assert.ThrowsAsync<ConfigurationException>(() =>
            context.Storage.SetAsync(Bytes("not JSON"))
        );
        Assert.Equal("SESSION_INVALID", invalid.Code);
        Assert.Equal(2, (await web.ScreensAsync()).Count);
        Assert.Equal("https://shop.example.test/second", await second.Members<WebScreenMembers>().UrlAsync());
        var passwd = await Assert.ThrowsAsync<ConfigurationException>(() =>
            context.Storage.SetAsync(
                Bytes("""{"format":"playwright-storage-state","version":1,"state":"/etc/passwd"}""")
            )
        );
        Assert.Equal("SESSION_INVALID", passwd.Code);
        await using var runtime = Prepare(new WebEngineAdapter(new WebEngineOptions { Headless = true }), app);
        var shared = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Launch.LaunchAsync(runtime, new ContextOptions { Storage = Bytes("not json") })
        );
        Assert.Equal("SESSION_INVALID", shared.Code);
        var launch = await Assert.ThrowsAsync<ConfigurationException>(() =>
            LaunchWith(new WebEngineAdapter(new WebEngineOptions { Headless = true }), app, Bytes("not json"))
        );
        Assert.Equal("SESSION_INVALID", launch.Code);
        Assert.Equal("Live tab", await web.Screen.TitleAsync());
        await context.Storage.SetAsync(await context.Storage.GetAsync());
        Assert.Empty(await web.ScreensAsync());
        var notOpen = await Assert.ThrowsAnyAsync<E2EException>(() => context.Screen.TreeAsync());
        Assert.Equal("APP_NOT_OPEN", notOpen.Code);
    }

    [Fact]
    public async Task RefusesStorageAnotherVersionOfTheSameEngineReadWithSESSIONMISMATCH()
    {
        var older = new CoreFakeEngine(state: true, version: "1.0.0");
        var newer = new CoreFakeEngine(state: true, version: "2.0.0");
        var storage = await (await Host(older.Engine, new LaunchOptions { App = FakeApp })).Storage.GetAsync();
        var context = await Host(newer.Engine, new LaunchOptions { App = FakeApp });
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => context.Storage.SetAsync(storage));
        Assert.Equal("SESSION_MISMATCH", refused.Code);
        Assert.Contains("engine version", refused.Message, StringComparison.Ordinal);
        Assert.Empty(newer.RestoredStates);
    }
}
