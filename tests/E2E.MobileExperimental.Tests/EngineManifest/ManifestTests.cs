// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EngineManifest;

/// <summary>
/// Upstream's <c>describe('manifest')</c> of <c>packages/mobile-experimental/tests/unit/engine-manifest.test.ts</c>.
/// </summary>
public sealed class ManifestTests : HarnessTestBase
{
    private static Engine<MobileResource> Mobile(MobileAppOptions app, Platform platform = Platform.Ios) =>
        MobileEngine.Create(new MobileOptions { Platform = platform, App = app });

    [Fact]
    public void Identifies_an_app_by_its_bundle_id_else_by_its_build_path_relative_to_the_project()
    {
        var first = Path.GetFullPath("/runner-a/repo");
        var second = Path.GetFullPath("/runner-b/checkout");
        string Identity(MobileAppOptions app, string projectRoot) =>
            Mobile(app).AppIdentity(new EngineAppDeclaration(), projectRoot);

        foreach (var appPath in new[] { "./build/../Example.app/", Path.Combine(first, "Example.app") })
        {
            Assert.Equal("Example.app", Identity(new MobileAppOptions { AppPath = appPath }, first));
        }

        Assert.Equal(
            "Example.app",
            Identity(new MobileAppOptions { AppPath = Path.Combine(second, "Example.app") }, second)
        );
        Assert.Equal("/build/Example.app", Identity(new MobileAppOptions { AppPath = "/build/Example.app/" }, first));
        Assert.Equal(
            "com.example.app",
            Identity(new MobileAppOptions { AppPath = "/build/Example.app", BundleId = "com.example.app" }, first)
        );
    }

    [Fact]
    public async Task Keeps_the_engine_static_and_declares_every_operation_on_the_handle_it_opens()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        Assert.Equal("mobile", h.Engine.Name);
        Assert.NotEqual("unknown", h.Engine.Version);
        Assert.Null(h.Engine.ReplayProfile!(new { Device = "local-udid" }));
        Assert.NotNull(h.Engine.Doctor);
        Assert.NotNull(h.Engine.Prepare);
        await h.StartAsync();
        var handle = await h.OpenAsync();
        Assert.NotNull(handle.Actions);
        Assert.NotNull(handle.Artifacts);
        Assert.NotNull(handle.Back);
        Assert.NotNull(handle.CloseApp);
        Assert.NotNull(handle.Dispose);
        Assert.NotNull(handle.Extend);
        Assert.NotNull(handle.Info);
        Assert.NotNull(handle.Keyboard);
        Assert.NotNull(handle.Locate);
        Assert.NotNull(handle.MeasureViewportIntersection);
        Assert.NotNull(handle.Navigate);
        Assert.NotNull(handle.Observe);
        Assert.NotNull(handle.OpenApp);
        Assert.NotNull(handle.Perform);
        Assert.NotNull(handle.PerformAt);
        Assert.NotNull(handle.PointerActions);
        Assert.NotNull(handle.Reset);
        Assert.NotNull(handle.Storage);
        Assert.NotNull(handle.Keyboard!.Dismiss);
        Assert.NotNull(handle.Keyboard.Press);
        Assert.NotNull(handle.Keyboard.Type);
        Assert.NotNull(handle.Artifacts!.Screenshot);
        Assert.NotNull(handle.Artifacts.StartVideo);
        Assert.NotNull(handle.Artifacts.StopVideo);
        Assert.NotNull(handle.Storage!.Get);
        Assert.NotNull(handle.Storage.Set);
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
            handle.Actions!.Kinds
        );
        Assert.Equal(["tap", "doubleTap", "longPress", "swipeTo"], handle.PointerActions!.Kinds);
    }

    [Fact]
    public void Rejects_a_platform_it_does_not_know()
    {
        var error = Assert.Throws<ConfigurationException>(() => MobileEngine.Create(null!));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("mobile() needs platform: 'ios' or 'android'", error.Message, StringComparison.Ordinal);

        var unknown = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Create(
                new MobileOptions
                {
                    Platform = (Platform)99,
                    App = new MobileAppOptions { BundleId = "com.example.app" },
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", unknown.Code);
        Assert.Contains("mobile() needs platform: 'ios' or 'android'", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Requires_a_bundle_id_or_a_build_and_refuses_a_URL_or_a_local_file()
    {
        Assert.Equal("ios", Mobile(new MobileAppOptions { BundleId = "com.example.app" }).Platform);
        Assert.Equal("ios", Mobile(new MobileAppOptions { AppPath = "./build/App.app" }).Platform);
        Assert.Equal(
            "ios",
            Mobile(new MobileAppOptions { BundleId = "com.example.app", AppPath = "./build/App.app" }).Platform
        );
        var missing = Assert.Throws<ConfigurationException>(() => Mobile(new MobileAppOptions()));
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Contains("mobile() needs app.bundleId or app.appPath", missing.Message, StringComparison.Ordinal);

        var link = Assert.Throws<ConfigurationException>(() =>
            Mobile(new MobileAppOptions { BundleId = "myapp://orders" })
        );
        Assert.Contains("screen.navigate", link.Message, StringComparison.Ordinal);

        EngineAppDeclaration Declare(string? url = null, bool fileApp = false, string? bundleId = null) =>
            new() { Url = url, BundleId = bundleId };

        var file = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                Declare("file:///tmp/index.html"),
                new EngineValidateOptions { FileApp = true },
                Platform.Ios
            )
        );
        Assert.Contains("names a file on this machine", file.Message, StringComparison.Ordinal);

        var web = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(
                Declare("http://127.0.0.1:3000", bundleId: "com.example.app"),
                new EngineValidateOptions(),
                Platform.Ios
            )
        );
        Assert.Contains("cannot open a website in the device's browser yet", web.Message, StringComparison.Ordinal);
        Assert.Contains("a simulator shares this machine's loopback", web.Message, StringComparison.Ordinal);

        var android = Assert.Throws<ConfigurationException>(() =>
            MobileEngine.Validate(Declare("http://127.0.0.1:3000"), new EngineValidateOptions(), Platform.Android)
        );
        Assert.Contains(
            "127.0.0.1 on an Android emulator is the emulator itself (this machine is 10.0.2.2)",
            android.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("10.0.2.2", web.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Owns_every_app_field_core_does_not_read_and_refuses_blank_or_mistyped_values()
    {
        foreach (var field in new[] { "bundleId", "appPath" })
        {
            foreach (var value in new[] { "", "  " })
            {
                var app = new MobileAppOptions
                {
                    BundleId = field == "bundleId" ? value : "com.example.app",
                    AppPath = field == "appPath" ? value : null,
                };
                var error = Assert.Throws<ConfigurationException>(() => Mobile(app));
                Assert.Equal("INVALID_CONFIG", error.Code);
                Assert.Equal($"app.{field} must be a non-empty string", error.Message);
            }
        }

        var invalid = Assert.Throws<ConfigurationException>(() =>
            Mobile(
                new MobileAppOptions
                {
                    BundleId = "com.example.app",
                    Permissions = LaunchPermissions.Of(
                        new Dictionary<Permission, PermissionState> { [(Permission)99] = PermissionState.Grant }
                    ),
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", invalid.Code);
    }

    [Fact]
    public void Checks_app_linkBase_and_never_echoes_a_secret()
    {
        foreach (var good in new[] { "shopapp://", "shopapp://shop", "https://shop.example.com/app" })
        {
            Assert.NotNull(Mobile(new MobileAppOptions { BundleId = "com.example.app", LinkBase = good }));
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
                Mobile(new MobileAppOptions { BundleId = "com.example.app", LinkBase = bad })
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains("app.linkBase", error.Message, StringComparison.Ordinal);
        }

        var secret = Assert.Throws<ConfigurationException>(() =>
            Mobile(
                new MobileAppOptions
                {
                    BundleId = "com.example.app",
                    LinkBase = "https://shop.example.com/?token=secret-123",
                }
            )
        );
        Assert.DoesNotContain("secret-123", secret.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_a_permission_state_it_does_not_know()
    {
        var invalid = Assert.Throws<ConfigurationException>(() =>
            Mobile(
                new MobileAppOptions
                {
                    BundleId = "com.example.app",
                    Permissions = LaunchPermissions.Of(
                        new Dictionary<Permission, PermissionState> { [Permission.Camera] = (PermissionState)99 }
                    ),
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", invalid.Code);
        Assert.Contains(
            "app.permissions.camera must be one of grant, deny, reset",
            invalid.Message,
            StringComparison.Ordinal
        );

        Assert.NotNull(
            Mobile(
                new MobileAppOptions
                {
                    BundleId = "com.example.app",
                    Permissions = LaunchPermissions.Of(
                        new Dictionary<Permission, PermissionState>
                        {
                            [Permission.Camera] = PermissionState.Grant,
                            [Permission.MediaLibrary] = PermissionState.Deny,
                        }
                    ),
                }
            )
        );
        Assert.NotNull(
            Mobile(new MobileAppOptions { BundleId = "com.example.app", Permissions = LaunchPermissions.All })
        );
    }
}
