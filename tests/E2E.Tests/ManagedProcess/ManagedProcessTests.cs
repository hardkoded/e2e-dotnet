// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using ManagedProcessUnderTest = E2E.ManagedProcess;

namespace E2E.Tests.ManagedProcess;

/// <summary>ManagedProcess: the readiness wait honours the run's interrupt, <c>reuseExisting</c> attaches (<c>tests/unit/managed-process.test.ts</c>).</summary>
public sealed class ManagedProcessTests
{
    [Fact]
    public async Task Releases_the_response_body_of_a_failed_readiness_probe_and_the_one_that_succeeds()
    {
        await using var server = new UnfinishedBodyServer(503, 200);
        var app = new ManagedProcessUnderTest(
            "command",
            AppProgram.Command(["idle"], TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1)),
            Directory.GetCurrentDirectory(),
            new Readiness(server.Url)
        );
        try
        {
            await app.StartAsync(CancellationToken.None);
            var released = await server.Released.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { 503, 200 }, released);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Theory]
    [InlineData("preflight")]
    [InlineData("startup")]
    public async Task Cancels_an_in_flight_readiness_probe(string phase)
    {
        var probing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestServer(request =>
        {
            if (phase == "startup" && request == 1)
            {
                return Task.FromResult<int?>(503);
            }

            // Keep the actual HTTP response pending until cancellation.
            probing.TrySetResult();
            return Task.FromResult<int?>(null);
        });
        var app = new ManagedProcessUnderTest(
            "app.command",
            AppProgram.Command(["idle"], TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1)),
            Directory.GetCurrentDirectory(),
            new Readiness(server.Url)
        );
        using var cancel = new CancellationTokenSource();
        var pending = app.StartAsync(cancel.Token);
        try
        {
            await probing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await cancel.CancelAsync();

            // The start ends by cancellation, promptly.
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(phase == "startup", app.Spawned);
        }
        finally
        {
            await cancel.CancelAsync();
            await pending.ContinueWith(_ => { }, TaskScheduler.Default);
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task Stops_waiting_for_readiness_and_takes_the_process_down_when_the_signal_aborts()
    {
        var app = new ManagedProcessUnderTest(
            "app.command",
            AppProgram.Command(["idle"], TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2)),
            Directory.GetCurrentDirectory(),
            new Readiness("http://127.0.0.1:1/")
        );
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var startedAt = DateTime.UtcNow;

        // A cancelled token surfaces as cancellation, not as a start that quietly returns.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.StartAsync(cancel.Token));
        Assert.True(DateTime.UtcNow - startedAt < TimeSpan.FromSeconds(5));
        await app.StopAsync();
    }

    // Spawning a missing executable throws at once here, where upstream's child has no pid and its start resolves, so the start fails.
    [Fact]
    public async Task Partial_Finishes_stopping_when_startup_is_cancelled_as_a_missing_executable_fails_to_spawn()
    {
        using var cancel = new CancellationTokenSource();
        var app = new ManagedProcessUnderTest(
            "command",
            new CommandConfig { Executable = "no-such-executable" },
            Directory.GetCurrentDirectory(),
            new Readiness("http://127.0.0.1:1/"),
            new ManagedProcessHooks
            {
                // Upstream's `env` getter queues the abort; this one runs as the child's environment is read.
                Env = new CancellingEnvironment(cancel),
            }
        );

        await Assert.ThrowsAnyAsync<Exception>(() => app.StartAsync(cancel.Token));

        Assert.True(cancel.IsCancellationRequested);
        await ManagedProcessUnderTest.StopsSettled().WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class CancellingEnvironment(CancellationTokenSource cancel) : IReadOnlyDictionary<string, string?>
    {
        public IEnumerable<string> Keys
        {
            get
            {
                cancel.Cancel();
                return [];
            }
        }

        public IEnumerable<string?> Values => [];

        public int Count => 0;

        public string? this[string key] => null;

        public bool ContainsKey(string key)
        {
            cancel.Cancel();
            return false;
        }

        public bool TryGetValue(string key, out string? value)
        {
            cancel.Cancel();
            value = null;
            return false;
        }

        public IEnumerator<KeyValuePair<string, string?>> GetEnumerator()
        {
            cancel.Cancel();
            return Enumerable.Empty<KeyValuePair<string, string?>>().GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public async Task Waits_for_an_in_flight_stop_when_stop_is_called_a_second_time_concurrently()
    {
        if (OperatingSystem.IsWindows())
        {
            // Upstream skips it there (it.skipIf(win32)): Windows has no SIGTERM handler to hold the shutdown.
            return;
        }

        var dir = Directory.CreateTempSubdirectory("e2e-mp-stop-race-").FullName;
        var stoppingFile = Path.Combine(dir, "stopping");
        var releaseFile = Path.Combine(dir, "release-stop");
        var stoppedFile = Path.Combine(dir, "stopped");
        var port = AppProgram.FreePort();
        var app = new ManagedProcessUnderTest(
            "app.command",
            AppProgram.Command(
                ["serve-hold", port.ToString(System.Globalization.CultureInfo.InvariantCulture)],
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(10)
            ),
            dir,
            new Readiness("http://127.0.0.1:" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/")
        );
        try
        {
            await app.StartAsync();
            var firstStop = app.StopAsync();
            await AppProgram.WaitFor(() => File.Exists(stoppingFile));
            var secondReturned = false;
            var secondStop = app.StopAsync().ContinueWith(_ => secondReturned = true, TaskScheduler.Default);
            await Task.Delay(150);
            Assert.False(secondReturned);
            Assert.False(File.Exists(stoppedFile));
            await File.WriteAllTextAsync(releaseFile, "1");
            await Task.WhenAll(firstStop, secondStop);
            Assert.True(secondReturned);
            Assert.True(File.Exists(stoppedFile));
        }
        finally
        {
            await File.WriteAllTextAsync(releaseFile, "1");
            await app.StopAsync();
            Directory.Delete(dir, true);
        }
    }
}
