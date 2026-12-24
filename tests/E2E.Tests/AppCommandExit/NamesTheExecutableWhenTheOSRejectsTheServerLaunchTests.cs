// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ManagedProcess;
using static E2E.Tests.AppCommandExit.ServerExits;

namespace E2E.Tests.AppCommandExit;

/// <summary>Upstream's <c>it('names the executable when the OS rejects the server launch')</c> in <c>app-command-exit.test.ts</c> (e2e-inc/e2e#3935).</summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class NamesTheExecutableWhenTheOSRejectsTheServerLaunchTests
{
    [Fact]
    public async Task Names_the_executable_when_the_OS_rejects_the_server_launch()
    {
        var port = AppProgram.FreePort();
        var executable = OperatingSystem.IsWindows() ? ".\\invalid-app.exe" : "./invalid-app.exe/app";
        var project = RunProject.CreateProject();
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(project.Dir, "invalid-app.exe"),
                "This file is not a Windows executable."
            );

            var outcome = await RunAsync(
                project,
                ConfigOf(("local", "app")),
                new Dictionary<string, Service>
                {
                    ["app"] = Define.Server(new ServerOptions { Executable = executable, Port = port }),
                },
                new InMemoryTest("app starts", _ => Task.CompletedTask)
            );

            Assert.Equal(3, outcome.ExitCode);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("APP_UNREACHABLE", error.Code);
            Assert.Contains("\"" + executable + "\"", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
