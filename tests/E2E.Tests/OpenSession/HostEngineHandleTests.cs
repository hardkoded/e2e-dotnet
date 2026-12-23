// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.OpenSession;

/// <summary>
/// .NET-only (#2790): <see cref="E2EHost"/> on a target that declares an <see cref="EngineHandle"/>. Upstream's targets always hold a handle, so
/// every upstream host test runs one; the port's host tests hand an <see cref="IEngine"/> over <see cref="OpenHostOptions.EngineFactory"/>, and this
/// one checks that a handle target runs as it is, with no engine behind it.
/// </summary>
public sealed class HostEngineHandleTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-host-handle-").FullName;

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Opens_a_session_on_a_target_that_declares_an_engine_handle()
    {
        var fake = new HostFakeEngine();
        var config = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir
            )
            .WithTarget("kiosk", EngineHandleAdapter.ToHandle(fake));
        var host = await E2EHost.OpenAsync(
            new OpenHostOptions
            {
                Cwd = _dir,
                Config = config,
                Env = new Dictionary<string, string?>(),
            }
        );
        try
        {
            var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "home screen" });
            Assert.Equal("kiosk", session.Target);
            Assert.Equal("web", session.Fixtures.Platform);
            var shotPath = await session.Fixtures.Screen.ScreenshotAsync("home");
            Assert.True(File.Exists(shotPath));
            Assert.Empty(await session.CloseAsync());
        }
        finally
        {
            await host.CloseAsync();
        }
    }

    [Fact]
    public async Task Refuses_an_engine_factory_beside_a_target_that_declares_an_engine_handle()
    {
        var fake = new HostFakeEngine();
        var config = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir
            )
            .WithTarget("kiosk", EngineHandleAdapter.ToHandle(fake));
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            E2EHost.OpenAsync(
                new OpenHostOptions
                {
                    Cwd = _dir,
                    Config = config,
                    Env = new Dictionary<string, string?>(),
                    EngineFactory = _ => fake,
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public async Task Fails_an_engine_handle_whose_init_outlives_the_launch_timeout()
    {
        var released = new List<string>();
        var hang = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "hanging",
                Version = "1.0.0",
                Platform = "web",
                Init = _ => new TaskCompletionSource().Task,
                Dispose = _ =>
                {
                    lock (released)
                    {
                        released.Add("dispose");
                    }

                    return Task.CompletedTask;
                },
                Finish = _ =>
                {
                    lock (released)
                    {
                        released.Add("finish");
                    }

                    return Task.CompletedTask;
                },
            }
        );
        var config = E2EConfig
            .Parse(
                """{ "launchTimeout": 500, "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir
            )
            .WithTarget("kiosk", hang);
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            E2EHost.OpenAsync(
                new OpenHostOptions
                {
                    Cwd = _dir,
                    Config = config,
                    Env = new Dictionary<string, string?>(),
                }
            )
        );
        Assert.Equal("ENVIRONMENT_UNAVAILABLE", error.Code);
        lock (released)
        {
            Assert.Contains("finish", released);
        }
    }
}
