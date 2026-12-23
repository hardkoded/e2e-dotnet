// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ManagedProcess;
using ManagedProcessUnderTest = E2E.ManagedProcess;

namespace E2E.Tests.AppCommandExit;

/// <summary>
/// Upstream's <c>it('names the executable when the OS rejects the server launch')</c> in <c>app-command-exit.test.ts</c>
/// (e2e-inc/e2e#3935). The port checks the <c>APP_UNREACHABLE</c> message only, not the run-level exit code and report.
/// </summary>
public sealed class NamesTheExecutableWhenTheOSRejectsTheServerLaunchTests
{
    [Fact]
    public async Task Partial_Names_the_executable_when_the_OS_rejects_the_server_launch()
    {
        var port = AppProgram.FreePort();
        var url = "http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
        var app = new ManagedProcessUnderTest(
            "app.command",
            new CommandConfig
            {
                Executable = Path.Combine(Path.GetTempPath(), "definitely", "not", "a", "real", "binary"),
            },
            Path.GetTempPath(),
            new Readiness(url)
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => app.StartAsync());
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        // The launch failure names the executable, as upstream's app-command-exit regression does.
        var executable = Path.Combine(Path.GetTempPath(), "definitely", "not", "a", "real", "binary");
        Assert.Contains("failed to start \"" + executable + "\"", failure.Message, StringComparison.Ordinal);
    }
}
