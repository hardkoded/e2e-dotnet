// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Executable;

/// <summary>Ported from <c>describe('executablePath')</c> in upstream's <c>packages/electron/tests/unit/executable.test.ts</c>.</summary>
public sealed class ExecutablePathTests : IDisposable
{
    private readonly ExecutableRoot _scratch = new();
    private static readonly IReadOnlyDictionary<string, string?> NoEnv = ExecutableRoot.Env();

    private string Root => _scratch.Root;

    public void Dispose() => _scratch.Dispose();

    [Fact]
    public void Starts_a_regular_file_it_may_execute()
    {
        Assert.Equal(Path.Combine(Root, "run.sh"), ElectronExecutable.ResolveExecutable(Root, "run.sh", NoEnv));
        Assert.Equal("pass", ElectronExecutable.DescribeExecutable(Root, "run.sh", NoEnv).Status);
    }

    [Fact]
    public async Task Refuses_a_directory_such_as_an_app_bundle_and_a_file_it_may_not_execute_in_doctor_as_at_launch()
    {
        // Windows starts only a program image, which package.json is not, so it is refused on every platform.
        foreach (var name in new[] { "MyApp.app", "package.json", "missing" })
        {
            Assert.Matches(
                "not an executable file",
                Assert
                    .Throws<ConfigurationException>(() => ElectronExecutable.ResolveExecutable(Root, name, NoEnv))
                    .Message
            );
            var description = ElectronExecutable.DescribeExecutable(Root, name, NoEnv);
            Assert.Equal("fail", description.Status);
            Assert.Contains("not an executable file", description.Message);
        }

        Assert.Contains(
            Path.Combine(Root, "MyApp.app", "Contents", "MacOS", "MyApp"),
            Assert
                .Throws<ConfigurationException>(() => ElectronExecutable.ResolveExecutable(Root, "MyApp.app", NoEnv))
                .Message
        );
        // Checked once in prepare, so a wrong path is one error for the run.
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            ElectronExecutable.EnsureElectronBinaryAsync(Root, "missing", NoEnv, _ => { }, CancellationToken.None)
        );
        Assert.Matches("not an executable file", failure.Message);
    }

    [Fact]
    public void Starts_only_a_program_image_on_Windows_and_names_the_file_to_start_for_a_shortcut_a_folder_and_a_missing_extension()
    {
        var install = Path.Combine(Root, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "MyApp.exe"), "MZ\u0090");
        File.WriteAllText(Path.Combine(install, "Uninstall MyApp.exe"), "MZ\u0090");
        File.WriteAllText(Path.Combine(install, "MyApp.lnk"), "L\u0000");
        File.WriteAllText(Path.Combine(install, "start.cmd"), "@echo off");
        string Problem(string name) => ElectronExecutable.DescribeExecutable(install, name, NoEnv, "win32").Message;
        Assert.Equal(
            Path.Combine(install, "MyApp.exe"),
            ElectronExecutable.ResolveExecutable(install, "MyApp.exe", NoEnv, "win32")
        );
        Assert.Matches(@"not an executable file; it is a shortcut: name the \.exe it points to", Problem("MyApp.lnk"));
        Assert.Matches(@"not an executable file\z", Problem("start.cmd"));
        Assert.Contains($"name the file with its extension, {Path.Combine(install, "MyApp.exe")}", Problem("MyApp"));
        Assert.Contains(
            "name the app's .exe inside the folder (it holds MyApp.exe, Uninstall MyApp.exe)",
            Problem(".")
        );
        Assert.Matches(
            "shortcut",
            Assert
                .Throws<ConfigurationException>(() =>
                    ElectronExecutable.ResolveExecutable(install, "MyApp.lnk", NoEnv, "win32")
                )
                .Message
        );
    }

    [Fact]
    public void Refuses_the_launcher_a_Squirrel_installer_leaves_beside_the_app_and_names_the_app_it_starts()
    {
        var install = Path.Combine(Root, "squirrel");
        foreach (var folder in new[] { "app-3.7.1", "packages" })
        {
            Directory.CreateDirectory(Path.Combine(install, folder));
        }

        foreach (var file in new[] { "MyApp.exe", "Update.exe", Path.Combine("app-3.7.1", "MyApp.exe") })
        {
            File.WriteAllText(Path.Combine(install, file), "MZ\u0090");
        }

        var app = Path.Combine(install, "app-3.7.1", "MyApp.exe");
        string Problem(string name) => ElectronExecutable.DescribeExecutable(install, name, NoEnv, "win32").Message;
        var description = ElectronExecutable.DescribeExecutable(install, "MyApp.exe", NoEnv, "win32");
        Assert.Equal("fail", description.Status);
        Assert.Contains($"name the app itself, {app}", description.Message);
        Assert.Equal(
            app,
            ElectronExecutable.ResolveExecutable(install, Path.Combine("app-3.7.1", "MyApp.exe"), NoEnv, "win32")
        );
        // The hints for a folder and a missing extension skip the launcher too.
        Assert.Contains($"name the app's .exe, {app}", Problem("."));
        Assert.Contains($"name the file with its extension, {app}", Problem("MyApp"));
        // The updater is a program of its own, with no app of its name in the version folders.
        Assert.Equal(
            Path.Combine(install, "Update.exe"),
            ElectronExecutable.ResolveExecutable(install, "Update.exe", NoEnv, "win32")
        );
        // With an update staged beside the running version, which one the launcher starts is its own rule: both are named.
        Directory.CreateDirectory(Path.Combine(install, "app-3.10.0-beta"));
        File.WriteAllText(Path.Combine(install, "app-3.10.0-beta", "MyApp.exe"), "MZ\u0090");
        Assert.Contains(
            "name the app itself, MyApp.exe in one of the version folders beside it (app-3.10.0-beta, app-3.7.1)",
            Problem("MyApp.exe")
        );
    }
}
