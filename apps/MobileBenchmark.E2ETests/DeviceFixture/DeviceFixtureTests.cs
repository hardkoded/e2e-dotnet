// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Mobile;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.DeviceFixture;

/// <summary>
/// Upstream's <c>test.describe('device fixture')</c> of <c>device-fixture.e2e.ts</c>: the <c>device</c> methods no scenario
/// flow needs, each with something the app shows or the fixture reads back. The Control Inventory screen prints the color
/// scheme, the orientation, and the user defaults it launched with, the home list is where a relaunch lands, and <c>ForegroundAppAsync</c> says which app is in front.
/// </summary>
public sealed class DeviceFixtureTests : BenchmarkTest
{
    /// <summary>An app id no device has.</summary>
    private const string MissingId = "dev.e2e.benchmark.missing";

    [SetUp]
    public async Task OpenTheInventory() => await OpenScenarioAsync("Control Inventory");

    // Only the iOS build follows the system appearance (UIUserInterfaceStyle); the Android build stays light.
    [Test]
    public async Task SetAppearance_flips_the_color_scheme_the_app_reads()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "only the iOS build follows the system appearance");
        var scheme = Screen.GetByTestId("color-scheme");
        await Expect.That(scheme).ToHaveTextAsync("scheme: light");
        try
        {
            await MobileContext.SetAppearanceAsync(Appearance.Dark);
            await Expect.That(scheme).ToHaveTextAsync("scheme: dark");
        }
        finally
        {
            await MobileContext.SetAppearanceAsync(Appearance.Light);
        }

        await Expect.That(scheme).ToHaveTextAsync("scheme: light");
    }

    [Test]
    public async Task SetOrientation_rotates_the_window_and_viewport_dimensions()
    {
        var orientation = Screen.GetByTestId("orientation");
        await Expect.That(orientation).ToHaveTextAsync("orientation: portrait");
        var portrait = await Screen.Members<MobileScreenMembers>().ViewportAsync();
        Assert.That(double.IsFinite(portrait.Width), Is.True);
        Assert.That(double.IsFinite(portrait.Height), Is.True);
        Assert.That(portrait.Width, Is.GreaterThan(0));
        Assert.That(portrait.Height, Is.GreaterThan(portrait.Width));
        try
        {
            await MobileContext.SetOrientationAsync(DeviceOrientation.LandscapeLeft);
            await Expect.That(orientation).ToHaveTextAsync("orientation: landscape");
            Assert.That(
                await Screen.Members<MobileScreenMembers>().ViewportAsync(),
                Is.EqualTo(new ViewportSize(portrait.Height, portrait.Width))
            );
        }
        finally
        {
            await MobileContext.SetOrientationAsync(DeviceOrientation.Portrait);
        }

        await Expect.That(orientation).ToHaveTextAsync("orientation: portrait");
        Assert.That(await Screen.Members<MobileScreenMembers>().ViewportAsync(), Is.EqualTo(portrait));
    }

    // Android 14 and later ship no shell command for the clipboard service, so agent-device refuses both calls on the
    // emulator as unsupported. The text is new each run: a write that does nothing reads back the last run's text, not an error.
    [Test]
    public async Task The_clipboard_reads_back_what_was_written()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "Android 14 and later have no clipboard shell command");
        var text = $"e2e clipboard {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        await MobileContext.SetClipboardAsync(text);
        Assert.That(await MobileContext.ClipboardAsync(), Is.EqualTo(text));
    }

    // An iOS app reads its locale when it launches, so the app is closed and opened again after SetLocale. The Device
    // section prints the locale the app launched in. The app ships English only, so iOS keeps its language and takes the
    // region: fr-FR reaches it as en-FR. The target region is picked to differ from the one the simulator starts in. iOS only for now.
    private static string? s_startingLocale;

    [Test]
    public async Task SetLocale_relaunches_the_app_in_the_new_locale()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "iOS only for now");
        // agent-device 0.21.36 has no settings locale; the pinned daemon gains it with the 0.22 bump tracked in #3991.
        Assume.That(false, "context.setLocale needs agent-device 0.22 (#3991)");
        var locale = Screen.GetByTestId("locale");
        await TapTabAtPointAsync("tab-device");
        await Expect.That(locale).ToHaveTextAsync(new Regex("^locale: [a-z]{2,3}(-[A-Za-z0-9]+)*$"));
        s_startingLocale = ((await locale.TextContentAsync()) ?? "").Trim();
        var (target, expected) = s_startingLocale == "locale: en-FR" ? ("de-DE", "en-DE") : ("fr-FR", "en-FR");
        await MobileContext.SetLocaleAsync(target);
        await App.CloseAsync();
        await OpenScenarioAsync("Control Inventory", () => App.OpenAsync());
        await TapTabAtPointAsync("tab-device");
        await Expect.That(locale).ToHaveTextAsync($"locale: {expected}");
    }

    // e2e restores the device's locale when the attempt above ends, so this attempt, a later one, starts on the restored
    // device when it runs on the same worker, where the starting locale is set. On another worker, or run alone, there is
    // no starting locale to compare with and it only checks that neither locale the test above sets is left behind.
    [Test]
    public async Task The_next_test_returns_to_the_locale_the_device_started_in()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "iOS only for now");
        var locale = Screen.GetByTestId("locale");
        await TapTabAtPointAsync("tab-device");
        if (s_startingLocale is null)
        {
            await Expect.That(locale).Not.ToHaveTextAsync(new Regex("^locale: en-(FR|DE)$"));
        }
        else
        {
            await Expect.That(locale).ToHaveTextAsync(s_startingLocale);
        }
    }

    [Test]
    public async Task Home_leaves_the_app_openApp_brings_it_back_where_it_was()
    {
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await MobileContext.HomeAsync();
        await App.OpenAsync();
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await Expect.That(Screen.GetByTestId("inventory-header")).ToBeVisibleAsync();
    }

    // agent-device's iOS appstate answers from the session and refuses a device selector without one, so on iOS
    // HomeAsync leaves ForegroundAppAsync naming the pinned app; Android reads the device's foreground activity.
    [Test]
    public async Task ForegroundApp_sees_the_home_screen_after_home()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "iOS answers from the session");
        await MobileContext.HomeAsync();
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.Not.EqualTo(AppId));
    }

    // The close names the app, so agent-device terminates it before ending the session; a bare close would leave it
    // running and openApp would resume it here.
    [Test]
    public async Task CloseApp_then_openApp_relaunches_on_the_home_list()
    {
        await App.CloseAsync();
        await App.OpenAsync();
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("inventory-header")).ToBeHiddenAsync();
    }

    // CloseApp ends agent-device's session, so what follows reaches this worker's device only by naming it. CI boots two
    // iOS simulators, where a command that named none failed with "2 devices match this request equally".
    [Test]
    public async Task CloseApp_leaves_the_next_commands_on_the_same_device()
    {
        await App.CloseAsync();
        if (Platform == MobilePlatform.Ios)
        {
            await MobileContext.ClearKeychainAsync();
        }

        await Context.Storage.ClearAsync();
        await App.OpenAsync();
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
    }

    // The app keeps a token in the keychain, which storage.clear() (the app's container) leaves behind; clearKeychain removes it.
    [Test]
    public async Task ClearKeychain_removes_the_token_storage_clear_leaves_behind()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "only the iOS simulator has a keychain to clear");
        var token = Screen.GetByTestId("token-status");
        async Task ReopenAsync()
        {
            await OpenScenarioAsync("Control Inventory", async () =>
            {
                await App.CloseAsync();
                await App.OpenAsync();
            });
            await TapTabAtPointAsync("tab-device");
        }

        await MobileContext.ClearKeychainAsync();
        await ReopenAsync();
        await Expect.That(token).ToHaveTextAsync("token: none");
        await Screen.GetByTestId("save-token").TapAsync();
        await Expect.That(token).ToHaveTextAsync("token: saved");
        await Context.Storage.ClearAsync();
        await ReopenAsync();
        await Expect.That(token).ToHaveTextAsync("token: saved");
        await MobileContext.ClearKeychainAsync();
        await ReopenAsync();
        await Expect.That(token).ToHaveTextAsync("token: none");
    }

    // The reference promises APP_NOT_OPEN for a lost session.
    [Test]
    public async Task ForegroundApp_after_closeApp_reports_the_closed_session_as_APP_NOT_OPEN()
    {
        await App.CloseAsync();
        var lost = await Assert.ThrowsAsync<TestException>(async () => await MobileContext.ForegroundAppAsync());
        Assert.That(lost?.Code, Is.EqualTo("APP_NOT_OPEN"));
    }

    // The app routes e2e-benchmark://<scenario-slug> to that scenario (App.OnAppLinkRequestReceived), so the link lands on
    // Login Form's own fields and Control Inventory is no longer on screen. The iOS simulator can stop a custom-scheme
    // link at an "Open in ...?" prompt, so the prompt is answered only while it shows.
    [Test]
    public async Task OpenLink_opens_the_scenario_a_deep_link_names()
    {
        await Screen.NavigateAsync("e2e-benchmark://login-form");
        var prompt = Screen.GetByRole("button", "Open");
        var email = Screen.GetByTestId("email-input");
        await Expect
            .Poll(
                async () =>
                {
                    if (await prompt.IsVisibleAsync())
                    {
                        await prompt.TapAsync();
                    }

                    return await email.IsVisibleAsync();
                },
                new PollOptions { Timeout = TimeSpan.FromSeconds(10) }
            )
            .ToBeAsync(true);
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await Expect.That(Screen.GetByTestId("inventory-header")).ToBeHiddenAsync();
    }

    // A normal launch passes no arguments, so the line stays off the screen on both platforms (Android has no user
    // defaults for the app to read).
    [Test]
    public async Task Control_Inventory_shows_no_launch_arguments_on_a_normal_launch()
    {
        await Expect.That(Screen.GetByTestId("inventory-header")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("launch-arguments")).ToBeHiddenAsync();
    }

    // Named launch arguments reach an iOS app as `-name value` user defaults, in the encoding the mobile reference's
    // table documents: a string the plist parser would misread (one that reads as an array, such as `(draft)`, or a
    // leading `-` that reads as the next flag) gets quotes, `true` becomes YES, and a list becomes a plist array, with
    // quotes on an item that holds a space. Control Inventory prints the user defaults it reads.
    [Test]
    public async Task OpenApp_hands_named_launch_arguments_to_the_app_as_user_defaults()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "named launch arguments are user defaults on iOS");
        await OpenScenarioAsync("Control Inventory", () => App.OpenAsync(
                new MobileAppOpenOptions
                {
                    App = AppId,
                    Restart = true,
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                    {
                        ["e2eQuoted"] = "(draft)",
                        ["e2eFlag"] = true,
                        ["e2eCount"] = -1,
                        ["e2eList"] = new[] { "fr", "a b" },
                    },
                }
            ));
        await Expect
            .That(Screen.GetByTestId("launch-arguments"))
            .ToHaveTextAsync("e2eQuoted=\"(draft)\" e2eFlag=\"YES\" e2eCount=\"-1\" e2eList=[\"fr\",\"a b\"]");
    }

    [Test]
    public async Task IsAppInstalled_finds_the_app_under_test_and_no_app_that_is_absent()
    {
        Assert.That(await App.Members<MobileApp>().IsInstalledAsync(), Is.True);
        Assert.That(await App.Members<MobileApp>().IsInstalledAsync(AppId), Is.True);
        Assert.That(await App.Members<MobileApp>().IsInstalledAsync(MissingId), Is.False);
        Assert.That(await App.Members<MobileApp>().UninstallAsync(MissingId), Is.False);
    }

    // Removing the app under test needs its build to put it back, which only a run that names one has (CI always does);
    // the next test opens it fresh.
    [Test]
    public async Task UninstallApp_removes_the_app_until_installApp_puts_it_back()
    {
        Assume.That(AppPath, Is.Not.Null, "no build to reinstall the app from");
        // The reinstall runs whatever fails, so the tests after this one still find the app.
        try
        {
            Assert.That(await App.Members<MobileApp>().UninstallAsync(), Is.True);
            Assert.That(await App.Members<MobileApp>().IsInstalledAsync(), Is.False);
        }
        finally
        {
            await App.Members<MobileApp>().InstallAsync();
        }

        Assert.That(await App.Members<MobileApp>().IsInstalledAsync(), Is.True);
        await App.OpenAsync(new AppOpenOptions { Restart = true });
        Assert.That((await MobileContext.ForegroundAppAsync()).BundleId, Is.EqualTo(AppId));
        await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Device_back_pops_the_scenario()
    {
        await Screen.BackAsync();
        await Expect.That(Screen.GetByTestId("Control Inventory")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("inventory-header")).ToBeHiddenAsync();
    }

    // The client is bound to this worker's session, so a raw call reads the screen this test is on, on the device the
    // engine booted.
    [Test]
    public async Task UnstableRaw_reaches_the_test_session_through_the_raw_driver()
    {
        var raw = MobileContext.UnstableRaw;
        Assert.That(Platform, Is.EqualTo(raw.Platform));
        var sessions = (JsonArray)(await raw.Client.CallAsync(DeviceMethods.SessionsList, new JsonObject(), default))!;
        var own = sessions.OfType<JsonObject>().FirstOrDefault(entry => (string?)entry["name"] == raw.Session);
        Assert.That(own, Is.Not.Null);
        // agent-device 0.21.36 names the device as a string beside its id; 0.22 reports an { id, name } object there.
        var device = own!["device"];
        if (device is JsonObject bound)
        {
            Assert.That((string?)bound["id"], Is.EqualTo(raw.DeviceId));
            Assert.That((string?)bound["name"], Is.EqualTo(raw.DeviceName));
        }
        else
        {
            Assert.That((string?)device, Is.EqualTo(raw.DeviceName));
            Assert.That((string?)own["id"] ?? (string?)own["device_id"], Is.EqualTo(raw.DeviceId));
        }
        var snapshot = await raw.Client.CallAsync(DeviceMethods.CaptureSnapshot, new JsonObject(), default);
        var nodes = (snapshot?["nodes"] as JsonArray) ?? [];
        Assert.That(nodes.OfType<JsonObject>().Any(node => (string?)node["identifier"] == "inventory-header"), Is.True);
    }

    // The Device section prints what the device tells the app: the network state, a position read on demand, and the
    // outcome of a biometric prompt.

    // Android only: the engine refuses to take an iOS device offline (UNSUPPORTED_CAPABILITY), since agent-device's iOS
    // network settings only paint the simulator's status bar and the app keeps its connection. SetNetwork switches Wi-Fi
    // alone, and the emulator keeps a cellular link, so Wi-Fi off hands the app over to cellular; only airplane mode cuts
    // both. A radio that comes back re-associates and validates before Android makes it the default network again.
    [Test]
    public async Task SetNetwork_and_setAirplaneMode_change_what_the_app_sees()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "the engine refuses to take an iOS device offline");
        var reconnect = TimeSpan.FromSeconds(30);
        await TapTabAtPointAsync("tab-device");
        var network = Screen.GetByTestId("network-state");
        var type = Screen.GetByTestId("network-type");
        await Expect.That(network).ToHaveTextAsync("network: connected");
        await Expect.That(type).ToHaveTextAsync("network type: wifi", timeout: reconnect);
        try
        {
            await MobileContext.SetNetworkAsync(NetworkState.Offline);
            await Expect.That(type).ToHaveTextAsync(new Regex("^network type: (cellular|none)$"));
            await MobileContext.SetNetworkAsync(NetworkState.Online);
            await Expect.That(type).ToHaveTextAsync("network type: wifi", timeout: reconnect);
            await MobileContext.SetAirplaneModeAsync(true);
            await Expect.That(network).ToHaveTextAsync("network: disconnected");
        }
        finally
        {
            await MobileContext.SetAirplaneModeAsync(false);
            await MobileContext.SetNetworkAsync(NetworkState.Online);
        }

        await Expect.That(type).ToHaveTextAsync("network type: wifi", timeout: reconnect);
    }

    // A read returns the provider's last fix, which lags a new one by a moment, so each read is repeated until the app
    // prints the position that was set. On Android ClearLocation switches location services off and the emulator keeps
    // that across runs; SetLocation switches them back on first, and the first fix after that takes a while to produce.
    [Test]
    public async Task SetLocation_and_clearLocation_change_what_the_app_reads()
    {
        await TapTabAtPointAsync("tab-device");
        // Granted up front, so the read never waits on the system's permission dialog.
        await MobileContext.SetPermissionAsync(DevicePermission.Location, PermissionState.Grant);
        var read = Screen.GetByTestId("read-location");
        var status = Screen.GetByTestId("location-status");
        // Switching device location off can make Play services put its "No location access" warning (Find My Device)
        // over the app, now and then; it hides the read button until it is closed.
        var noAccess = Screen.GetByRole("button", "Close");

        // A read in flight is left to finish: the poll only looks, and asks for another read once the last one has
        // answered. An assertion inside the poll would hold it for the assertion's own budget instead.
        async Task ReadsBackAsync(Regex expected) =>
            await Expect
                .Poll(
                    async () =>
                    {
                        if (await noAccess.IsVisibleAsync())
                        {
                            await noAccess.TapAsync();
                        }

                        var text = (await status.AllTextContentsAsync()).FirstOrDefault() ?? "";
                        if (text != "location: reading" && !expected.IsMatch(text))
                        {
                            await read.TapAsync();
                        }

                        return text;
                    },
                    new PollOptions { Timeout = TimeSpan.FromSeconds(60) }
                )
                .ToMatchAsync(Does.Match(expected.ToString()));

        try
        {
            await MobileContext.SetLocationAsync(new Coordinates(52.2297, 21.0122));
            await ReadsBackAsync(new Regex(@"^location: 52\.2297, 21\.0122$"));
            await MobileContext.SetLocationAsync(new Coordinates(37.7749, -122.4194));
            await ReadsBackAsync(new Regex(@"^location: 37\.7749, -122\.4194$"));
        }
        finally
        {
            await MobileContext.ClearLocationAsync();
        }

        // Android has no provider left and errors; iOS clears the simulated fix together with the app's authorization.
        await ReadsBackAsync(new Regex("^location: (unavailable|permission denied)"));
    }

    // The emulator's fingerprint answers only once a lock screen and a fingerprint are enrolled by hand, so only the
    // simulator's Face ID runs. The status reads "authenticating" before the system sheet listens, and a match posted to
    // no sheet is dropped, so the match repeats until one lands.
    [Test]
    public async Task EnrollBiometrics_and_setBiometrics_answer_a_biometric_prompt()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "only the simulator's Face ID runs");
        await TapTabAtPointAsync("tab-device");
        var status = Screen.GetByTestId("biometrics-status");
        await MobileContext.EnrollBiometricsAsync(BiometricSensor.FaceId, true);
        try
        {
            await Screen.GetByTestId("unlock-biometrics").TapAsync();
            await Expect.That(status).ToHaveTextAsync("biometrics: authenticating");
            await Expect
                .Poll(
                    async () =>
                    {
                        await MobileContext.SetBiometricsAsync(BiometricSensor.FaceId, BiometricResult.Match);
                        return await status.TextContentAsync();
                    },
                    new PollOptions { Timeout = TimeSpan.FromSeconds(10) }
                )
                .ToBeAsync("biometrics: unlocked");
        }
        finally
        {
            await MobileContext.EnrollBiometricsAsync(BiometricSensor.FaceId, false);
        }
    }

    // A volume press brings up Android's volume panel over the app, and the tree reads its sliders. The second press
    // lowers the level again (one step below where it started if it started at the top); no test reads it. The panel hides
    // itself a few seconds later, before the next test taps.
    [Test]
    public async Task PressButton_shows_the_volume_panel_on_Android()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "only Android has a volume panel");
        var media = Screen.GetByRole("slider", "Media");
        await MobileContext.PressButtonAsync(HardwareButton.VolumeUp);
        await Expect.That(media).ToBeVisibleAsync();
        await MobileContext.PressButtonAsync(HardwareButton.VolumeDown);
        await Expect.That(media).ToBeHiddenAsync(TimeSpan.FromSeconds(10));
    }

    // XCUIDevice has no volume press on a simulator, so agent-device refuses before it sends anything.
    [Test]
    public async Task PressButton_is_refused_on_an_iOS_simulator()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "only an iOS simulator refuses the press");
        var refused = await Assert.ThrowsAsync<ConfigurationException>(async () =>
            await MobileContext.PressButtonAsync(HardwareButton.VolumeUp)
        );
        Assert.That(refused?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
    }
}
