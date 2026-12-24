// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('electron()')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ElectronTests
{
    private static readonly EngineValidateOptions s_info = new();

    [Fact]
    public void Declares_the_capabilities_of_a_Chromium_window_driven_over_the_DevTools_protocol()
    {
        var engine = ElectronEngine.Create();
        Assert.Equal("electron", engine.Name);
        Assert.Equal("electron", engine.Platform);
        foreach (
            var capability in new[]
            {
                "observation",
                "actions",
                "location",
                "pointer",
                "keyboard",
                "artifacts",
                "electron",
            }
        )
        {
            Assert.Contains(capability, engine.Capabilities);
        }

        Assert.Contains("setInputFiles", engine.Actions!);
        Assert.Contains("setInputFilePayloads", engine.Actions!);
        Assert.Contains("viewport-intersection", engine.Capabilities);
        Assert.NotNull(engine.Artifacts?.StartVideo);
        Assert.NotNull(engine.Artifacts?.StopVideo);
        Assert.NotNull(engine.Session?.Back);
        Assert.NotNull(engine.Session?.Restart);
        Assert.Null(engine.Session?.Open);
        // Its windows are screens a call can name; only the app opens one.
        Assert.Contains("screens", engine.Capabilities);
        Assert.NotNull(engine.Screens?.List);
        Assert.NotNull(engine.Screens?.Activate);
        Assert.NotNull(engine.Screens?.Close);
        Assert.Null(engine.Screens?.Open);
        Assert.NotNull(engine.Members?.Screen);
        Assert.Null(engine.Members?.Context);
        // The windows' console and uncaught errors reach `app.logs`, `app.errors`, and each window screen's.
        Assert.True(engine.Logs);
        Assert.True(engine.Errors);
    }

    [Fact]
    public async Task Rejects_unsupported_launch_options_before_opening_a_handle()
    {
        var root = Directory.CreateTempSubdirectory("e2e-electron-worker-");
        try
        {
            var engine = new ElectronEngineAdapter(new ElectronOptions { ExecutablePath = Environment.ProcessPath });
            var refused = await Assert.ThrowsAsync<TestException>(() =>
                engine.StartAsync(
                    new EngineStartOptions
                    {
                        ProjectRoot = root.FullName,
                        ArtifactsDir = Path.Combine(root.FullName, "artifacts"),
                        Overrides = new WebLaunchOptions { Locale = "fr" },
                    },
                    CancellationToken.None
                )
            );
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
        }
        finally
        {
            root.Delete(true);
        }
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
    public async Task Partial_adds_the_app_members_to_context_flat_its_versions_to_metadata_and_keeps_electron_as_the_deprecated_alias()
    {
        // A session over the running host's binary, as upstream's worker runs over `process.execPath`; the app never launches.
        var root = Directory.CreateTempSubdirectory("e2e-electron-worker-");
        try
        {
            var engine = new ElectronEngineAdapter(new ElectronOptions { ExecutablePath = Environment.ProcessPath });
            await using var session = (ElectronSession)
                await engine.StartAsync(
                    new EngineStartOptions
                    {
                        ProjectRoot = root.FullName,
                        ArtifactsDir = Path.Combine(root.FullName, "artifacts"),
                    },
                    CancellationToken.None
                );
            // The block ends before the directory goes, so the session is disposed first.
            {
                // What the harness builds around the session: a screen over its own calls, the context's members, and the context the engine's factory makes.
                var windowEngine = new LocatorEngine(
                    new LocatorEngineOptions
                    {
                        Observe = session.ObserveAsync,
                        Locate = async (expression, timeout, token) =>
                            (await session.LocateAsync(expression, timeout, token)).ToArray(),
                        Perform = (node, action, _, token) => session.PerformAsync(node, action, token),
                        Cancellation = () => CancellationToken.None,
                        ActionTimeout = TimeSpan.FromSeconds(5),
                        AssertionTimeout = TimeSpan.FromSeconds(5),
                    }
                );
                var screen = new WindowScreen(windowEngine, () => { }, null, windowEngine.Swipe);
                var fixture = new EngineFixtureContext(screen);
                var init = new ContextInit(
                    "default",
                    "electron",
                    null!,
                    screen,
                    () => null!,
                    new EngineMembers(
                        "the context",
                        new Func<EngineFixtureContext, object>(c => ((IEngine)engine).ContextMembers!(session, c)),
                        () => fixture
                    ),
                    windowEngine
                );
                var context = Assert.IsType<ElectronContext>(((IEngine)engine).ContextFactory!(init));

                // The deprecated alias keeps the window members and the locator; the context leaves them out. The port has no alias (COMPATIBILITY.md), so the
                // internal Electron stands for it and the test stays Partial.
                var names = typeof(ElectronContext)
                    .GetMembers(
                        System.Reflection.BindingFlags.Public
                            | System.Reflection.BindingFlags.Instance
                            | System.Reflection.BindingFlags.DeclaredOnly
                    )
                    .Select(m => m.Name)
                    .ToHashSet(StringComparer.Ordinal);
                Assert.DoesNotContain("LaunchAsync", names);
                foreach (var deprecated in new[] { "Windows", "Locator" })
                {
                    Assert.DoesNotContain(deprecated, names);
                    Assert.Contains(deprecated, typeof(Electron).GetMembers().Select(m => m.Name));
                }

                // Before the app first launched, only an installed binary's version is known, and the Chromium version is not.
                var metadata = context.Metadata;
                Assert.Null(metadata.Chromium);
                Assert.Equal(
                    ["Chromium", "Version"],
                    typeof(ElectronMetadata).GetProperties().Select(p => p.Name).Order()
                );
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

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
