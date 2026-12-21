// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.InstallPaths;

/// <summary>
/// Ports <c>packages/mobile/tests/unit/install-paths.test.ts</c>. Not ported: the upload checks (<c>/upload</c> bodies and
/// <c>uploadedArtifactId</c>), since the port hands the build path to agent-device and has no runner-side upload of its own.
/// </summary>
public sealed class InstallPathsTests
{
    private sealed class LeasedDaemon : IDeviceProvider
    {
        public string Name => "scripted daemon";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(
                new DeviceLease
                {
                    Id = "leased-device",
                    Daemon = new DeviceDaemon("http://127.0.0.1:1"),
                    Device = "emulator-5554",
                }
            );

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Lets_the_leased_daemon_resolve_an_absolute_build_path_for_install_or_reinstall(bool reinstall)
    {
        using var project = new TempBuilds();
        project.Create("runner.apk");
        var runnerBuild = project.Full("runner.apk");
        var daemonBuild = Path.Combine(project.Root, "daemon.apk");
        var app = "com.example.app";
        var options = new InstallAppOptions { Reinstall = reinstall };
        var h = Harness.Create(
            o => o with { Provider = new LeasedDaemon(), Platform = MobilePlatform.Android },
            true,
            a => a with { BundleId = app, AppPath = runnerBuild },
            project.Root
        );
        var prepared = await h.Engine.PrepareAsync(h.PrepareInfo(1, "android"), CancellationToken.None);
        var session = await h.Boot("android", 0, Harness.WorkerEnv(prepared));
        string[] respondTo = [DeviceMethods.AppsInstall, DeviceMethods.AppsReinstall];
        foreach (var wire in respondTo)
        {
            h.Fake.Respond(wire, args => new JsonObject
            {
                ["app"] = app,
                ["appPath"] = args?["appPath"]?.DeepClone(),
                ["platform"] = "android",
                ["package"] = app,
            });
        }

        var before = h.Fake.Calls.Count;
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await Assert.ThrowsAsync<TestException>(() => session.Surface.InstallAppAsync(""))).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await Assert.ThrowsAsync<TestException>(() => session.Surface.InstallAppAsync("daemon.apk", options))).Code
        );
        Assert.Equal([], h.Fake.Calls.Skip(before).ToList());

        var installed = new InstalledApp(app, app);
        Assert.Equal(installed, await session.Surface.InstallAppAsync());
        Assert.Equal(installed, await session.Surface.InstallAppAsync("runner.apk", options));
        Assert.Equal(installed, await session.Surface.InstallAppAsync(daemonBuild, options));
        var method = reinstall ? DeviceMethods.AppsReinstall : DeviceMethods.AppsInstall;
        Assert.Equal(
            [DeviceMethods.AppsInstall, method, method],
            h.Fake.Methods().Skip(h.Fake.Methods().Count - 3).ToList()
        );
        Assert.Equal(daemonBuild, h.Fake.LastArgs(method)?["appPath"]?.GetValue<string>());
    }

    /// <summary>
    /// A daemon on 127.0.0.1 that reports <c>capabilities</c> in its health check, records every command, and answers each with a booted device of
    /// <c>platform</c> (upstream's <c>scriptedDaemon</c>).
    /// </summary>
    private sealed class ScriptedDaemon : IDeviceProvider, IAsyncDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Task _served;
        private readonly string _deviceId;
        private readonly int _port;

        public ScriptedDaemon(string[] capabilities, string platform = "android")
        {
            _deviceId = platform == "android" ? "emulator-5554" : "scripted-udid";
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            _port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _served = Task.Run(() => ServeAsync(capabilities, platform));
        }

        public string Name => "scripted daemon";

        /// <summary>The <c>params</c> of every <c>/rpc</c> request, in order.</summary>
        public List<JsonObject> Requests { get; } = [];

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(
                new DeviceLease
                {
                    Id = "leased-device",
                    Daemon = new DeviceDaemon($"http://127.0.0.1:{_port}"),
                    Device = _deviceId,
                }
            );

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;

        public async ValueTask DisposeAsync()
        {
            _listener.Abort();
            await _served.ConfigureAwait(false);
        }

        private async Task ServeAsync(string[] capabilities, string platform)
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                JsonNode reply;
                if (context.Request.Url?.AbsolutePath != "/rpc")
                {
                    reply = new JsonObject
                    {
                        ["ok"] = true,
                        ["rpcProtocolVersion"] = AgentDeviceVersion.RpcProtocol,
                        ["capabilities"] = new JsonArray([.. capabilities.Select(name => (JsonNode?)name)]),
                    };
                }
                else
                {
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    var request = JsonNode.Parse(await reader.ReadToEndAsync().ConfigureAwait(false))!;
                    lock (Requests)
                    {
                        Requests.Add(request["params"]!.AsObject());
                    }

                    var device = new JsonObject
                    {
                        ["id"] = _deviceId,
                        ["platform"] = platform,
                        ["name"] = "Scripted device",
                        ["booted"] = true,
                    };
                    if (platform == "android")
                    {
                        device["serial"] = _deviceId;
                    }

                    reply = new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = request["id"]?.DeepClone(),
                        ["result"] = new JsonObject
                        {
                            ["ok"] = true,
                            ["data"] = new JsonObject { ["device"] = device },
                        },
                    };
                }

                try
                {
                    var bytes = Encoding.UTF8.GetBytes(reply.ToJsonString());
                    context.Response.ContentType = "application/json";
                    context.Response.OutputStream.Write(bytes);
                    context.Response.Close();
                }
                catch (Exception cause)
                    when (cause is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    // The client gave up first.
                    System.Diagnostics.Debug.WriteLine(cause.Message);
                }
            }
        }
    }

    /// <summary>The engine over the real client factory and the scripted daemon, started on its one slot with the app opened.</summary>
    private static async Task<(MobileEngineAdapter Engine, DeviceSession Session)> LaunchAsync(
        ScriptedDaemon daemon,
        MobilePlatform platform,
        MobileCoordinates? coordinates = null
    )
    {
        var app = new MobileAppDeclaration { BundleId = "com.example.app" };
        var engine = new MobileEngineAdapter(
            new MobileOptions
            {
                Platform = platform,
                Provider = daemon,
                TargetName = "target",
                App = app,
                Coordinates = coordinates,
            }
        );
        var prepared = await engine.PrepareAsync(
            new MobilePrepareInfo
            {
                RunId = "run-1",
                TargetName = "target",
                ProjectRoot = Harness.ProjectRoot,
                Slots = 1,
                Env = new Dictionary<string, string?>(),
                App = app,
                Log = _ => { },
            },
            CancellationToken.None
        );
        var session = await engine.StartAsync(
            new MobileStartInfo
            {
                RunId = "run-1",
                AttemptId = Guid.NewGuid().ToString("n"),
                TargetName = "target",
                WorkerSlot = 0,
                ProjectRoot = Harness.ProjectRoot,
                Env = Harness.WorkerEnv(prepared),
                ActionTimeout = E2EDefaults.ActionTimeout,
            },
            CancellationToken.None
        );
        return (engine, session);
    }

    [Fact]
    public async Task Fails_to_start_an_Android_target_on_a_daemon_older_than_agent_device_0_21_47_as_a_configuration_error_naming_the_upgrade_and_coordinates_px()
    {
        await using var daemon = new ScriptedDaemon([]);
        var app = new MobileAppDeclaration { BundleId = "com.example.app" };
        var engine = new MobileEngineAdapter(
            new MobileOptions
            {
                Platform = MobilePlatform.Android,
                Provider = daemon,
                TargetName = "target",
                App = app,
            }
        );

        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            engine.PrepareAsync(
                new MobilePrepareInfo
                {
                    RunId = "run-1",
                    TargetName = "target",
                    ProjectRoot = Harness.ProjectRoot,
                    Slots = 1,
                    Env = new Dictionary<string, string?>(),
                    App = app,
                    Log = _ => { },
                },
                CancellationToken.None
            )
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(
            "the agent-device daemon doesn't convert Android coordinates to density-independent pixels (dp). Upgrade the daemon to agent-device 0.21.47 or newer, or use physical pixels with "
                + DeviceErrors.PixelsOption,
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(daemon.Requests);
    }

    [Theory]
    [InlineData(null, "density-independent pixels", "converts them to dp", true, "dp")]
    [InlineData(MobileCoordinates.Px, "physical pixels", "converts them to dp", true, null)]
    [InlineData(MobileCoordinates.Px, "physical pixels", "is older than agent-device 0.21.47", false, null)]
    public async Task Sends_every_Android_command_in_the_unit_coordinates_ask_for_through_context_UnstableRaw_and_UnstableDeviceSession_too(
        MobileCoordinates? coordinates,
        string sent,
        string converts,
        bool capable,
        string? unit
    )
    {
        Assert.NotEmpty(sent + converts);
        await using var daemon = new ScriptedDaemon(capable ? ["android-dp-coordinates"] : []);
        var (engine, session) = await LaunchAsync(daemon, MobilePlatform.Android, coordinates);

        foreach (var raw in new[] { session.Device.UnstableRaw, MobileTools.UnstableDeviceSession(engine) })
        {
            await raw.Client.CallAsync("apps.list", raw.Selection.ToArgs(), CancellationToken.None);
        }

        List<JsonObject> requests;
        lock (daemon.Requests)
        {
            requests = [.. daemon.Requests];
        }

        Assert.Equal(["apps", "apps"], requests.Select(request => (string)request["command"]!).TakeLast(2));
        Assert.All(requests, request => Assert.Equal(unit, request["meta"]?["coordinateUnit"]?.GetValue<string>()));
    }

    [Fact]
    public async Task Sends_every_iOS_command_in_points_with_no_coordinate_unit_on_a_daemon_that_converts_Android_coordinates_to_dp()
    {
        await using var daemon = new ScriptedDaemon(["android-dp-coordinates"], "ios");
        var (_, session) = await LaunchAsync(daemon, MobilePlatform.Ios);

        await session.Device.UnstableRaw.Client.CallAsync(
            "apps.list",
            session.Device.UnstableRaw.Selection.ToArgs(),
            CancellationToken.None
        );

        List<JsonObject> requests;
        lock (daemon.Requests)
        {
            requests = [.. daemon.Requests];
        }

        Assert.Contains("boot", requests.Select(request => (string)request["command"]!));
        Assert.All(requests, request => Assert.Null(request["meta"]?["coordinateUnit"]));
    }
}
