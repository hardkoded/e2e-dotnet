// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Engine;

namespace E2E.Bidi.Tests.Surface;

/// <summary>
/// Ported from <c>describe('bidi().doctor')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>. The doctor reads the environment
/// <see cref="EngineDoctorInfo.Env"/> names, where upstream's reads the process's (<c>vi.stubEnv</c>).
/// </summary>
public sealed class BidiDoctorTests
{
    private static EngineDoctorInfo Info(bool headed, IReadOnlyDictionary<string, string?>? env = null) =>
        new()
        {
            TargetName = "bidi",
            ProjectRoot = Directory.GetCurrentDirectory(),
            App = new EngineAppInfo(),
            Env = env ?? new Dictionary<string, string?>(),
            Headed = headed,
            Log = _ => { },
        };

    [Fact]
    public async Task Fails_an_executablePath_that_names_no_executable_file()
    {
        var check = Assert.Single(
            await BidiEngine.Create(new BidiOptions { ExecutablePath = "/nowhere/chrome" }).Doctor!(Info(false))
        );
        Assert.Equal("browser", check.Id);
        Assert.Equal(EngineDoctorStatus.Fail, check.Status);
        var found = Assert.Single(
            await BidiEngine.Create(new BidiOptions { ExecutablePath = Environment.ProcessPath }).Doctor!(Info(false))
        );
        Assert.Equal("browser", found.Id);
        Assert.Equal(EngineDoctorStatus.Pass, found.Status);
    }

    [Fact]
    public async Task Describes_the_build_the_run_takes_the_headless_shell_or_full_Chrome_when_headed()
    {
        var architecture = RuntimeInformation.ProcessArchitecture;
        var supported =
            (OperatingSystem.IsMacOS() && architecture is Architecture.Arm64 or Architecture.X64)
            || (OperatingSystem.IsLinux() && architecture is Architecture.Arm64 or Architecture.X64)
            || (OperatingSystem.IsWindows() && architecture == Architecture.X64);
        if (!supported)
        {
            return;
        }

        var env = new Dictionary<string, string?>
        {
            ["E2E_BIDI_BROWSERS_PATH"] = Path.Combine(Path.GetTempPath(), $"e2e-bidi-doctor-{Environment.ProcessId}"),
        };
        var engine = BidiEngine.Create();
        var headless = (await engine.Doctor!(Info(false, env)))[0];
        Assert.Contains("headless shell", headless.Message, StringComparison.Ordinal);
        var headed = (await engine.Doctor!(Info(true, env)))[0];
        Assert.DoesNotContain("headless shell", headed.Message, StringComparison.Ordinal);
    }
}
