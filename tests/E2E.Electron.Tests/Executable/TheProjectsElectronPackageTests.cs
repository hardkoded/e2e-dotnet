// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Executable;

/// <summary>Ported from <c>describe('the project\'s electron package')</c> in upstream's <c>packages/electron/tests/unit/executable.test.ts</c>.</summary>
public sealed class TheProjectsElectronPackageTests : IDisposable
{
    private readonly ExecutableRoot _scratch = new();

    private string Root => _scratch.Root;

    public void Dispose() => _scratch.Dispose();

    [Fact]
    public void Starts_the_binary_ELECTRON_OVERRIDE_DIST_PATH_names_as_Electrons_own_index_js_does()
    {
        // What the developer running the tests has set, which no test may change.
        var ambientOverride = Environment.GetEnvironmentVariable("ELECTRON_OVERRIDE_DIST_PATH");
        var project = Path.Combine(Root, "project");
        var electron = Path.Combine(project, "node_modules", "electron");
        var @override = Path.Combine(Root, "custom-dist");
        Directory.CreateDirectory(electron);
        Directory.CreateDirectory(@override);
        File.WriteAllText(Path.Combine(project, "package.json"), "{}");
        File.WriteAllText(
            Path.Combine(electron, "package.json"),
            "{\"name\":\"electron\",\"version\":\"45.5.0\",\"main\":\"index.js\"}"
        );
        File.WriteAllText(Path.Combine(electron, "index.js"), "");
        File.WriteAllText(Path.Combine(@override, "electron"), "");
        // The ambient variable is not read: the lookup takes the environment it is given. Upstream's test cleared nothing either.
        Assert.Equal("warn", ElectronExecutable.DescribeExecutable(project, null, ExecutableRoot.Env()).Status);
        // The run's environment, which a host may hand a worker other than this process's own.
        var env = ExecutableRoot.Env(("ELECTRON_OVERRIDE_DIST_PATH", @override));
        Assert.Equal(Path.Combine(@override, "electron"), ElectronExecutable.ResolveExecutable(project, null, env));
        Assert.Equal("pass", ElectronExecutable.DescribeExecutable(project, null, env).Status);
        // Read from the environment it is given, never this process's, whatever this process has.
        Assert.Equal(ambientOverride, Environment.GetEnvironmentVariable("ELECTRON_OVERRIDE_DIST_PATH"));
    }

    /// <summary>A project whose <c>electron</c> package has no <c>path.txt</c>, and an override directory that holds <paramref name="files"/>.</summary>
    private (string Project, string Override) OverriddenProject(string name, params string[] files)
    {
        var project = Path.Combine(Root, name, "project");
        var electron = Path.Combine(project, "node_modules", "electron");
        var @override = Path.Combine(Root, name, "custom-dist");
        Directory.CreateDirectory(electron);
        File.WriteAllText(Path.Combine(project, "package.json"), "{}");
        File.WriteAllText(
            Path.Combine(electron, "package.json"),
            "{\"name\":\"electron\",\"version\":\"45.5.0\",\"main\":\"index.js\"}"
        );
        foreach (var file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(@override, file))!);
            File.WriteAllText(Path.Combine(@override, file), "");
        }

        return (project, @override);
    }

    [Theory]
    [InlineData("win32", "electron.exe")]
    [InlineData("darwin", "Electron.app/Contents/MacOS/Electron")]
    public void Finds_the_binary_ELECTRON_OVERRIDE_DIST_PATH_holds_under_its_platform_name_when_the_package_has_no_path_txt_as_while_a_download_runs(
        string platform,
        string name
    )
    {
        name = name.Replace('/', Path.DirectorySeparatorChar);
        var (project, @override) = OverriddenProject($"override-{platform}", name);
        var env = ExecutableRoot.Env(("ELECTRON_OVERRIDE_DIST_PATH", @override));
        Assert.Equal("pass", ElectronExecutable.DescribeExecutable(project, null, env, platform).Status);
        Assert.Equal(Path.Combine(@override, name), ElectronExecutable.ResolveExecutable(project, null, env, platform));
    }

    [Fact]
    public void As_a_guard_for_the_name_Electrons_index_js_looks_for_takes_electron_first_when_the_package_has_no_path_txt()
    {
        var (project, @override) = OverriddenProject("override-both", "electron", "electron.exe");
        Assert.Equal(
            Path.Combine(@override, "electron"),
            ElectronExecutable.ResolveExecutable(
                project,
                null,
                ExecutableRoot.Env(("ELECTRON_OVERRIDE_DIST_PATH", @override)),
                "win32"
            )
        );
    }

    [Fact]
    public async Task Names_the_variable_and_downloads_nothing_when_ELECTRON_OVERRIDE_DIST_PATH_points_where_no_binary_is()
    {
        // Upstream's test reuses the project its first test made; a project of its own here, since xunit runs each test alone.
        var (project, _) = OverriddenProject("nowhere");
        var env = ExecutableRoot.Env(("ELECTRON_OVERRIDE_DIST_PATH", Path.Combine(Root, "nowhere")));
        Assert.Matches(
            "ELECTRON_OVERRIDE_DIST_PATH",
            Assert
                .Throws<ConfigurationException>(() => ElectronExecutable.ResolveExecutable(project, null, env))
                .Message
        );
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            ElectronExecutable.EnsureElectronBinaryAsync(project, null, env, _ => { }, CancellationToken.None)
        );
        Assert.Contains("ELECTRON_OVERRIDE_DIST_PATH", failure.Message);
        var description = ElectronExecutable.DescribeExecutable(project, null, env);
        Assert.Equal("fail", description.Status);
        Assert.Contains("ELECTRON_OVERRIDE_DIST_PATH", description.Message);
    }
}
