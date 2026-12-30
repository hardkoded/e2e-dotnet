// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreAccessibility = E2E.MobileExperimental.Core.IosSim.Accessibility;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreDevice = E2E.MobileExperimental.Core.IosSim.Device;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;
using CorePasteboard = E2E.MobileExperimental.Core.IosSim.Pasteboard;
using CorePulse = E2E.MobileExperimental.Core.IosSim.Pulse;
using CoreRecording = E2E.MobileExperimental.Core.IosSim.Recording;
using CoreScreen = E2E.MobileExperimental.Core.IosSim.Screen;
using CoreWorker = E2E.MobileExperimental.Core.IosSim.Worker;

namespace E2E.MobileExperimental.Tests.Core.IosSim;

/// <summary>
/// .NET-only, with no upstream test: the messages to CoreSimulator, its tools, and its blocks are bound by hand here, so they
/// are tried against the Mac's own.
/// </summary>
public sealed class SimulatorsTests
{
    [FactSimulator]
    [SlopwatchSuppress("SW003", "A claim a test still holds keeps its directory on Windows, as upstream leaves it")]
    public void a_session_drives_the_booted_simulator()
    {
        var claims = Path.Combine(Path.GetTempPath(), $"e2e-ios-sim-session-{Guid.NewGuid():N}");
        Directory.CreateDirectory(claims);
        try
        {
            CoreWorker.Apart(new CoreCall("session", TimeSpan.FromMinutes(5), new CancelToken()), call =>
            {
                var device = Phone(Simulators.Connect());
                device.Boot(call);
                var manager = new SessionManager(Backends.Default(), claims) { Handoff = TimeSpan.Zero };
                SessionInfo info;
                using (var ticket = manager.Begin("openSession", null, null, TimeSpan.FromMinutes(5)))
                {
                    info = manager.OpenSession(
                        new DeviceSessionConfig { Platform = Platform.Ios, DeviceId = device.Udid() },
                        ticket
                    );
                }

                try
                {
                    using (var ticket = manager.Begin("snapshot", info.SessionId, null, TimeSpan.FromMinutes(5)))
                    {
                        var snapshot = manager.Run(info.SessionId, ticket, (session, budget) =>
                            session.Snapshot(new SnapshotParams { InteractiveOnly = false }, budget)
                        );
                        Assert.True(snapshot.Viewport.Width > 0 && snapshot.Viewport.Height > 0);
                        Assert.NotEmpty(snapshot.Nodes);
                    }

                    using (var ticket = manager.Begin("screenshot", info.SessionId, null, TimeSpan.FromMinutes(5)))
                    {
                        var shot = manager.Run(info.SessionId, ticket, (session, budget) =>
                            session.Screenshot(
                                new ScreenshotParams { Format = ImageFormat.Png, NormalizeStatusBar = false },
                                budget
                            )
                        );
                        Assert.True(shot.Width > 0 && shot.Height > 0 && shot.Data.Length > 0);
                    }

                    using (var ticket = manager.Begin("listApps", info.SessionId, null, TimeSpan.FromMinutes(5)))
                    {
                        var apps = manager.Run(info.SessionId, ticket, (session, budget) => session.ListApps(budget));
                        Assert.NotEmpty(apps);
                    }
                }
                finally
                {
                    using var close = manager.Begin("closeSession", info.SessionId, null, TimeSpan.FromMinutes(5));
                    manager.CloseSession(info.SessionId, close);
                }

                return true;
            });
        }
        finally
        {
            try
            {
                Directory.Delete(claims, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    [FactSimulator]
    public void the_simulators_of_this_mac_are_listed_and_answer()
    {
        var call = new CoreCall("doctor", TimeSpan.FromMinutes(5), new CancelToken());
        CoreWorker.Apart(call, _ =>
        {
            var checks = Probe.Run(null, call);
            Assert.All(checks, check =>
                Assert.True(check.Status == DoctorStatus.Pass, $"{check.Name}: {check.Detail}")
            );
            var simulators = Simulators.Connect();
            var device = Phone(simulators);
            Assert.Equal(device.Udid(), simulators.Find(device.Udid().ToLowerInvariant()).Udid());
            Assert.True(device.Screen().Size.Width > 0);
            Assert.NotEmpty(device.LinkPrompts());

            device.Boot(call);
            Assert.True(device.IsBooted());
            Assert.NotNull(device.BootId());
            Assert.NotEmpty(device.IoDescriptors());
            // Input, the pulse of the process that passes it on, and the clipboard, which are bound by hand too.
            var touched = new AtomicBool();
            var hid = CoreHid.Connect(device, touched, call);
            hid.Click(CoreHid.Home, call);
            CoreHid.IsSuspect(device, call); // the answer depends on what else ran on this Mac
            using (var pulse = CorePulse.Connect(device, call))
            {
                pulse.Wait(call);
            }

            using (var pasteboard = CorePasteboard.Connect(device))
            {
                pasteboard.Write("e2e zażółć", touched, call);
                Assert.Equal("e2e zażółć", pasteboard.Read(call));
            }

            using (var screen = CoreScreen.Connect(device, call))
            {
                var frame = screen.CaptureFrame();
                Assert.True(frame.Width > 0 && frame.Height > 0);
                Assert.NotNull(screen.CaptureThumbnail());
                var video = Path.Combine(Path.GetTempPath(), $"e2e-ios-sim-video-{Guid.NewGuid():N}.mp4");
                try
                {
                    CoreRecording? recording = CoreRecording.Start(video, screen, null, call);
                    var stopped = CoreRecording.End(ref recording, call);
                    Assert.Null(recording);
                    Assert.True(stopped.DurationMs >= 0);
                    Assert.True(new FileInfo(video).Length > 0);
                }
                finally
                {
                    File.Delete(video);
                }
            }

            var accessibility = CoreAccessibility.Connect(device);
            var elements = call.Until(TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250), () =>
                accessibility.ElementsOf(accessibility.Front(call), null, call)
            );
            Assert.NotNull(elements);
            Assert.NotEmpty(elements.List);

            var checksWithDevice = Probe.Run(device.Udid(), call);
            Assert.All(checksWithDevice, check =>
                Assert.True(check.Status == DoctorStatus.Pass, $"{check.Name}: {check.Detail}")
            );

            Assert.Contains(device.Apps(), app => app.Info.BundleId == "com.apple.mobilesafari");
            Assert.True(device.App("com.apple.mobilesafari").Info.System);
            Assert.True(device.Launch("com.apple.mobilesafari", [], new Dictionary<string, string>(), true) > 0);
            Assert.NotNull(device.AppPid("com.apple.mobilesafari", call));
            device.Terminate("com.apple.mobilesafari");
            device.Terminate("com.apple.mobilesafari");
            var locale = device.Locale(call);
            device.SetLocale(LocaleSetting.FromTag("fr-FR"), call);
            Assert.Equal("fr-FR", device.Locale(call).Tag());
            device.SetLocale(locale, call);
            return true;
        });
    }

    /// <summary>A booted iPhone, such as the one CI boots before the tests, or else any iPhone.</summary>
    private static CoreDevice Phone(Simulators simulators) =>
        simulators
            .Devices()
            .Where(found => found.Family() == Family.Phone)
            .OrderByDescending(found => found.IsBooted())
            .First();
}

/// <summary>A test that boots a simulator of this Mac and changes it, so it runs only where asked for.</summary>
internal sealed class FactSimulatorAttribute : FactAttribute
{
    public FactSimulatorAttribute()
    {
        if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("E2E_IOS_SIMULATOR_TESTS") != "1")
        {
            Skip = "It boots a simulator: set E2E_IOS_SIMULATOR_TESTS=1 on a Mac.";
        }
    }
}
