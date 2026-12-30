// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.HandlePolicy;

/// <summary>Upstream's <c>describe('storage and replay identity')</c> (<c>packages/core/tests/unit/handle-policy.test.ts</c>).</summary>
public sealed class StorageAndReplayIdentityTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-handle-policy-").FullName;
    private readonly List<Context> _launched = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var context in _launched)
        {
            await context.DisposeAsync();
        }

        Directory.Delete(_dir, recursive: true);
    }

    private static CoreFakeEngine App(string appIdentity) => new(state: true) { AppName = appIdentity };

    private async Task<Context> Host(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine.Engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    [Fact]
    public async Task Binds_blobs_and_replays_to_the_engines_app_identity()
    {
        var source = await Host(App("shop"));
        var storage = await source.Storage.GetAsync();

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Host(App("admin"), new LaunchOptions { Storage = storage })
        );
        Assert.Equal("SESSION_MISMATCH", refused.Code);
        var admin = App("admin");
        var other = await Host(admin);
        var set = await Assert.ThrowsAsync<ConfigurationException>(() => other.Storage.SetAsync(storage));
        Assert.Equal("SESSION_MISMATCH", set.Code);
        Assert.Empty(admin.RestoredStates);

        var shop = App("shop");
        var restored = await Host(shop, new LaunchOptions { Storage = storage });
        Assert.NotNull(await restored.Storage.GetAsync());
        Assert.Single(shop.RestoredStates);

        string Replay(string appIdentity)
        {
            var app = TargetApps.ResolveTargetApp("test", new AppConfig(), appIdentity: appIdentity);
            return Sessions.ReplayIdentity("test", "test", App("shop").Engine, app).AppIdentity;
        }

        Assert.NotEqual(Replay("admin"), Replay("shop"));
    }

    [Fact]
    public async Task Shares_explicit_identities_only_within_the_same_environment()
    {
        const string Identity = "shop";
        var source = await Host(App("preview-1"), new LaunchOptions { AppIdentity = Identity });
        var storage = await source.Storage.GetAsync();

        var restored = await Host(App("preview-2"), new LaunchOptions { AppIdentity = Identity, Storage = storage });
        Assert.NotNull(await restored.Storage.GetAsync());

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Host(
                App("preview-2"),
                new LaunchOptions
                {
                    AppIdentity = Identity,
                    Storage = storage,
                    Environment = "production",
                }
            )
        );
        Assert.Equal("SESSION_MISMATCH", refused.Code);
    }
}
