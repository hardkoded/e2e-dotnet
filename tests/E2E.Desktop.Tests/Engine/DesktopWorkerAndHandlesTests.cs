// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Engine;

/// <summary>
/// Ported from <c>describe('desktop(): worker and handles')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>. Only the
/// <c>it</c>s of tester-army/e2e#2885 and tester-army/e2e#2830 are here: the port has no worker or revocable handle (#3372), so the engine's own dispose is the one
/// that closes the app.
/// </summary>
public sealed class DesktopWorkerAndHandlesTests : SurfaceTestBase
{
    /// <summary>
    /// Partial: upstream spies on the driver call and on <c>AppProcess.quit</c> and reads their budgets (500 and 1 000). The port reads only the
    /// clipboard's half off the clock: a restore that waits on another session's Copy for 5 s is cut off at about half of the 2 s cleanup, and the app
    /// then quits. The quit's own full budget is not read.
    /// </summary>
    [Fact]
    public async Task Partial_Gives_clipboard_restoration_half_the_handle_disposal_budget_and_app_quit_the_full_budget()
    {
        var fake = NewFake(
            new Scenario { ["releaseClipboard"] = [Ok(new ReleasedClipboard(true)) with { SleepMs = 5_000 }] }
        );
        var engine = DesktopEngine.Create(new DesktopOptions { Settle = false }, () => fake, new DesktopHost("darwin"));
        var disposed = false;
        Stopwatch started;
        try
        {
            await engine.Init!(
                new EngineInitInfo
                {
                    RunId = "run",
                    TargetName = "desktop",
                    WorkerSlot = 0,
                    Env = new Dictionary<string, string?> { ["PATH"] = "/usr/bin:/bin" },
                    ProjectRoot = Directory.GetCurrentDirectory(),
                    App = new EngineAppInfo { BundleId = "dev.e2e.spike.form" },
                    Log = Logs.Add,
                }
            );
            await engine.StartAttempt!(
                new EngineAttemptContext
                {
                    AttemptId = "attempt",
                    ArtifactsDir = Artifacts(),
                    ResolveSecret = (_, _) => Task.FromResult(""),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                }
            );
            await engine.Session!.Restart!(OperationContext.Test);
            await engine.Keyboard!.Press!("ControlOrMeta+c", OperationContext.Test);
            started = Stopwatch.StartNew();
            disposed = true;
            await engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(2) });
        }
        finally
        {
            // A setup that threw leaves the engine's state directory and app behind: dispose it once, here, on that path only.
            if (!disposed)
            {
                await engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(2) });
            }
        }

        // The restore is cut off at half of the 2 s cleanup (not a quarter, not the whole), and the app still quits inside the rest.
        Assert.InRange(started.ElapsedMilliseconds, 900, 1_999);
        Assert.Matches("could not be put back.*timed out", string.Join('\n', Logs));
        Assert.True(await Gone(fake.Pid));
    }

    [Fact]
    public async Task Hands_a_screenshot_over_as_a_PNG_blob()
    {
        // The window the fake lists by default, so the read after the capture finds the same one.
        var form = Renamed("macos/sign-in-form", "w-8321", "w-mine");
        var (width, height) = TreeSize(form);
        var fake = NewFake(new Scenario { ["snapshot"] = [form], ["screenshot"] = [Capture(width, height)] });
        var engine = DesktopEngine.Create(new DesktopOptions { Settle = false }, () => fake, new DesktopHost("darwin"));
        try
        {
            await engine.Init!(
                new EngineInitInfo
                {
                    RunId = "run",
                    TargetName = "desktop",
                    WorkerSlot = 0,
                    Env = new Dictionary<string, string?> { ["PATH"] = "/usr/bin:/bin" },
                    ProjectRoot = Directory.GetCurrentDirectory(),
                    App = new EngineAppInfo { BundleId = "dev.e2e.spike.form" },
                    Log = Logs.Add,
                }
            );
            await engine.StartAttempt!(
                new EngineAttemptContext
                {
                    AttemptId = "attempt",
                    ArtifactsDir = Artifacts(),
                    ResolveSecret = (_, _) => Task.FromResult(""),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                }
            );
            await engine.Session!.Restart!(OperationContext.Test);
            var shot = await engine.Artifacts!.Screenshot!(
                new EngineScreenshotOptions(Clip: new BoundingBox(0, 0, 100, 50)),
                OperationContext.Test
            );
            Assert.NotNull(shot);
            Assert.Equal("image/png", shot.Type);
            var image = E2E.Internal.ImageOps.DecodePng(await shot.ToArrayAsync());
            Assert.Equal((100, 50), (image.Width, image.Height));
        }
        finally
        {
            await engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(2) });
        }
    }
}
