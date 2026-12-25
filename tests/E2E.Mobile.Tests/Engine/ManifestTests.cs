// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.State;

namespace E2E.Mobile.Tests.Engine;

public sealed class ManifestTests : StateTestBase
{
    [Fact]
    public async Task Keeps_the_engine_static_and_declares_every_operation_on_the_handle_it_opens()
    {
        var h = Harness.Create(options => options with { Platform = MobilePlatform.Android });
        var engine = h.Engine.Definition;
        Assert.Equal("mobile", engine.Name);
        Assert.NotEqual("unknown", engine.Version);
        Assert.Null(engine.ReplayProfile?.Invoke(new MobileLaunchOptions { Device = "local-udid" }));
        Assert.NotNull(engine.Doctor);
        Assert.NotNull(engine.Prepare);

        var opened = await Boot(MobilePlatform.Android, "com.example.app");
        var handle = opened.Handle;
        // Upstream's sorted keys of the handle. .NET-only beside them: Restart, which core's app restart calls.
        Assert.Equal(
            new[]
            {
                "Actions",
                "Artifacts",
                "Back",
                "CloseApp",
                "Dispose",
                "Extend",
                "Info",
                "Keyboard",
                "Locate",
                "MeasureViewportIntersection",
                "Navigate",
                "Observe",
                "OpenApp",
                "Perform",
                "PerformAt",
                "PointerActions",
                "Reset",
                "Restart",
                "Storage",
            },
            typeof(EngineSessionHandle)
                .GetProperties()
                .Where(property => property.GetValue(handle) is not (null or false))
                .Select(property => property.Name)
                .Order(StringComparer.Ordinal)
        );
        Assert.NotNull(handle.Keyboard);
        Assert.NotNull(handle.Artifacts);
        Assert.NotNull(handle.Actions);
        Assert.NotNull(handle.PointerActions);
        Assert.NotNull(handle.Keyboard.Dismiss);
        Assert.NotNull(handle.Keyboard.Press);
        Assert.NotNull(handle.Keyboard.Type);
        Assert.NotNull(handle.Artifacts.Screenshot);
        Assert.NotNull(handle.Artifacts.StartVideo);
        Assert.NotNull(handle.Artifacts.StopVideo);
        Assert.Equal(["get", "set"], opened.StorageKeys);
        Assert.Equal(
            [
                "tap",
                "doubleTap",
                "multiTap",
                "longPress",
                "fill",
                "clear",
                "press",
                "check",
                "uncheck",
                "focus",
                "hover",
                "dragTo",
                "swipe",
                "scrollTo",
                "scrollIntoView",
            ],
            handle.Actions.Kinds
        );
        Assert.Equal(["tap", "doubleTap", "longPress", "swipeTo"], handle.PointerActions.Kinds);
    }

    [Fact]
    public async Task Declares_storage_on_opened_handles_only_when_a_DeviceProvider_implements_storage_or_a_local_device_supports_it()
    {
        var cleanups = new List<Func<Task>>();
        var releaseFailures = new List<Exception>();
        var cleanup = new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(10) };

        async Task<EngineSessionHandle> Opened(Engine<MobileWorkerData> engine, MobileWorkerData data, string root)
        {
            var (worker, handle) = await StateHarness.LaunchAsync(engine, data, root);
            cleanups.Add(() => worker.Dispose(cleanup));
            cleanups.Add(() => handle.Dispose!(cleanup));
            return handle;
        }

        async Task<EngineSessionHandle> Leased(IDeviceProvider device)
        {
            var h = Harness.Create(options => options with { Provider = device });
            var engine = MobileEngine.BuildEngine(h.Engine.Runtime);
            var prepared = await engine.Prepare!(
                new EnginePrepareOptions
                {
                    RunId = $"run-{device.Name}",
                    TargetName = "cloud",
                    MaxWorkers = 1,
                    ProjectRoot = h.Root,
                    App = new EngineAppDeclaration { BundleId = "com.example.app" },
                    OnNotice = _ => { },
                }
            );
            cleanups.Add(() => prepared.Dispose!(cleanup));
            return await Opened(engine, prepared.Workers![0], h.Root);
        }

        Task<EngineSessionHandle> Local(IStateCommandRunner runner, string deviceKind = "simulator")
        {
            var h = Harness.Create(app: app => app with { BundleId = "com.example.app" });
            h.Engine.Runtime.StateRunner = runner;
            h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
            {
                ["platform"] = "ios",
                ["target"] = "mobile",
                ["device"] = "Test Device",
                ["id"] = "UDID-1",
                ["kind"] = deviceKind,
                ["booted"] = true,
            });
            return Opened(
                MobileEngine.BuildEngine(h.Engine.Runtime),
                StateHarness.WorkerData("ios", MakeTempDir()),
                h.Root
            );
        }

        try
        {
            var stateless = await Leased(new StorageTestProvider("cloud", "lease-1"));
            Assert.Null(stateless.Storage);

            var stateful = await Leased(
                new StorageTestProvider("cloud-stateful", "lease-2", storage: new StorageHooks())
            );
            Assert.NotNull(stateful.Storage!.Get);
            Assert.NotNull(stateful.Storage.Set);

            static IStateCommandRunner IosRunner(IosRunnerOptions? options = null) =>
                StateRunners.CreateIosRunner(new Dictionary<string, FakeSimConfig>(), options).Runner;

            var iosSim = await Local(IosRunner());
            Assert.NotNull(iosSim.Storage!.Get);
            Assert.NotNull(iosSim.Storage.Set);

            var iosPhysical = await Local(IosRunner(), "device");
            Assert.Null(iosPhysical.Storage);

            var iosLinux = await Local(IosRunner(new IosRunnerOptions { HostPlatform = "linux" }));
            Assert.Null(iosLinux.Storage);
        }
        finally
        {
            // Every release runs, so one that throws never skips the next.
            // In order: a handle goes before its worker, and the worker before what prepare bound.
            foreach (var release in Enumerable.Reverse(cleanups))
            {
                if (await Record.ExceptionAsync(release) is { } failure)
                {
                    releaseFailures.Add(failure);
                }
            }
        }

        // Outside the finally, so a failed assertion surfaces as itself.
        Assert.Empty(releaseFailures);
    }

    [Fact]
    public void Create_returns_the_v2_engine_over_the_public_worker_data()
    {
        Engine<MobileWorkerData> engine = MobileEngine.Create(
            new MobileOptions
            {
                Platform = MobilePlatform.Ios,
                App = new MobileAppDeclaration { BundleId = "com.example.app" },
            }
        );
        Assert.Equal("mobile", engine.Name);
        Assert.Equal("ios", engine.Platform);
        Assert.NotEqual("unknown", engine.Version);
        Assert.NotNull(engine.AppIdentity);
        Assert.NotNull(engine.Validate);
        Assert.NotNull(engine.Doctor);
        Assert.NotNull(engine.Prepare);
        Assert.NotNull(engine.Start);
    }

    [Fact]
    public void Refuses_an_iOS_launch_argument_in_an_object_on_an_Android_target_and_passes_a_list_through()
    {
        var info = new EngineValidateOptions();
        var android = Harness.Create(options => options with { Platform = MobilePlatform.Android }).Engine.Definition;
        var ios = Harness.Create().Engine.Definition;
        static EngineAppDeclaration App(params (string Name, LaunchArgumentValue Value)[] values) =>
            new()
            {
                BundleId = "com.example.app",
                LaunchArgumentValues = values.ToDictionary(pair => pair.Name, pair => pair.Value),
            };

        var apple = Assert.Throws<ConfigurationException>(() => android.Validate!(App(("AppleLocale", "fr_FR")), info));
        Assert.Equal("INVALID_CONFIG", apple.Code);
        Assert.Equal(
            "app.launchArguments.AppleLocale is an iOS launch argument, and Android reads none of Apple's; set the device's language before the run, or language and locale on a hosted device provider",
            apple.Message
        );
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(() => android.Validate!(App(("AppleLanguages", new[] { "fr" })), info))
                .Code
        );
        android.Validate!(App(("e2e", true), ("locale", "fr_FR")), info);
        android.Validate!(
            new EngineAppDeclaration { BundleId = "com.example.app", LaunchArguments = ["-AppleLocale", "fr_FR"] },
            info
        );
        ios.Validate!(App(("AppleLocale", "fr_FR"), ("AppleLanguages", new[] { "fr" })), new EngineValidateOptions());
    }

    [Fact]
    public void Identifies_an_app_by_its_bundle_id_else_by_its_build_path_relative_to_the_project()
    {
        var first = Path.GetFullPath("/runner/a/repo");
        var second = Path.GetFullPath("/runner/b/repo");
        static string Identity(string projectRoot, string? appPath, string? bundleId = null) =>
            MobileEngine.AppIdentityOf(
                null,
                new EngineAppDeclaration { AppPath = appPath, BundleId = bundleId },
                projectRoot
            );
        foreach (var appPath in new[] { "./build/../Example.app/", Path.Combine(first, "Example.app") })
        {
            Assert.Equal("Example.app", Identity(first, appPath));
        }

        Assert.Equal("Example.app", Identity(second, Path.Combine(second, "Example.app")));
        Assert.Equal("/build/Example.app", Identity(first, "/build/Example.app/"));
        Assert.Equal("com.example.app", Identity(first, "/build/Example.app", "com.example.app"));
    }

    [Fact]
    public void Requires_a_bundle_id_or_a_build_on_the_target_and_refuses_a_URL_or_a_local_file()
    {
        MobileEngine.Validate(
            new MobileAppDeclaration { BundleId = "com.example.app" },
            null,
            false,
            MobilePlatform.Ios
        );
        MobileEngine.Validate(
            new MobileAppDeclaration { AppPath = "./build/App.app" },
            null,
            false,
            MobilePlatform.Ios
        );
        var missing = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(new MobileAppDeclaration(), null, false, MobilePlatform.Ios)
        );
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("mobile() needs app.bundleId or app.appPath", missing.Message, StringComparison.Ordinal);

        var file = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                new MobileAppDeclaration { BundleId = "com.example.app" },
                "file:///tmp/index.html",
                true,
                MobilePlatform.Ios
            )
        );
        Assert.Contains("names a file on this machine", file.Message, StringComparison.Ordinal);

        var url = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                new MobileAppDeclaration { BundleId = "com.example.app" },
                "http://127.0.0.1:3000",
                false,
                MobilePlatform.Ios
            )
        );
        Assert.Equal("INVALID_CONFIG", url.Code);
        Assert.Matches(
            @"cannot open a website in the device's browser yet.*a simulator shares this machine's loopback",
            url.Message
        );
        var android = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(new MobileAppDeclaration(), "http://127.0.0.1:3000", false, MobilePlatform.Android)
        );
        Assert.Contains(
            "127.0.0.1 on an Android emulator is the emulator itself (this machine is 10.0.2.2)",
            android.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("10.0.2.2", url.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Checks_app_linkBase_an_absolute_URL_or_a_bare_scheme_no_refused_scheme_query_fragment_or_padding_never_echoed()
    {
        foreach (var good in new[] { "shopapp://", "shopapp://shop", "https://shop.example.com/app" })
        {
            MobileEngine.Validate(
                new MobileAppDeclaration { BundleId = "com.example.app", LinkBase = good },
                null,
                false,
                MobilePlatform.Ios
            );
        }

        foreach (
            var bad in new[]
            {
                "",
                " ",
                "not a url",
                "file:///etc/",
                "javascript:x",
                "https://shop.example.com/?",
                "shopapp://#",
                " https://shop.example.com",
            }
        )
        {
            var error = Assert.Throws<ConfigurationException>(() =>
                MobileEngine.Validate(
                    new MobileAppDeclaration { BundleId = "com.example.app", LinkBase = bad },
                    null,
                    false,
                    MobilePlatform.Ios
                )
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains("app.linkBase", error.Message, StringComparison.Ordinal);
        }

        var secret = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                new MobileAppDeclaration
                {
                    BundleId = "com.example.app",
                    LinkBase = "https://shop.example.com/?token=secret-123",
                },
                null,
                false,
                MobilePlatform.Ios
            )
        );
        Assert.DoesNotContain("secret-123", secret.Message, StringComparison.Ordinal);
    }
}
