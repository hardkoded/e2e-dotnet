// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace E2E.Argent.Mobile;

public sealed partial class ArgentDevices
{
    /// <summary>
    /// sha256 of agent-device's prebuilt iOS simulator runner, by agent-device version: pinned here, so a release asset replaced after the
    /// fact is refused. Add the new one when <see cref="E2E.Mobile.AgentDeviceVersion.Pinned"/> changes (upstream's <c>RUNNER_SHA256</c>,
    /// which pins the versions its peer range accepts; the port runs the one pinned version).
    /// </summary>
    internal static readonly Dictionary<string, string> RunnerSha256 = new(StringComparer.Ordinal)
    {
        ["0.21.36"] = "b97c4cfbd7c19eab35e3d7220de8e5531bae34cde7c42cd677a577e006b1d2b6",
    };

    internal static readonly HttpClient SharedHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Runner downloads in flight, so that parallel leases on a cold cache download it once.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> RunnerDownloads = new(
        StringComparer.Ordinal
    );

    private async Task<string> SharedRunnerAsync(string version, string cache, CancellationToken cancellationToken)
    {
        // Before a download starts: a lease stopped already would leave it with no one to handle its failure.
        cancellationToken.ThrowIfCancellationRequested();
        var key = $"{version}\0{cache}";

        // Not bound to the first lease's token, which would fail the others when it alone is stopped.
        var pending = RunnerDownloads.GetOrAdd(key, _ => new Lazy<Task<string>>(() =>
            PublishRunnerAsync(key, version, cache)
        ));
        return await pending.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The download, forgotten once it settles whoever still waits, so a failed one is not kept for the next lease.</summary>
    private async Task<string> PublishRunnerAsync(string key, string version, string cache)
    {
        try
        {
            return await ReleaseRunnerAsync(version, cache).ConfigureAwait(false);
        }
        finally
        {
            RunnerDownloads.TryRemove(key, out _);
        }
    }

    /// <summary>
    /// agent-device's own prebuilt runner for <paramref name="version"/>, from its GitHub release, checked against the pinned sha256 and
    /// kept in the cache. It is what Limrun runs, and it needs no Xcode here (upstream's <c>releaseRunner</c>).
    /// </summary>
    private async Task<string> ReleaseRunnerAsync(string version, string cache)
    {
        var app = Path.Combine(cache, $"runner-{version}", "Runner.app");

        // Info.plist: a directory left half there is no runner.
        if (File.Exists(Path.Combine(app, "Info.plist")))
        {
            return app;
        }

        if (!_host.RunnerSha256.TryGetValue(version, out var sha256))
        {
            throw new InvalidOperationException(
                $"E2E.Argent.Mobile pins no runner sha256 for agent-device {version}; add it to RunnerSha256 in src/E2E.Argent.Mobile/ArgentDevices.Runner.cs"
            );
        }

        var url =
            $"https://github.com/callstack/agent-device/releases/download/v{version}/agent-device-ios-runner-{version}.app.tar.gz";
        var archive = await DownloadAsync(url, cache).ConfigureAwait(false);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(archive)), sha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{url} does not match the runner sha256 pinned for agent-device {version}"
            );
        }

        Directory.CreateDirectory(cache);
        var staging = Path.Combine(cache, $".runner-{version}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            await using (var stream = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress))
            {
                await TarFile.ExtractToDirectoryAsync(stream, staging, overwriteFiles: true).ConfigureAwait(false);
            }

            var extracted = Directory
                .EnumerateDirectories(staging, "*", SearchOption.AllDirectories)
                .FirstOrDefault(entry => Path.GetFileName(entry) == $"agent-device-ios-runner-{version}.app")
                ?? throw new InvalidOperationException(
                    $"agent-device {version} runner archive holds no agent-device-ios-runner-{version}.app"
                );
            Directory.CreateDirectory(Path.GetDirectoryName(app)!);

            // Other e2e processes may share the cache: only one at a time replaces or publishes the runner.
            using (await CacheLock.HoldAsync($"{Path.GetDirectoryName(app)}.lock").ConfigureAwait(false))
            {
                // Under the lock no one else publishes, so a runner without its Info.plist is a leftover.
                if (!File.Exists(Path.Combine(app, "Info.plist")))
                {
                    if (Directory.Exists(app))
                    {
                        Directory.Delete(app, recursive: true);
                    }

                    Directory.Move(extracted, app);
                }
            }

            return app;
        }
        finally
        {
            TryDeleteDirectory(staging);
        }
    }

    /// <summary>Fetches <paramref name="url"/> (the body too) within 5 minutes (upstream's <c>download</c>).</summary>
    private async Task<byte[]> DownloadAsync(string url, string cache)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            using var response = await _host
                .Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, bound.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"it answered {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsByteArrayAsync(bound.Token).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is HttpRequestException or OperationCanceledException or IOException)
        {
            throw Unreachable(url, cache, cause);
        }
    }

    /// <summary>A first run's download that failed, with what to do on a machine that can't reach GitHub (upstream's <c>unreachable</c>).</summary>
    private static InvalidOperationException Unreachable(string url, string cache, Exception cause) =>
        new(
            $"ArgentDevices could not download {url}: {cause.Message}. A machine's first run downloads agent-device's iOS runner, which agent-device publishes only on github.com. "
                + $"Allow github.com and release-assets.githubusercontent.com, or copy {Path.Combine(cache, "runner-*")} from a machine that has run the tests: https://e2e.com/docs/integrations/argent#troubleshooting",
            cause
        );
}
