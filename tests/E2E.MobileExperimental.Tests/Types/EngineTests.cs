// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Types;

/// <summary>
/// Upstream's <c>tests/types/engine.ts</c>, the compile-time assertions for the engine, its context members and its fixtures. Upstream checks
/// them with the type checker; here the accepted calls are compiled and the refused ones are reflection checks of the public API.
/// </summary>
public sealed class EngineTests
{
    // Never called: it compiles only while every accepted call below is accepted.
    private static async Task Accepted(
        Device context,
        MobileApp app,
        MobileScreenMembers screen,
        MobileKeyboard keyboard,
        MobileMetadata metadata,
        E2E.App core,
        E2E.Screen page
    )
    {
        Engine<MobileResource> engine = MobileEngine.Create(
            new MobileOptions
            {
                Platform = Platform.Ios,
                App = new MobileAppOptions { BundleId = "shop", AppPath = "Shop.app" },
            }
        );
        ViewportSize viewport = await screen.ViewportAsync();
        _ = (engine, viewport.Width, viewport.Height, (string)metadata.DeviceId);
        Locator about = screen.Locator("id=ABOUT");
        _ = (about, (bool)await keyboard.IsShownAsync());
        await keyboard.DismissAsync();
        await keyboard.TypeAsync("jane@example.com");
        await keyboard.PressAsync("Backspace");
        await context.PressRemoteAsync(RemoteKey.Menu);
        await context.PressRemoteAsync(RemoteKey.PlayPause);
        await context.PressButtonAsync(HardwareButton.VolumeUp);
        await context.SetLocaleAsync("pl-PL");
        await context.LockAsync();
        await context.UnlockAsync();
        bool locked = await context.IsLockedAsync();
        _ = locked;
        InstalledApp installed = await app.InstallAsync("./build/App.app", new InstallAppOptions { Reinstall = true });
        bool present = await app.IsInstalledAsync("dev.example");
        bool removed = await app.UninstallAsync();
        _ = (installed, present, removed);
        AppOpenOptions open = new MobileAppOpenOptions
        {
            App = "Settings",
            Restart = true,
            LaunchArguments = ["-flag"],
            Permissions = LaunchPermissions.All,
        };
        ActionOptions navigate = new MobileNavigateOptions { App = "dev.example" };
        _ = (open, navigate);
        await core.OpenAsync();
        await core.OpenAsync(
            new MobileAppOpenOptions
            {
                Restart = true,
                LaunchArguments = ["-flag"],
                Permissions = LaunchPermissions.Of(
                    new Dictionary<Permission, PermissionState> { [Permission.Camera] = PermissionState.Grant }
                ),
                Timeout = TimeSpan.FromSeconds(60),
            }
        );
        await page.NavigateAsync(
            "myapp://orders/42",
            new MobileNavigateOptions { App = "dev.example", Timeout = TimeSpan.FromSeconds(10) }
        );
        await page.BackAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(5) });
        await core.CloseAsync();
        await core.OpenAsync(open);
    }

    private static bool Declares(Type type, string member) =>
        type.GetMember(member, BindingFlags.Public | BindingFlags.Instance).Length > 0;

    [Fact]
    public void Requires_the_app_and_the_platform_of_the_target()
    {
        foreach (var name in new[] { nameof(MobileOptions.App), nameof(MobileOptions.Platform) })
        {
            var property = typeof(MobileOptions).GetProperty(name)!;
            Assert.NotNull(property.GetCustomAttribute<System.Runtime.CompilerServices.RequiredMemberAttribute>());
        }

        // Identity belongs to the target or launch.
        Assert.False(Declares(typeof(MobileAppOptions), "Identity"));
    }

    [Fact]
    public void Keeps_the_viewport_on_the_screen_and_the_app_and_link_calls_off_the_context()
    {
        Assert.False(Declares(typeof(Device), "ViewportAsync"));
        Assert.Empty(typeof(MobileScreenMembers).GetMethod(nameof(MobileScreenMembers.ViewportAsync))!.GetParameters());
        foreach (
            var moved in new[]
            {
                "Keyboard",
                "IsKeyboardShownAsync",
                "Locator",
                "OpenAppAsync",
                "DeliverLinkAsync",
                "CloseAppAsync",
                "InstallAppAsync",
                "BackAsync",
                "RestartAsync",
            }
        )
        {
            Assert.False(Declares(typeof(Device), moved), moved);
        }
    }

    [Fact]
    public void Takes_closed_lists_of_remote_keys_and_buttons_and_no_arguments_for_the_lock()
    {
        Assert.Equal(
            [HardwareButton.VolumeUp, HardwareButton.VolumeDown, HardwareButton.Power],
            Enum.GetValues<HardwareButton>()
        );
        Assert.Equal(typeof(RemoteKey), Parameter(nameof(Device.PressRemoteAsync)));
        Assert.Equal(typeof(HardwareButton), Parameter(nameof(Device.PressButtonAsync)));
        Assert.Empty(typeof(Device).GetMethod(nameof(Device.LockAsync))!.GetParameters());
        Assert.Empty(typeof(Device).GetMethod(nameof(Device.IsLockedAsync))!.GetParameters());
    }

    [Fact]
    public void Refuses_an_app_with_neither_an_installed_bundle_nor_a_build() =>
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .ThrowsAny<E2EException>(() =>
                    MobileEngine.Create(new MobileOptions { Platform = Platform.Ios, App = new MobileAppOptions() })
                )
                .Code
        );

    [Fact]
    public void Takes_text_or_a_key_name_on_the_keyboard_and_a_readonly_viewport()
    {
        foreach (var name in new[] { nameof(MobileKeyboard.TypeAsync), nameof(MobileKeyboard.PressAsync) })
        {
            // A Secret overload is inherited from the core keyboard, which refuses it; there is no key code overload.
            var first = typeof(MobileKeyboard)
                .GetMethods()
                .Where(method => method.Name == name)
                .Select(method => method.GetParameters()[0].ParameterType)
                .ToHashSet();
            Assert.Equal([typeof(string), typeof(Secret)], first);
            Assert.All(typeof(MobileKeyboard).GetMethods().Where(method => method.Name == name), method =>
                Assert.Equal(typeof(E2E.Keyboard), method.DeclaringType)
            );
        }

        foreach (var name in new[] { nameof(ViewportSize.Width), nameof(ViewportSize.Height) })
        {
            var setter = typeof(ViewportSize).GetProperty(name)!.SetMethod!;
            Assert.Contains(
                typeof(System.Runtime.CompilerServices.IsExternalInit),
                setter.ReturnParameter.GetRequiredCustomModifiers()
            );
        }
    }

    private static Type Parameter(string method) =>
        Assert.Single(typeof(Device).GetMethod(method)!.GetParameters()).ParameterType;
}
