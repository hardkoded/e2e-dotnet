// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text;
using E2E.Internal;

namespace E2E.Cli.Tests.CliRunOutput;

/// <summary>
/// Upstream's <c>describe('exitIfStopped')</c> of <c>tests/unit/cli-run-output.test.ts</c>. The kill of the app process trees is
/// a fake, as upstream mocks it, and a backed-up terminal is a writer whose flush waits.
/// </summary>
public sealed class ExitIfStoppedTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);

    // Partial: upstream also exits for exit codes 0 and 3 when work was left behind. A .NET process ends when Main returns, so
    // left-behind work does not hold it open and the port has no `leftWorkBehind`.
    [Fact(
        DisplayName = "exits once stdout and stderr took what was written when work was left behind, whatever the exit code, or after Ctrl-C"
    )]
    public async Task Partial_Exits_once_stdout_and_stderr_took_what_was_written_after_Ctrl_C()
    {
        var pending = new ConcurrentQueue<string>();
        await using var stdout = new BackedUpWriter("stdout", pending);
        await using var stderr = new BackedUpWriter("stderr", pending);
        var exits = 0;
        var exited = RunOutput.ExitIfStopped(130, stdout, stderr, () => exits++, () => { });
        await WaitForFlushesAsync(pending);
        Assert.Equal(["stdout", "stderr"], pending);

        stdout.Release();
        await Task.Delay(Settle);
        Assert.Equal(0, exits);
        stderr.Release();
        await exited.WaitAsync(Bound);
        Assert.Equal(1, exits);
    }

    [Fact(DisplayName = "lets a release still in flight finish before it exits after Ctrl-C")]
    public async Task Lets_a_release_still_in_flight_finish_before_it_exits_after_Ctrl_C()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ManagedProcess.TrackStop(release.Task);
        var pending = new ConcurrentQueue<string>();
        await using var stdout = new BackedUpWriter("stdout", pending);
        await using var stderr = new BackedUpWriter("stderr", pending);
        var exits = 0;
        try
        {
            var exited = RunOutput.ExitIfStopped(130, stdout, stderr, () => exits++, () => { });
            await Task.Delay(Settle);
            Assert.Empty(pending);
            Assert.Equal(0, exits);

            release.SetResult();
            stdout.Release();
            stderr.Release();
            await exited.WaitAsync(Bound);
            Assert.Equal(1, exits);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [Fact(DisplayName = "leaves the process to end on its own when nothing stopped it")]
    public async Task Leaves_the_process_to_end_on_its_own_when_nothing_stopped_it()
    {
        var pending = new ConcurrentQueue<string>();
        await using var stdout = new BackedUpWriter("stdout", pending);
        await using var stderr = new BackedUpWriter("stderr", pending);
        var exits = 0;
        foreach (var code in new[] { 0, 1, 3 })
        {
            await RunOutput.ExitIfStopped(code, stdout, stderr, () => exits++, () => { });
        }

        Assert.Equal(0, exits);
        Assert.Empty(pending);
    }

    private static async Task WaitForFlushesAsync(ConcurrentQueue<string> pending)
    {
        using var bound = new CancellationTokenSource(Bound);
        while (pending.Count < 2)
        {
            await Task.Delay(10, bound.Token);
        }
    }

    private sealed class BackedUpWriter(string name, ConcurrentQueue<string> pending) : TextWriter
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Encoding Encoding => Encoding.UTF8;

        public void Release() => _released.TrySetResult();

        public override Task FlushAsync()
        {
            pending.Enqueue(name);
            return _released.Task;
        }
    }
}
