// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Bidi.Install;
using E2E.Bidi.Tests.Support;

namespace E2E.Bidi.Tests.InstallCancel;

/// <summary>Ported from <c>describe.skipIf(process.platform === 'win32')('cancelling an install while it unpacks')</c> in upstream's <c>packages/bidi/tests/unit/install-cancel.test.ts</c>.</summary>
[Collection(InstallCollection.Name)]
public sealed class CancellingAnInstallWhileItUnpacksTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-cancel-").FullName;
    private readonly byte[] _body = "an archive the stand-in tool never reads"u8.ToArray();
    private readonly LocalServer _server = new();
    private readonly string? _savedPath = Environment.GetEnvironmentVariable("PATH");

    public CancellingAnInstallWhileItUnpacksTests() => _server.Set("browser.zip", _body);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _savedPath);
        _server.Dispose();
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task Rejects_with_CANCELLED_only_once_the_unpacking_tool_has_exited_then_cleans_up()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        // A stand-in for the zip tool that takes a while to stop when signalled, and says when it started and when it exited.
        var bin = Path.Combine(_root, "bin");
        Directory.CreateDirectory(bin);
        var started = Path.Combine(_root, "started");
        var exited = Path.Combine(_root, "exited");
        var tool =
            $"#!/bin/sh\ntrap 'sleep 0.3; touch \"{exited}\"; exit 143' TERM\ntouch \"{started}\"\nwhile :; do sleep 0.05; done\n";
        foreach (var name in new[] { "ditto", "unzip" })
        {
            var file = Path.Combine(bin, name);
            File.WriteAllText(file, tool);
            File.SetUnixFileMode(file, (UnixFileMode)0b111_101_101);
        }

        Environment.SetEnvironmentVariable("PATH", $"{bin}{Path.PathSeparator}{_savedPath ?? ""}");
        var build = new BuildRecord
        {
            Browser = BuildName.Chromium,
            Product = "Test Browser",
            Version = "1.0.0",
            Platform = "test",
            Url = $"{_server.Origin}/browser.zip",
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(_body)),
            Size = _body.Length,
            Archive = ArchiveKind.Zip,
            Executable = "browser/bin/browser",
        };
        var cache = Path.Combine(_root, "cache");
        using var controller = new CancellationTokenSource();
        var install = Builds.DownloadAndExtractAsync(build, cache, _ => { }, controller.Token);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!File.Exists(started) && DateTime.UtcNow < deadline && !install.IsCompleted)
            {
                await Task.Delay(20);
            }

            Assert.True(File.Exists(started));
        }
        finally
        {
            // Cancelled even when the tool never said it started, so no stand-in keeps looping after the test.
            await controller.CancelAsync();

            // And settled before Dispose removes the files the tool is still using.
            await Task.WhenAny(install);
        }

        var error = await Assert.ThrowsAsync<InfrastructureException>(() => install);
        Assert.Equal("CANCELLED", error.Code);
        Assert.True(File.Exists(exited));
        var leftovers = Directory
            .EnumerateFileSystemEntries(cache)
            .Select(Path.GetFileName)
            .Where(name =>
                name!.StartsWith(".download-", StringComparison.Ordinal)
                || name.StartsWith(".staging-", StringComparison.Ordinal)
            )
            .ToList();
        Assert.Equal([], leftovers);
    }
}
