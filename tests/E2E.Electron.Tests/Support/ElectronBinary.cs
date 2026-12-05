// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>
/// The Electron binary the integration tests start. Port of upstream's <c>tests/integration/electron-binary.ts</c>: upstream takes the one its
/// <c>electron</c> dev dependency installs, resolved from the package root like the engine's <c>resolveExecutable</c>. The port has no such package
/// root, so the root is a directory with <c>node_modules/electron</c> in it: the <c>ELECTRON_TEST_ROOT</c> environment variable, else the nearest
/// directory above the test binaries that has one. Install it with <c>npm i electron</c> in that directory. <c>ELECTRON_OVERRIDE_DIST_PATH</c> works
/// as it does for the engine.
/// </summary>
internal static class ElectronBinary
{
    private static readonly object s_gate = new();
    private static Task? s_ensured;

    /// <summary>The package root the binary is resolved from. .NET-only: upstream's is <c>import.meta.dirname/../..</c>.</summary>
    public static string PackageRoot
    {
        get
        {
            var named = Environment.GetEnvironmentVariable("ELECTRON_TEST_ROOT");
            if (!string.IsNullOrEmpty(named))
            {
                return Path.GetFullPath(named);
            }

            for (
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                directory is not null;
                directory = directory.Parent
            )
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "node_modules", "electron")))
                {
                    return directory.FullName;
                }
            }

            return AppContext.BaseDirectory;
        }
    }

    /// <summary>The process's environment as a launch takes it, without what would start Electron as plain Node.js. Upstream's <c>launchEnvironment</c>.</summary>
    public static Dictionary<string, string> LaunchEnvironment()
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (
                entry.Value is string value
                && (string)entry.Key is var key
                && key is not ("ELECTRON_RUN_AS_NODE" or "NODE_OPTIONS")
            )
            {
                env[key] = value;
            }
        }

        return env;
    }

    /// <summary>The binary, ready to start. Upstream's <c>electronBinary</c>.</summary>
    public static string Binary()
    {
        EnsureAsync().GetAwaiter().GetResult();
        return ElectronExecutable.ResolveExecutable(PackageRoot, null, Env());
    }

    /// <summary>Upstream's suite global setup (<c>default</c> export): downloads the binary once, before tests that run side by side each start a download. A failed setup is not kept: the next call tries again.</summary>
    public static Task EnsureAsync()
    {
        lock (s_gate)
        {
            if (s_ensured is { IsFaulted: false, IsCanceled: false })
            {
                return s_ensured;
            }

            return s_ensured = ElectronExecutable.EnsureElectronBinaryAsync(
                PackageRoot,
                null,
                Env(),
                Console.WriteLine,
                CancellationToken.None
            );
        }
    }

    private static Dictionary<string, string?> Env()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var pair in LaunchEnvironment())
        {
            env[pair.Key] = pair.Value;
        }

        return env;
    }
}
