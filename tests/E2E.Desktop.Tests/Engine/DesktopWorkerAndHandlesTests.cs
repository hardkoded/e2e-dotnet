// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Engine;

/// <summary>
/// Ported from <c>describe('desktop(): worker and handles')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>. Only the
/// <c>it</c>s of e2e-inc/e2e#2885 and e2e-inc/e2e#2830 are here: the port has no worker or revocable handle (#3372), so the engine's own dispose is the one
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

    /// <summary>
    /// Partial: upstream's <c>it.each</c> of two steps opens through <c>runtime.launch</c> and closes through the handle's <c>dispose</c>, and checks that a
    /// second <c>dispose</c> of the closing handle shares its close. The port has no revocable handle (#3372), so the attempt's start and end stand for
    /// the open and the close, and there is no second dispose to share.
    /// </summary>
    [Theory]
    [InlineData("restores the clipboard")]
    [InlineData("quits its app")]
    public async Task Partial_Keeps_the_screen_taken_while_a_closing_context_still_does_a_step_so_its_close_never_quits_the_next_ones_app(
        string step
    )
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = NewFake(
            step == "restores the clipboard"
                ? new Scenario { ["releaseClipboard"] = [Ok(new ReleasedClipboard(false)) with { Until = held.Task }] }
                : null
        );
        if (step == "quits its app")
        {
            // The quit looks up the processes the app started before it kills any: held there, the app still runs.
            fake.HoldProcessesCarrying = held.Task;
        }

        var (surface, _) = await Initialized(fake);
        StartAttempt(surface);
        await surface.RestartAsync(Operation());
        var firstApp = fake.Pid;
        if (step == "restores the clipboard")
        {
            // Only a Copy or Cut makes the engine hold the clipboard it restores.
            await surface.PressKeyAsync("ControlOrMeta+c", Operation());
        }

        var closing = surface.EndAttemptAsync(CancellationToken.None, 5_000);
        try
        {
            await WaitFor(() =>
                step == "restores the clipboard"
                    ? fake.Of("releaseClipboard").Count == 1
                    : fake.Of("processesCarrying").Count == 1
            );
            await Rejects(
                Task.Run(() => StartAttempt(surface)),
                code: "UNSUPPORTED_CAPABILITY",
                message: "still closing"
            );
            Assert.True(LaunchOwnership.Alive(firstApp));
            Assert.Single(fake.Of("launch"));
        }
        finally
        {
            held.SetResult();
        }

        await closing;
        Assert.Single(fake.Of("releaseClipboard"));
        Assert.True(await Gone(firstApp));
        StartAttempt(surface);
        await surface.RestartAsync(Operation());
        Assert.True(LaunchOwnership.Alive(fake.Pid));
    }

    /// <summary>Partial: the port has no revocable handle (#3372), so the attempt's end stands for the handle's dispose and the next start for the next launch.</summary>
    [Fact]
    public async Task Partial_Frees_the_screen_for_the_next_context_when_a_close_fails()
    {
        var (surface, fake) = await Initialized();
        StartAttempt(surface);
        await surface.RestartAsync(Operation());
        fake.LookupFails = true;
        await Rejects(surface.EndAttemptAsync(CancellationToken.None, 5_000), code: "ENGINE_FAILURE");
        fake.LookupFails = false;
        StartAttempt(surface);
        await surface.EndAttemptAsync(CancellationToken.None, 5_000);
        Assert.True(await Gone(fake.Pid));
    }

    /// <summary>
    /// .NET-only (no upstream <c>it</c>): upstream's e2e-inc/e2e#3479 memoizes the desktop runtime's dispose so a repeated dispose reports the original
    /// result, even after the driver shut down. The port keeps one surface per engine and re-inits it, so the memo lives for one init scope.
    /// </summary>
    [Fact]
    public async Task Reports_the_original_result_on_a_repeated_dispose_and_disposes_again_on_the_next_init()
    {
        var fake = NewFake(new Scenario { ["launch"] = [Failure("TIMEOUT", "delivered_unverified")] });
        var engine = DesktopEngine.Create(new DesktopOptions { Settle = false }, () => fake, new DesktopHost("darwin"));
        try
        {
            await InitEngine(engine);
            await StartAttemptOnEngine(engine);
            await Rejects(engine.Session!.Restart!(OperationContext.Test), "ACTION_MAY_HAVE_COMMITTED");
            fake.LookupFails = true;
            await Rejects(
                engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(1) }),
                message: "could not tell"
            );
            // The first dispose shut the driver down; the repeated dispose reports the same failure rather than disposing again.
            var calls = fake.Calls.Count;
            await Rejects(
                engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(1) }),
                message: "could not tell"
            );
            Assert.Equal(calls, fake.Calls.Count);
            // A new init starts a new scope whose dispose runs instead of returning the last scope's failure.
            fake.LookupFails = false;
            await InitEngine(engine);
            await engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(2) });
        }
        finally
        {
            try
            {
                await engine.Dispose!(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(2) });
            }
            catch (Exception cause)
            {
                // A failed dispose is memoized: the test's own assertion is the failure to report.
                Logs.Add($"dispose after the test: {cause.Message}");
            }
        }
    }

    private async Task InitEngine(EngineHandle engine)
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
    }

    private Task StartAttemptOnEngine(EngineHandle engine) =>
        engine.StartAttempt!(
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
}
