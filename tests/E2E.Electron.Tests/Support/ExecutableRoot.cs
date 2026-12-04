// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>
/// The scratch directory upstream's <c>executable.test.ts</c> builds at the top of the file: a <c>MyApp.app</c> folder, a <c>package.json</c>
/// and an executable <c>run.sh</c>. .NET-only: xunit makes one per test, where vitest shares one across the file.
/// </summary>
public sealed class ExecutableRoot : IDisposable
{
    public ExecutableRoot()
    {
        Root = Path.Combine(Path.GetTempPath(), "e2e-electron-executable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(Root, "MyApp.app"));
        File.WriteAllText(Path.Combine(Root, "package.json"), "{}");
        // What each platform starts: a script with the execute bit, or on Windows a program image.
        var run = Path.Combine(Root, "run.sh");
        File.WriteAllText(run, OperatingSystem.IsWindows() ? "MZ" : "#!/bin/sh\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(run, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    public string Root { get; }

    public void Dispose() => Directory.Delete(Root, true);

    public static IReadOnlyDictionary<string, string?> Env(params (string Name, string? Value)[] variables) =>
        variables.ToDictionary(v => v.Name, v => v.Value);

    public static string Describe(string project, string? executablePath, IReadOnlyDictionary<string, string?> env, string platform) =>
        ElectronExecutable.DescribeExecutable(project, executablePath, env, platform).Message;
}
