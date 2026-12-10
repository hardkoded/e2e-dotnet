// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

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
}
