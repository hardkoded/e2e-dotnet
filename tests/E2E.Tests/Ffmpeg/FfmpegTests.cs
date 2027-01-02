// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using SharedFfmpeg = E2E.Engine.Ffmpeg;

namespace E2E.Tests.Ffmpeg;

/// <summary>Ported from <c>describe('Ffmpeg')</c> in upstream's <c>packages/dom/tests/unit/ffmpeg.test.ts</c>.</summary>
public sealed class FfmpegTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-dom-ffmpeg-").FullName;
    private readonly string _pathExecutable = SharedFfmpeg.PathExecutable;
    private readonly Func<CancellationTokenSource> _deadline = SharedFfmpeg.DownloadDeadline;

    public FfmpegTests()
    {
        SharedFfmpeg.ResetProbe();
    }

    public void Dispose()
    {
        SharedFfmpeg.PathExecutable = _pathExecutable;
        SharedFfmpeg.DownloadDeadline = _deadline;
        SharedFfmpeg.DownloadHandler = null;
        SharedFfmpeg.ResetProbe();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Shares_an_async_PATH_check_and_lets_one_caller_cancel_independently()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Upstream skips it there: the fake ffmpeg is a shell script.
        }

        using var binaries = Fresh();
        var log = FakeOnPath("sleep 0.2\necho libvpx-vp9");
        var env = Env();
        using var cancelled = new CancellationTokenSource();
        var first = binaries.EnsureAsync(env, cancelled.Token);
        var second = binaries.EnsureAsync(env, CancellationToken.None);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal("ffmpeg", await second);
        Assert.Equal("ffmpeg", await binaries.EnsureAsync(env, CancellationToken.None));
        Assert.Equal("probe\n", await File.ReadAllTextAsync(log));
    }

    [Fact]
    public async Task Checks_the_PATH_once_and_reports_each_failed_download_through_the_engine_error()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var binaries = Fresh();
        var log = FakeOnPath("exit 0");
        SharedFfmpeg.DownloadHandler = new StatusHandler();
        var env = Env();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var failure = await Assert.ThrowsAsync<InstallFailedException>(() =>
                binaries.EnsureAsync(env, CancellationToken.None)
            );
            Assert.Contains("HTTP 500", failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal("probe\n", await File.ReadAllTextAsync(log));
    }

    [Fact]
    public async Task Keeps_a_shared_download_running_when_one_caller_cancels()
    {
        using var binaries = Fresh();
        NoFfmpegOnPath();
        var env = Env();
        await PrimePathCheckAsync(binaries, env);
        var transfers = HangingFetch();
        using var cancelled = new CancellationTokenSource();
        var first = binaries.EnsureAsync(env, cancelled.Token);
        var second = binaries.EnsureAsync(env, CancellationToken.None);
        await transfers.WaitForAsync(1);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal(1, transfers.Count);
        Assert.False(transfers[0].IsCancellationRequested);
        binaries.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.True(transfers[0].IsCancellationRequested);
    }

    [Fact]
    public async Task Fails_a_download_that_outlives_its_5_minute_deadline_so_the_next_caller_starts_a_fresh_one()
    {
        using var binaries = Fresh();
        NoFfmpegOnPath();
        var env = Env();
        await PrimePathCheckAsync(binaries, env);
        List<CancellationTokenSource> deadlines = [];
        SharedFfmpeg.DownloadDeadline = () =>
        {
            var deadline = new CancellationTokenSource();
            lock (deadlines)
            {
                deadlines.Add(deadline);
            }

            return deadline;
        };
        var transfers = HangingFetch();
        Task<string>[] stalled =
        [
            binaries.EnsureAsync(env, CancellationToken.None),
            binaries.EnsureAsync(env, CancellationToken.None),
        ];
        await transfers.WaitForAsync(1);
        await deadlines[0].CancelAsync();
        foreach (var call in stalled)
        {
            var failure = await Assert.ThrowsAsync<InstallFailedException>(() => call);
            Assert.Contains("took longer than 300 seconds", failure.Message, StringComparison.Ordinal);
        }

        var retry = binaries.EnsureAsync(env, CancellationToken.None);
        await transfers.WaitForAsync(2);
        Assert.False(transfers[1].IsCancellationRequested);
        await deadlines[1].CancelAsync();
        await Assert.ThrowsAsync<InstallFailedException>(() => retry);
    }

    // With the PATH check done, a call joins its download before it returns, as both calls have in upstream's single thread.
    private static async Task PrimePathCheckAsync(SharedFfmpeg binaries, Dictionary<string, string?> env)
    {
        SharedFfmpeg.DownloadHandler = new StatusHandler();
        await Assert.ThrowsAsync<InstallFailedException>(() => binaries.EnsureAsync(env, CancellationToken.None));
    }

    private static SharedFfmpeg Fresh() => new(static (message, cause) => new InstallFailedException(message, cause));

    private Dictionary<string, string?> Env() => new() { ["E2E_BROWSERS_PATH"] = _dir };

    private string FakeOnPath(string script)
    {
        var executable = Path.Combine(_dir, "ffmpeg-fake");
        File.WriteAllText(executable, $"#!/bin/sh\necho probe >> \"$0.log\"\n{script}\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        SharedFfmpeg.PathExecutable = executable;
        return $"{executable}.log";
    }

    private void NoFfmpegOnPath() => SharedFfmpeg.PathExecutable = Path.Combine(_dir, "ffmpeg-missing");

    private static HangingHandler HangingFetch()
    {
        var handler = new HangingHandler();
        SharedFfmpeg.DownloadHandler = handler;
        return handler;
    }

    private sealed class InstallFailedException(string message, Exception? cause) : Exception(message, cause);

    // A transfer that never answers, as a stalled connection does; only its token ends it.
    private sealed class HangingHandler : HttpMessageHandler
    {
        private readonly List<CancellationToken> _transfers = [];
        private readonly SemaphoreSlim _started = new(0);
        private int _seen;

        public int Count
        {
            get
            {
                lock (_transfers)
                {
                    return _transfers.Count;
                }
            }
        }

        public CancellationToken this[int index]
        {
            get
            {
                lock (_transfers)
                {
                    return _transfers[index];
                }
            }
        }

        public async Task WaitForAsync(int count)
        {
            while (_seen < count)
            {
                Assert.True(await _started.WaitAsync(TimeSpan.FromSeconds(30)), "no transfer started");
                _seen++;
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            lock (_transfers)
            {
                _transfers.Add(cancellationToken);
            }

            _started.Release();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    private sealed class StatusHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
    }
}
