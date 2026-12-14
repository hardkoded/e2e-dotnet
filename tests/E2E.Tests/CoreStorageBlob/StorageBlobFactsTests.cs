// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CoreStorageBlob;

/// <summary>
/// Upstream's <c>describe('storage Blob facts')</c> (<c>tests/integration/core-storage-blob.test.ts</c>): a storage Blob carries its expiry and whose
/// engine and app read it, in-process: a restore past either is refused.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class StorageBlobFactsTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-storage-blob-").FullName;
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

    private LaunchOptions Options(LaunchApp app, Blob? storage = null) =>
        new()
        {
            App = app,
            Cwd = _dir,
            Env = new Dictionary<string, string?>(),
            Storage = storage,
        };

    private async Task<Context> Host(IEngine engine, LaunchApp app)
    {
        var opened = await Launch.LaunchAsync(engine, Options(app));
        _launched.Add(opened);
        return opened;
    }

    private async Task<Context> Host(CoreFakeEngine engine, LaunchApp app)
    {
        var opened = await Launch.LaunchAsync(engine, Options(app));
        _launched.Add(opened);
        return opened;
    }

    private static Blob BlobOf(string text) => Blob.FromBytes(Encoding.UTF8.GetBytes(text));

    [Fact]
    public async Task RefusesStoragePastItsExpiresAtWithSESSION_EXPIREDInStorageSetLaunchAndCreate()
    {
        var fake = new CoreFakeEngine(state: true) { StateExpiresAt = "2000-01-01T00:00:00Z" };
        var context = await Host(fake, FakeApp);
        var storage = await context.Storage.GetAsync();

        static void Expired(E2EException failure)
        {
            Assert.Equal("SESSION_EXPIRED", failure.Code);
            Assert.Contains("expired at 2000-01-01T00:00:00Z", failure.Message, StringComparison.Ordinal);
        }

        Expired(await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.SetAsync(storage)));
        Expired(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                Launch.LaunchAsync((IEngine)fake, Options(FakeApp, storage))
            )
        );
        Expired(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                context.CreateAsync(new ContextOptions { Storage = storage })
            )
        );
        Assert.Empty(fake.RestoredStates);
    }

    [Fact]
    public async Task RefusesStorageAnotherAppReadWithSESSION_MISMATCHInStorageSetLaunchAndCreate()
    {
        var fake = new CoreFakeEngine(state: true);
        var other = await Host(fake, new LaunchApp { Url = "http://127.0.0.1:9/other" });
        var storage = await other.Storage.GetAsync();
        var context = await Host(fake, FakeApp);

        static void Mismatch(E2EException failure)
        {
            Assert.Equal("SESSION_MISMATCH", failure.Code);
            Assert.Contains("another engine, engine version, or app", failure.Message, StringComparison.Ordinal);
        }

        Mismatch(await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.SetAsync(storage)));
        Mismatch(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                Launch.LaunchAsync((IEngine)fake, Options(FakeApp, storage))
            )
        );
        Mismatch(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                context.CreateAsync(new ContextOptions { Storage = storage })
            )
        );
        Assert.Empty(fake.RestoredStates);
        // The same app's own read restores, and bytes reloaded into a new Blob carry no facts to refuse.
        await context.Storage.SetAsync(await context.Storage.GetAsync());
        await context.Storage.SetAsync(Blob.FromBytes(await storage.ToArrayAsync()));
        Assert.Equal(2, fake.RestoredStates.Count);
        foreach (var restored in fake.RestoredStates)
        {
            Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(restored.Data));
        }
    }

    [Fact]
    public async Task Partial_RefusesAMalformedStorageBlobOnTheWebEngineWithSESSION_INVALIDInStorageSetLaunchAndCreate()
    {
        var app = new LaunchApp { Url = "https://shop.example.test/" };
        var context = (WebContext)await Host(new WebEngine(new WebEngineOptions { Headless = true }), app);
        await context.RouteAsync("**/*", route =>
            route.FulfillAsync(new RouteFulfillResponse { Body = "<title>Live tab</title>", ContentType = "text/html" })
        );
        await context.App.OpenAsync("/");
        var second = await context.NewScreenAsync();
        await second.Members<WebScreenMembers>().GotoAsync("/second");

        static void Invalid(E2EException failure) => Assert.Equal("SESSION_INVALID", failure.Code);

        Invalid(await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.SetAsync(BlobOf("not JSON"))));
        Assert.Equal(2, (await context.ScreensAsync()).Count);
        Assert.Equal("https://shop.example.test/second", await second.Members<WebScreenMembers>().UrlAsync());
        Invalid(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                context.Storage.SetAsync(
                    BlobOf("""{"format":"playwright-storage-state","version":1,"state":"/etc/passwd"}""")
                )
            )
        );
        Invalid(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                context.CreateAsync(new ContextOptions { Storage = BlobOf("not json") })
            )
        );
        Invalid(
            await Assert.ThrowsAnyAsync<E2EException>(() =>
                Launch.LaunchAsync(
                    new WebEngine(new WebEngineOptions { Headless = true }),
                    Options(app, BlobOf("not json"))
                )
            )
        );
        Assert.Equal("Live tab", await context.Screen.TitleAsync());
        // Upstream then reads no screens and APP_NOT_OPEN from the first one: the port keeps a first screen open after a restore and its tree reads.
        await context.Storage.SetAsync(await context.Storage.GetAsync());
    }

    [Fact]
    public async Task RefusesStorageAnotherVersionOfTheSameEngineReadWithSESSION_MISMATCH()
    {
        var older = new CoreFakeEngine(state: true) { Version = "1.0.0" };
        var newer = new CoreFakeEngine(state: true) { Version = "2.0.0" };
        var storage = await (await Host(older, FakeApp)).Storage.GetAsync();
        var context = await Host(newer, FakeApp);
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => context.Storage.SetAsync(storage));
        Assert.Equal("SESSION_MISMATCH", failure.Code);
        Assert.Contains("engine version", failure.Message, StringComparison.Ordinal);
        Assert.Empty(newer.RestoredStates);
    }
}
