// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;

namespace E2E.Argent.Mobile.Tests.Daemon;

/// <summary>
/// Ports <c>packages/argent-cloud/tests/unit/daemon.test.ts</c>, whose tests sit outside any <c>describe</c>. The last test there, which
/// takes the reply of a driver child process whose exit is reported before its reply, has no counterpart: the port runs the driver in
/// process (see <see cref="ArgentDriver"/>), so there is no child, no IPC and no reply to order.
/// </summary>
public sealed class DaemonTests : IDisposable
{
    private readonly List<string> _roots = [];
    private readonly List<Process> _processes = [];

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    public void Dispose()
    {
        foreach (var process in _processes)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Exited.
                System.Diagnostics.Debug.WriteLine("ignored");
            }

            process.Dispose();
        }

        foreach (var root in _roots)
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private string Root()
    {
        var root = Directory.CreateTempSubdirectory("argent-daemon-").FullName;
        _roots.Add(root);
        return root;
    }

    private Process Bystander()
    {
        var process = Process.Start(
            new ProcessStartInfo("node", ["-e", "setInterval(() => {}, 1000)"]) { UseShellExecute = false }
        )!;
        _processes.Add(process);
        return process;
    }

    private static Task WriteDaemonJson(string state, int pid)
    {
        Directory.CreateDirectory(state);
        return File.WriteAllTextAsync(Path.Combine(state, "daemon.json"), JsonSerializer.Serialize(new { pid }));
    }

    /// <summary>A stop whose <c>daemon stop</c> fails, as upstream's does against a directory that holds no real daemon.</summary>
    private static ArgentDaemon Daemon(LeaseTeardown teardown) =>
        new(teardown, static (_, _, _) => throw new InvalidOperationException("daemon stop failed"));

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private static async Task StopAsync(ArgentDaemon daemon, string state)
    {
        try
        {
            await daemon.StopAsync(state, new Dictionary<string, string?>(), CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // Upstream's tests ignore a failed stop too.
            System.Diagnostics.Debug.WriteLine("ignored");
        }
    }

    /// <summary>A process table that reads <c>/proc</c> from <paramref name="reads"/>, as Linux's, whatever the host.</summary>
    private sealed class MockedTable(Func<string, string> reads, Func<IEnumerable<string>>? entries = null)
        : ProcessTable
    {
        public override bool IsLinux => true;

        public override string ReadText(string path) => reads(path);

        public override IEnumerable<string> ProcEntries() => entries?.Invoke() ?? base.ProcEntries();
    }

    [Fact]
    public async Task LeavesAloneAProcessThatTookOverThePidOfADaemonJsonWhichIsNotAnAgentDeviceDaemon()
    {
        var root = Root();
        var bystander = Bystander();
        await WriteDaemonJson(Path.Combine(root, "state"), bystander.Id);

        await StopAsync(Daemon(LeaseTeardown.Default), Path.Combine(root, "state"));
        await Task.Delay(500);

        Assert.False(bystander.HasExited);
    }

    [LinuxOnlyFact]
    public async Task LeavesAloneAnAgentDeviceDaemonThatTookOverThePidOfADaemonJsonStartedForAnotherLease()
    {
        var root = Root();
        using var daemon = await FakeDaemon.StartAsync(
            root,
            FakeDaemon.When.Now,
            Path.Combine(root, "other-lease", "state")
        );
        var recorder = await daemon.ChildAsync();
        try
        {
            await WriteDaemonJson(Path.Combine(root, "state"), daemon.Pid);

            await StopAsync(Daemon(LeaseTeardown.Default), Path.Combine(root, "state"));

            Assert.True(FakeDaemon.Running(daemon.Pid));
            Assert.True(FakeDaemon.Running(recorder));
        }
        finally
        {
            Posix.Kill(recorder, Posix.Sigkill);
        }
    }

    [LinuxOnlyFact]
    public async Task SignalsNoProcessThatTookOverTheDaemonsPidAfterTheDaemonWasIdentified()
    {
        var root = Root();
        var state = Path.Combine(root, "state");
        var bystander = Bystander();
        var pid = bystander.Id;
        var starts = 0;

        // Read from /proc, as on Linux: the agent-device daemon at first, then a process started later.
        var table = new MockedTable(file =>
            file == $"/proc/{pid}/stat"
                ? $"{pid} (node) S 1 {pid} {pid} 0 -1 0 0 0 0 0 0 0 0 0 20 0 1 0 {(starts++ == 0 ? 100 : 200)} 0"
            : file == $"/proc/{pid}/cmdline" ? "node\0agent-device\0"
            : file == $"/proc/{pid}/environ" ? $"AGENT_DEVICE_STATE_DIR={state}\0"
            : throw new IOException($"unexpected read of {file}")
        );
        await WriteDaemonJson(state, pid);

        await StopAsync(Daemon(new LeaseTeardown(table)), state);
        await Task.Delay(500);

        Assert.False(bystander.HasExited);
    }

    [LinuxOnlyFact]
    public async Task SignalsNoGroupThroughProcessesReadAfterTheDaemonsPidChangedHands()
    {
        var root = Root();
        var state = Path.Combine(root, "state");
        var bystander = Bystander();
        var pid = bystander.Id;
        const int member = 4_000_000;
        var starts = 0;

        // Read from /proc, as on Linux: the daemon at first, then, after its group was read, a process started later that leads a new
        // group with the same id, holding a process that looks like one the daemon left.
        var table = new MockedTable(
            file =>
                file == $"/proc/{pid}/stat"
                    ? $"{pid} (node) S 1 {pid} {pid} 0 -1 0 0 0 0 0 0 0 0 0 20 0 1 0 {(starts++ == 0 ? 100 : 200)} 0"
                : file == $"/proc/{pid}/cmdline" ? "node\0agent-device\0"
                : file == $"/proc/{pid}/environ" ? $"AGENT_DEVICE_STATE_DIR={state}\0"
                : file == $"/proc/{member}/stat"
                    ? $"{member} (sh) S {pid} {pid} {pid} 0 -1 0 0 0 0 0 0 0 0 0 20 0 1 0 150 0"
                : file == $"/proc/{member}/cmdline" ? "sh\0"
                : throw new IOException($"unexpected read of {file}"),
            () => [pid.ToString(), member.ToString()]
        );
        await WriteDaemonJson(state, pid);

        await StopAsync(Daemon(new LeaseTeardown(table)), state);
        await Task.Delay(500);

        Assert.False(bystander.HasExited);
    }

    [LinuxOnlyFact]
    public async Task StopsAProcessLeftInTheDaemonsGroupOnceTheDaemonIsGone()
    {
        var root = Root();
        using var daemon = await FakeDaemon.StartAsync(root, FakeDaemon.When.Now, Path.Combine(root, "state"));
        var recorder = await daemon.ChildAsync();
        try
        {
            await WriteDaemonJson(Path.Combine(root, "state"), daemon.Pid);

            await StopAsync(Daemon(LeaseTeardown.Default), Path.Combine(root, "state"));

            Assert.False(FakeDaemon.Running(recorder));
        }
        finally
        {
            Posix.Kill(recorder, Posix.Sigkill);
        }
    }

    [LinuxOnlyFact]
    public async Task SignalsNoLeaderlessGroupThatHasNoneOfTheProcessesItHadWhileTheDaemonRan()
    {
        var root = Root();

        // The process the daemon starts as it exits stands for one of another group that took over its id.
        using var daemon = await FakeDaemon.StartAsync(root, FakeDaemon.When.OnSigterm, Path.Combine(root, "state"));
        await WriteDaemonJson(Path.Combine(root, "state"), daemon.Pid);

        await StopAsync(Daemon(LeaseTeardown.Default), Path.Combine(root, "state"));
        var bystander = await daemon.ChildAsync();
        await Task.Delay(500);
        try
        {
            Assert.True(FakeDaemon.Running(bystander));
        }
        finally
        {
            Posix.Kill(bystander, Posix.Sigkill);
        }
    }
}
