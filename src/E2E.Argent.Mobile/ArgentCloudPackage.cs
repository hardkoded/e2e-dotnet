// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace E2E.Argent.Mobile;

/// <summary>
/// The <c>argent-cloud</c> npm package, which carries Argent Cloud's client. Upstream depends on it and calls its <c>binaryPath()</c>; the
/// port has no npm dependency, so it installs the pinned release into its cache once, the way <c>E2E.TestMu.Mobile</c> installs
/// agent-device's plugin. .NET-only. The client is proprietary software of Software Mansion, licensed only for use with Argent and Argent Cloud.
/// </summary>
internal static class ArgentCloudPackage
{
    /// <summary>The release upstream pins as its dependency.</summary>
    public const string Version = "1.9.2";

    private static readonly SemaphoreSlim Installing = new(1, 1);

    /// <summary>The absolute path of the argent-cloud binary for this machine, installed on first use.</summary>
    public static async Task<string> BinaryPathAsync(string cache, CancellationToken cancellationToken)
    {
        var package = PlatformPackage();
        var root = Path.Combine(cache, $"argent-cloud-{Version}");
        var binary = Path.Combine(root, "node_modules", package, "bin", "argent-cloud");
        var marker = Path.Combine(root, ".installed");
        if (File.Exists(marker) && File.Exists(binary))
        {
            return binary;
        }

        await Installing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Other e2e processes may share the cache: one install at a time, and a finished one is marked.
            Directory.CreateDirectory(cache);
            using (await CacheLock.HoldAsync($"{root}.lock", cancellationToken).ConfigureAwait(false))
            {
                if (!File.Exists(marker) || !File.Exists(binary))
                {
                    await InstallAsync(cache, root, cancellationToken).ConfigureAwait(false);
                    await File.WriteAllTextAsync(marker, "", cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            Installing.Release();
        }

        return File.Exists(binary)
            ? binary
            : throw new InvalidOperationException(
                $"{package} is not installed, so argent-cloud has no binary to run. Reinstall argent-cloud with optional dependencies enabled (without --omit=optional)."
            );
    }

    /// <summary>The npm package that carries the binary for this machine; throws when there is none (upstream's <c>platformPackage</c>).</summary>
    internal static string PlatformPackage()
    {
        var key =
            (
                OperatingSystem.IsMacOS() ? "darwin"
                : OperatingSystem.IsLinux() ? "linux"
                : "win32"
            )
            + "-"
            + RuntimeInformation.OSArchitecture switch
            {
                Architecture.Arm64 => "arm64",
                Architecture.X64 => "x64",
                var other => other.ToString().ToLowerInvariant(),
            };
        var package = key switch
        {
            "darwin-arm64" => "@swmansion/argent-cloud-darwin-arm64",
            "linux-arm64" => "@swmansion/argent-cloud-linux-arm64",
            "linux-x64" => "@swmansion/argent-cloud-linux-x64",
            _ => null,
        };
        if (package is null)
        {
            throw new InvalidOperationException(
                key switch
                {
                    "darwin-x64" => "argent-cloud runs on Apple Silicon Macs only.",
                    _ when key.StartsWith("win32-", StringComparison.Ordinal) =>
                        "There is no argent-cloud build for Windows. Run it inside WSL instead.",
                    _ =>
                        $"There is no argent-cloud build for {key}. Builds exist for darwin-arm64, linux-arm64, linux-x64.",
                }
            );
        }

        if (OperatingSystem.IsLinux() && IsMusl())
        {
            throw new InvalidOperationException(
                "argent-cloud needs glibc 2.35 or newer; there is no build for musl-based Linux such as Alpine."
            );
        }

        return package;
    }

    private static bool IsMusl()
    {
        try
        {
            return Directory.EnumerateFileSystemEntries("/lib", "ld-musl-*").Any();
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task InstallAsync(string cache, string root, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(root);
        var start = new ProcessStartInfo(ResolveNpm())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (
            var argument in new[]
            {
                "install",
                "--prefix",
                root,
                "--no-save",
                "--no-audit",
                "--no-fund",
                "--loglevel=error",
                $"argent-cloud@{Version}",
            }
        )
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("npm did not start");
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(TimeSpan.FromMinutes(3));
        var output = process.StandardOutput.ReadToEndAsync(bound.Token);
        var error = process.StandardError.ReadToEndAsync(bound.Token);
        try
        {
            await process.WaitForExitAsync(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException($"npm did not install argent-cloud@{Version} within 3 minutes");
        }

        await output.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"npm could not install argent-cloud@{Version} into {cache}: {(await error.ConfigureAwait(false)).Trim()}"
            );
        }
    }

    private static string ResolveNpm()
    {
        foreach (
            var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(
                ':',
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            var candidate = Path.Combine(entry, "npm");
            if (Path.IsPathFullyQualified(entry) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "npm";
    }
}
