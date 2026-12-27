// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('electron()')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ElectronTests
{
    private static readonly EngineValidateOptions s_info = new();

    /// <summary>A worker over the running host's binary, as upstream's <c>startWorker</c> runs over <c>process.execPath</c>; the app never launches.</summary>
    private sealed class Started : IAsyncDisposable
    {
        private readonly DirectoryInfo _root;

        private Started(EngineWorker worker, DirectoryInfo root)
        {
            Worker = worker;
            _root = root;
        }

        public EngineWorker Worker { get; }

        public static async Task<Started> StartAsync()
        {
            var root = Directory.CreateTempSubdirectory("e2e-electron-worker-");
            try
            {
                var worker = await ElectronEngine
                    .Create(new ElectronOptions { ExecutablePath = Environment.ProcessPath })
                    .Start!(new EngineStartOptions<object> { ProjectRoot = root.FullName, OnNotice = _ => { } });
                return new Started(worker, root);
            }
            catch
            {
                root.Delete(true);
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Worker.Dispose(new EngineDisposeOptions());
            }
            finally
            {
                _root.Delete(true);
            }
        }
    }

    private static EngineExtension Extension(EngineSessionHandle handle) =>
        handle.Extend!(new TestSteps(TimeSpan.FromSeconds(5)), TestSteps.Screen());

    /// <summary>The user-data directory a handle's app runs on, read through what it adds to <c>app</c>.</summary>
    private static string DataDirectory(EngineSessionHandle handle) =>
        ((ElectronApp)Extension(handle).App!).UserDataDir;

    [Fact]
    public async Task Opens_a_plain_handle_with_the_operations_of_a_Chromium_window_driven_over_the_DevTools_protocol()
    {
        await using var started = await Started.StartAsync();
        var handle = await started.Worker.Open(new EngineOpenOptions());
        Assert.NotNull(handle.Observe);
        Assert.NotNull(handle.Locate);
        Assert.NotNull(handle.Perform);
        Assert.NotNull(handle.PerformAt);
        Assert.NotNull(handle.MeasureViewportIntersection);
        Assert.NotNull(handle.Info);
        Assert.NotNull(handle.Back);
        Assert.NotNull(handle.Restart);
        Assert.NotNull(handle.Reset);
        Assert.NotNull(handle.Flush);
        Assert.NotNull(handle.Extend);
        // No `Navigate`: the app loads its own pages, so the runner serves app.open() with restart. No `Resize` or `Storage` either.
        Assert.Null(handle.Navigate);
        Assert.Null(handle.Resize);
        Assert.Null(handle.Storage);
        Assert.Contains("setInputFiles", handle.Actions!.Kinds);
        Assert.Contains("setInputFilePayloads", handle.Actions!.Kinds);
        Assert.True(handle.Actions.Modifiers);
        Assert.Contains("swipeTo", handle.PointerActions!.Kinds);
        Assert.NotNull(handle.Artifacts?.StartVideo);
        Assert.NotNull(handle.Artifacts?.StopVideo);
        // Its windows are screens a call can name; only the app opens one.
        Assert.NotNull(handle.Screens?.List);
        Assert.NotNull(handle.Screens?.Focus);
        Assert.NotNull(handle.Screens?.Close);
        Assert.Null(handle.Screens?.Open);
        Assert.NotNull(handle.Keyboard?.Type);
        Assert.NotNull(handle.Keyboard?.Press);
        // The windows' console and uncaught errors reach `app.logs`, `app.errors`, and each window screen's.
        Assert.True(handle.Logs);
        Assert.True(handle.Errors);
        Assert.Empty(
            await handle.Info!(new EngineCall(CancellationToken.None, TimeSpan.FromSeconds(1), OperationOrigin.Test))
        );
    }

    [Fact]
    public async Task Checks_the_executable_without_reserving_resources_or_limiting_concurrency()
    {
        var engine = ElectronEngine.Create(new ElectronOptions { ExecutablePath = Environment.ProcessPath });
        var prepared = await engine.Prepare!(
            new EnginePrepareOptions
            {
                RunId = "run",
                TargetName = "electron",
                ProjectRoot = Directory.GetCurrentDirectory(),
                Headed = false,
                MaxWorkers = 4,
                Signal = CancellationToken.None,
                OnNotice = _ => { },
            }
        );
        Assert.Null(prepared.Workers);
        Assert.Null(prepared.Dispose);
        Assert.Null(prepared.ReservedResources);
        Assert.Null(prepared.Limit);
    }

    [Fact]
    public async Task Partial_Rejects_unsupported_launch_options_before_opening_a_handle()
    {
        await using var started = await Started.StartAsync();
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            started.Worker.Open(new EngineOpenOptions { Overrides = new WebLaunchOptions { Locale = "fr" } })
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
    }

    [Fact]
    public async Task Opens_handles_that_each_launch_an_app_of_their_own_on_a_user_data_directory_of_their_own()
    {
        await using var started = await Started.StartAsync();
        var first = await started.Worker.Open(new EngineOpenOptions());
        var second = await started.Worker.Open(new EngineOpenOptions());
        var (one, two) = (DataDirectory(first), DataDirectory(second));
        Assert.NotEqual(one, two);
        Assert.True(Directory.Exists(one) && Directory.Exists(two));
        await first.Dispose!(new EngineDisposeOptions());
        Assert.False(Directory.Exists(one));
        Assert.True(Directory.Exists(two));
        // The worker closes what it opened and the test did not.
        await started.Worker.Dispose(new EngineDisposeOptions());
        Assert.False(Directory.Exists(two));
    }

    [Fact]
    public async Task Refuses_an_open_once_its_dispose_began_so_no_app_outlives_the_worker()
    {
        await using var started = await Started.StartAsync();
        var first = await started.Worker.Open(new EngineOpenOptions());
        var directory = DataDirectory(first);
        var disposing = started.Worker.Dispose(new EngineDisposeOptions());
        var refused = await Assert.ThrowsAsync<EngineException>(() => started.Worker.Open(new EngineOpenOptions()));
        Assert.Equal("INVALID_STATE", refused.Code);
        await disposing;
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void Includes_touchscreen_in_ReplayProfile_only_when_enabled()
    {
        Assert.Null(ElectronEngine.Create().ReplayProfile!(null));
        var profile = ElectronEngine.Create(new ElectronOptions { Touchscreen = true }).ReplayProfile!(null);
        Assert.NotNull(profile);
        Assert.Equal("""{"touchscreen":true}""", profile.ToJsonString());
    }

    [Fact]
    public void Needs_app_appPath_unless_a_packaged_app_names_its_own()
    {
        var needs = Assert.Throws<ConfigurationException>(() =>
            ElectronEngine.Create().Validate!(new EngineAppDeclaration(), s_info)
        );
        Assert.Contains("needs app.appPath", needs.Message, StringComparison.Ordinal);
        ElectronEngine.Create().Validate!(new EngineAppDeclaration { AppPath = "./app/" }, s_info);
        ElectronEngine
            .Create(new ElectronOptions { ExecutablePath = "dist/My App" })
            .Validate!(new EngineAppDeclaration(), s_info);
    }

    [Fact]
    public void Refuses_app_fields_an_Electron_app_has_no_use_for()
    {
        void Refused(EngineAppDeclaration app, string message) =>
            Assert.Contains(
                message,
                Assert.Throws<ConfigurationException>(() => ElectronEngine.Create().Validate!(app, s_info)).Message,
                StringComparison.Ordinal
            );

        Refused(new EngineAppDeclaration { AppPath = ".", Url = "http://localhost:3000" }, "loads its own pages");
        Refused(
            new EngineAppDeclaration { AppPath = ".", BasicAuth = new EngineBasicAuth("user", "synthetic") },
            "app.basicAuth"
        );
        Refused(new EngineAppDeclaration { BundleId = "com.example.app" }, "app.bundleId");
        Refused(
            new EngineAppDeclaration
            {
                AppPath = ".",
                Permissions = new Dictionary<string, AppPermissionState> { ["camera"] = AppPermissionState.Grant },
            },
            "app.permissions"
        );
        Refused(
            new EngineAppDeclaration { AppPath = ".", LaunchArguments = ["--user-data-dir=/tmp/shared"] },
            "--user-data-dir"
        );
    }

    [Fact]
    public async Task Adds_the_app_members_to_app_dialogs_and_downloads_to_context_its_versions_to_metadata_without_fixture_aliases()
    {
        await using var started = await Started.StartAsync();
        var handle = await started.Worker.Open(new EngineOpenOptions());
        var extension = Extension(handle);
        // The members sit on one object each, which `Members<T>()` reads: a C# object takes no members at run time (COMPATIBILITY.md).
        Assert.IsType<ElectronApp>(extension.App);
        Assert.IsType<ElectronContextMembers>(extension.Context);
        Assert.Equal(["EvaluateAsync", "Menu", "UserDataDir"], PublicMembers(typeof(ElectronApp)));
        Assert.Equal(["OnDialogAsync", "WaitForDownloadAsync"], PublicMembers(typeof(ElectronContextMembers)));
        Assert.NotNull(handle.OpenApp);
        // Before the app first launched, only an installed binary's version is known, and the Chromium version is not.
        var metadata = Assert.IsType<ElectronMetadata>(extension.Metadata);
        Assert.Null(metadata.Chromium);
        Assert.Equal(["Chromium", "Version"], PublicMembers(typeof(ElectronMetadata)));
    }

    private static string[] PublicMembers(Type type) =>
        [
            .. type.GetMembers(
                    System.Reflection.BindingFlags.Public
                        | System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.DeclaredOnly
                )
                .Where(member => member is not System.Reflection.MethodInfo { IsSpecialName: true })
                .Select(member => member.Name)
                .Order(StringComparer.Ordinal),
        ];

    // Partial: the port has no runtime that opens handles, so there is no `released` callback to check.
    [FactSkipOnWindowsOrRoot]
    [UnsupportedOSPlatform("windows")]
    public async Task Partial_Still_removes_its_scratch_directory_when_its_data_directory_cannot_be_removed()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        await surface.StartAttemptAsync(
            new EngineAttemptContext
            {
                AttemptId = "a1",
                ArtifactsDir = Path.GetTempPath(),
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        var scratch = surface.Scratch();
        // Stands in for a file a Chromium helper still holds open past the retries.
        var stuck = Path.Combine(surface.DataDirectory(), "Default");
        Directory.CreateDirectory(stuck);
        File.WriteAllText(Path.Combine(stuck, "Cookies"), "");
        File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() =>
                surface.DisposeAsync(new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5) })
            );
            Assert.False(Directory.Exists(scratch));
        }
        finally
        {
            File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(Path.GetDirectoryName(stuck)!, true);
        }
    }

    [Fact]
    public void Identifies_an_app_by_its_path_else_its_executable_relative_to_the_project()
    {
        var first = Path.GetFullPath("/runner/a/repo");
        var second = Path.GetFullPath("/runner/b/repo");
        const string Executable = ".\\dist\\App";
        foreach (
            var (appPath, executablePath, projectRoot, identity) in new (string?, string?, string, string)[]
            {
                ("./build/../main.js", Executable, first, "main.js"),
                (Path.Combine(first, "main.js"), null, first, "main.js"),
                (Path.Combine(second, "main.js"), null, second, "main.js"),
                (null, Executable, first, "dist/App"),
                (null, Path.Combine(second, "dist", "App"), second, "dist/App"),
                (null, "/opt/App", first, "/opt/App"),
            }
        )
        {
            var engine = ElectronEngine.Create(new ElectronOptions { ExecutablePath = executablePath });
            Assert.Equal(identity, engine.AppIdentity(new EngineAppDeclaration { AppPath = appPath }, projectRoot));
        }
    }

    [Fact]
    public void Identifies_an_app_the_same_when_either_path_reaches_the_project_through_a_symlink()
    {
        // Upstream links with a junction, which .NET cannot make; a symlink needs rights a Windows runner may not have.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Directory.CreateTempSubdirectory("e2e-electron-identity-").FullName;
        try
        {
            var project = Path.Combine(root, "project");
            var linked = Path.Combine(root, "linked");
            var outside = Path.Combine(root, "outside.js");
            Directory.CreateDirectory(project);
            File.WriteAllText(outside, "");
            Directory.CreateSymbolicLink(linked, project);
            string Identity(string appPath, string projectRoot) =>
                ElectronEngine.Create().AppIdentity(new EngineAppDeclaration { AppPath = appPath }, projectRoot);

            Assert.Equal("build/main.js", Identity(Path.Combine(project, "build", "main.js"), linked));
            Assert.Equal("build/main.js", Identity(Path.Combine(linked, "build", "main.js"), project));
            Assert.Equal("../outside.js", Identity("../outside.js", linked));
            File.CreateSymbolicLink(Path.Combine(project, "main.js"), outside);
            Assert.Equal("main.js", Identity(Path.Combine(project, "main.js"), project));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
