// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Argent.Mobile.Tests.Cloud;

/// <summary>Ports <c>describe('argentCloud')</c> of <c>packages/argent-cloud/tests/unit/cloud.test.ts</c>.</summary>
public sealed class ArgentCloudTests : IDisposable
{
    private readonly List<string> _roots = [];

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static Dictionary<string, string?> PathEnv() =>
        new() { ["PATH"] = Environment.GetEnvironmentVariable("PATH") };

    private string Root()
    {
        var root = Directory.CreateTempSubdirectory("argent-cloud-").FullName;
        _roots.Add(root);
        return root;
    }

    /// <summary>A client that takes 500 ms to exit on SIGTERM, and notes when it has.</summary>
    private (string Bin, string Ready, string Done) SlowClient()
    {
        var root = Root();
        var bin = Path.Combine(root, "argent-cloud");
        var ready = Path.Combine(root, "ready");
        var done = Path.Combine(root, "done");
        File.WriteAllText(
            bin,
            $"#!/bin/sh\ntrap 'sleep 0.5; touch \"{done}\"; exit 1' TERM\ntouch \"{ready}\"\nwhile :; do sleep 0.1; done\n"
        );
        File.SetUnixFileMode(bin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return (bin, ready, done);
    }

    private static async Task WaitForAsync(string file)
    {
        for (var attempt = 0; attempt < 500 && !File.Exists(file); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(File.Exists(file), $"{file} did not appear within 5 s");
    }

    [Fact]
    public async Task NamesTheCauseWhenArgentCloudCannotBeStarted()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ArgentCloudClient.CallAsync(
                new CloudSession("/nonexistent/argent-cloud", new Dictionary<string, string?>()),
                ["login"]
            )
        );

        // Upstream's cause is Node's ENOENT; .NET names the same failure by its operating-system message.
        Assert.Matches(
            new Regex(
                @"argent-cloud login failed: .*No such file or directory",
                RegexOptions.None,
                TimeSpan.FromSeconds(1)
            ),
            error.Message
        );
    }

    [Fact]
    public async Task SettlesAStoppedCallOnlyOnceArgentCloudHasExited()
    {
        var (bin, ready, done) = SlowClient();
        using var controller = new CancellationTokenSource();
        var call = ArgentCloudClient.CallAsync(new CloudSession(bin, PathEnv()), ["keepalive"], controller.Token);
        try
        {
            await WaitForAsync(ready);
        }
        finally
        {
            await controller.CancelAsync();
            await Task.WhenAny(call);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(File.Exists(done));
    }

    [Fact]
    public async Task StopsAClientThatPrintsWithoutEndAndIgnoresSigtermKeepingNoMoreThanTheOutputLimit()
    {
        var root = Root();
        var bin = Path.Combine(root, "argent-cloud");
        File.WriteAllText(
            bin,
            "#!/usr/bin/env node\nprocess.on('SIGTERM', () => {});\nprocess.stderr.write('cut short');\nconst chunk = Buffer.alloc(1 << 20, 120);\nconst write = () => process.stdout.write(chunk, write);\nwrite();\n"
        );
        File.SetUnixFileMode(bin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var before = GC.GetTotalMemory(forceFullCollection: true);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ArgentCloudClient.CallAsync(new CloudSession(bin, PathEnv()), ["list"])
        );

        Assert.Matches(
            new Regex("printed more than 64 MiB", RegexOptions.None, TimeSpan.FromSeconds(1)),
            error.Message
        );
        Assert.True(GC.GetTotalMemory(forceFullCollection: true) - before < 256L * 1024 * 1024);
    }

    [Fact]
    public async Task NamesATimeoutAndSettlesOnlyOnceArgentCloudHasExited()
    {
        var (bin, ready, done) = SlowClient();
        var call = ArgentCloudClient.CallAsync(
            new CloudSession(bin, PathEnv()),
            ["login"],
            timeout: TimeSpan.FromMilliseconds(300)
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => call);

        Assert.True(File.Exists(ready), "argent-cloud did not trap TERM before the timeout");
        Assert.Matches(
            new Regex(@"argent-cloud login failed: timed out after 0\.3 s", RegexOptions.None, TimeSpan.FromSeconds(1)),
            error.Message
        );
        Assert.True(File.Exists(done));
    }
}
