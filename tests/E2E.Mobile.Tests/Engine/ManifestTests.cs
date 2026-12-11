// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.Engine;

public sealed class ManifestTests
{
    [Fact]
    public void Declares_observation_actions_location_keyboard_scroll_history_screenshot_and_video()
    {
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
                | EngineCapabilities.ViewportIntersection,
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
            ],
            DeviceActions.NodeActionKinds
        );
        Assert.Equal("ios", engine.Platform);
        Assert.Equal(
            "android",
            Harness.Create(options => options with { Platform = MobilePlatform.Android }).Engine.Platform
        );
        Assert.True(((IEngine)engine).LaunchArgumentValues);
        Assert.NotEqual("unknown", engine.Version);
    }

    [Fact]
    public void Refuses_an_iOS_launch_argument_in_an_object_on_an_Android_target_and_passes_a_list_through()
    {
        var info = new EngineAppCheckInfo { TargetName = "pixel" };
        var android = (IEngine)Harness.Create(options => options with { Platform = MobilePlatform.Android }).Engine;
        var ios = (IEngine)Harness.Create().Engine;
        static EngineAppDeclaration App(params (string Name, LaunchArgumentValue Value)[] values) =>
            new()
            {
                BundleId = "com.example.app",
                LaunchArgumentValues = values.ToDictionary(pair => pair.Name, pair => pair.Value),
            };

        var apple = Assert.Throws<ConfigurationException>(() =>
            android.ValidateApp(App(("AppleLocale", "fr_FR")), info)
        );
        Assert.Equal("INVALID_CONFIG", apple.Code);
        Assert.Equal(
            "target \"pixel\" app.launchArguments.AppleLocale is an iOS launch argument, and Android reads none of Apple's; set the device's language before the run, or language and locale on a hosted device provider",
            apple.Message
        );
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(() =>
                    android.ValidateApp(App(("AppleLanguages", new[] { "fr" })), info)
                )
                .Code
        );
        android.ValidateApp(App(("e2e", true), ("locale", "fr_FR")), info);
        android.ValidateApp(
            new EngineAppDeclaration { BundleId = "com.example.app", LaunchArguments = ["-AppleLocale", "fr_FR"] },
            info
        );
        ios.ValidateApp(
            App(("AppleLocale", "fr_FR"), ("AppleLanguages", new[] { "fr" })),
            new EngineAppCheckInfo { TargetName = "ios" }
        );
    }

    [Fact]
    public void Requires_a_bundle_id_or_a_build_on_the_target_and_refuses_a_URL_for_now()
    {
        const string target = "ios";
        MobileEngineAdapter.ValidateApp(
            new MobileApp { BundleId = "com.example.app" },
            null,
            target,
            MobilePlatform.Ios
        );
        MobileEngineAdapter.ValidateApp(
            new MobileApp { AppPath = "./build/App.app" },
            null,
            target,
            MobilePlatform.Ios
        );
        var missing = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.ValidateApp(new MobileApp(), null, target, MobilePlatform.Ios)
        );
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("target \"ios\" needs app.bundleId or app.appPath", missing.Message, StringComparison.Ordinal);

        var url = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.ValidateApp(
                new MobileApp { BundleId = "com.example.app" },
                "http://127.0.0.1:3000",
                target,
                MobilePlatform.Ios
            )
        );
        Assert.Equal("INVALID_CONFIG", url.Code);
        Assert.Matches(
            @"cannot open a website in the device's browser yet.*a simulator shares this machine's loopback",
            url.Message
        );
        var android = Assert.Throws<ConfigurationException>(() =>
            MobileEngineAdapter.ValidateApp(new MobileApp(), "http://127.0.0.1:3000", target, MobilePlatform.Android)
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
        static void Validate(string? linkBase) =>
            MobileEngineAdapter.ValidateApp(
                new EngineAppDeclaration { BundleId = "com.example.app", LinkBase = linkBase },
                new EngineAppCheckInfo { TargetName = "ios" },
                MobilePlatform.Ios
            );

        foreach (var good in new[] { "shopapp://", "shopapp://shop", "https://shop.example.com/app" })
        {
            Validate(good);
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
            var error = Assert.Throws<ConfigurationException>(() => Validate(bad));
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains("app.linkBase", error.Message, StringComparison.Ordinal);
        }

        var secret = Assert.Throws<ConfigurationException>(() =>
            Validate("https://shop.example.com/?token=secret-123")
        );
        Assert.DoesNotContain("secret-123", secret.Message, StringComparison.Ordinal);
    }
}
