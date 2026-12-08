// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using ManagedProcessUnderTest = E2E.ManagedProcess;

namespace E2E.Tests.ManagedProcess;

/// <summary>.NET-only: no upstream <c>it</c> covers a stop that reaches a process after it exited, which the port's output drain makes possible.</summary>
public sealed class ManagedProcessExitTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-process-exit-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Reports_an_exit_after_readiness_even_when_stop_reaches_the_process_after_it_exited()
    {
        var port = AppProgram.FreePort();
        var reported = new TaskCompletionSource<EngineException>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new ManagedProcessUnderTest(
            "target \"web\" command",
            AppProgram.Command(["serve-crash", port.ToString(CultureInfo.InvariantCulture)], cwd: _dir),
            _dir,
            new Readiness("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/"),
            new ManagedProcessHooks { UnexpectedExit = cause => reported.TrySetResult(cause) }
        );
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process.BeforeExitReport = release.Task;
        await process.StartAsync();
        await File.WriteAllTextAsync(Path.Combine(_dir, "crash"), "");
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (process.Running && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }

        Assert.False(process.Running);

        // The stop finishes, and disposes the process, before the exit is read.
        await process.StopAsync();
        release.SetResult();
        var cause = await reported.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Contains("exited with code 1 after becoming ready", cause.Message, StringComparison.Ordinal);
    }
}
