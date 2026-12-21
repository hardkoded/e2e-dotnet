// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

public sealed class ManifestTests : StateTestBase
{
    [Fact]
    public async Task Declares_observation_actions_location_keyboard_scroll_history_screenshot_and_video()
    {
        // The handle declares storage, `get` and `set`, on the device it opens.
        var opened = await Boot(MobilePlatform.Android, "com.example.app");
        Assert.Equal(["get", "set"], opened.StorageKeys);
        var engine = Harness.Create().Engine;
        Assert.Equal(
            EngineCapabilities.Observation
                | EngineCapabilities.Actions
                | EngineCapabilities.Location
                | EngineCapabilities.Keyboard
                | EngineCapabilities.Scroll
                | EngineCapabilities.History
                | EngineCapabilities.Screenshot
                | EngineCapabilities.Video
                | EngineCapabilities.PinnedApp // .NET-only: upstream's launchesPinnedApp, which the port holds as a capability
                | EngineCapabilities.OpenLink // .NET-only: upstream's session.openLink hook, which the port holds as a capability
                | EngineCapabilities.ViewportIntersection
                | EngineCapabilities.CloseApp, // .NET-only: upstream's engine.closeApp hook, which the port holds as a capability
            engine.Capabilities
        );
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
            DeviceActions.NodeActionKinds
        );
        Assert.Equal("ios", engine.Platform);
        Assert.Equal(
            "android",
            Harness.Create(options => options with { Platform = MobilePlatform.Android }).Engine.Platform
        );
        Assert.NotEqual("unknown", engine.Version);
    }

    [Fact]
    public async Task Partial_Declares_storage_on_opened_handles_only_when_a_DeviceProvider_implements_storage_or_a_local_device_supports_it()
    {
        async Task<StateHarness> Leased(IDeviceProvider device, string name)
        {
            var h = StateHarness.Create(options => options with { Provider = device }, target: "cloud", runId: name);
            var prepared = await h.H.Engine.PrepareAsync(
                h.H.PrepareInfo(slots: 1, targetName: "cloud") with
                {
                    RunId = name,
                },
                CancellationToken.None
            );
            await h.StartAsync(prepared, receiptDir: MakeTempDir());
            await h.OpenAsync();
            return h;
        }

        var stateless = await Leased(new StorageTestProvider("cloud", "lease-1"), "run-stateless");
        Assert.False(stateless.DeclaresStorage);

        var stateful = await Leased(
            new StorageTestProvider("cloud-stateful", "lease-2", storage: new StorageHooks()),
            "run-stateful"
        );
        Assert.Equal(["get", "set"], stateful.StorageKeys);

        var runner = StateRunners.CreateIosRunner(new Dictionary<string, FakeSimConfig>()).Runner;
        var iosSim = await Boot(MobilePlatform.Ios, "com.example.app", runner: runner);
        Assert.Equal(["get", "set"], iosSim.StorageKeys);

        var iosPhysical = await Boot(MobilePlatform.Ios, "com.example.app", deviceKind: "device", runner: runner);
        Assert.False(iosPhysical.DeclaresStorage);

        var iosLinux = await Boot(
            MobilePlatform.Ios,
            "com.example.app",
            runner: StateRunners
                .CreateIosRunner(
                    new Dictionary<string, FakeSimConfig>(),
                    new IosRunnerOptions { HostPlatform = "linux" }
                )
                .Runner
        );
        Assert.False(iosLinux.DeclaresStorage);
    }

    [Fact]
    public void Refuses_an_iOS_launch_argument_in_an_object_on_an_Android_target_and_passes_a_list_through()
    {
        var info = new EngineValidateOptions();
        var android = (IEngine)Harness.Create(options => options with { Platform = MobilePlatform.Android }).Engine;
        var ios = (IEngine)Harness.Create().Engine;
        static EngineAppDeclaration App(params (string Name, LaunchArgumentValue Value)[] values) =>
            new()
            {
                BundleId = "com.example.app",
                LaunchArgumentValues = values.ToDictionary(pair => pair.Name, pair => pair.Value),
            };

        var apple = Assert.Throws<ConfigurationException>(() => android.Validate(App(("AppleLocale", "fr_FR")), info));
        Assert.Equal("INVALID_CONFIG", apple.Code);
        Assert.Equal(
            "app.launchArguments.AppleLocale is an iOS launch argument, and Android reads none of Apple's; set the device's language before the run, or language and locale on a hosted device provider",
            apple.Message
        );
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(() => android.Validate(App(("AppleLanguages", new[] { "fr" })), info))
                .Code
        );
        android.Validate(App(("e2e", true), ("locale", "fr_FR")), info);
        android.Validate(
            new EngineAppDeclaration { BundleId = "com.example.app", LaunchArguments = ["-AppleLocale", "fr_FR"] },
            info
        );
        ios.Validate(App(("AppleLocale", "fr_FR"), ("AppleLanguages", new[] { "fr" })), new EngineValidateOptions());
    }

    [Fact]
    public void Requires_a_bundle_id_or_a_build_on_the_target_returns_its_identity_and_refuses_a_URL_or_a_local_file()
    {
        var bundle = MobileEngineAdapter.Validate(
            new MobileAppDeclaration { BundleId = "com.example.app" },
            null,
            false,
            MobilePlatform.Ios
        );
        Assert.Equal("com.example.app", bundle?.AppIdentity);
        var build = MobileEngineAdapter.Validate(
            new MobileAppDeclaration { AppPath = "./build/App.app" },
            null,
            false,
            MobilePlatform.Ios
        );
        Assert.Equal("build/App.app", build?.AppIdentity);
        // `/`-separated on every OS, so the cache key and saved sessions travel between machines.
        var nested = MobileEngineAdapter.Validate(
            new MobileAppDeclaration
            {
                AppPath =
                    $"build{Path.DirectorySeparatorChar}ios{Path.DirectorySeparatorChar}..{Path.DirectorySeparatorChar}App.app",
            },
            null,
            false,
            MobilePlatform.Ios
        );
        Assert.Equal("build/App.app", nested?.AppIdentity);
        var both = MobileEngineAdapter.Validate(
            new MobileAppDeclaration { BundleId = "com.example.app", AppPath = "./build/App.app" },
            null,
            false,
            MobilePlatform.Ios
        );
        Assert.Equal("com.example.app", both?.AppIdentity);
        var missing = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.Validate(new MobileAppDeclaration(), null, false, MobilePlatform.Ios)
        );
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("mobile() needs app.bundleId or app.appPath", missing.Message, StringComparison.Ordinal);

        var file = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.Validate(
                new MobileAppDeclaration { BundleId = "com.example.app" },
                "file:///tmp/index.html",
                true,
                MobilePlatform.Ios
            )
        );
        Assert.Contains("names a file on this machine", file.Message, StringComparison.Ordinal);

        var url = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.Validate(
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
            MobileEngineAdapter.Validate(
                new MobileAppDeclaration(),
                "http://127.0.0.1:3000",
                false,
                MobilePlatform.Android
            )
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
            var result = MobileEngineAdapter.Validate(
                new MobileAppDeclaration { BundleId = "com.example.app", LinkBase = good },
                null,
                false,
                MobilePlatform.Ios
            );
            Assert.Equal("com.example.app", result?.AppIdentity);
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
                MobileEngineAdapter.Validate(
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
            MobileEngineAdapter.Validate(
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
