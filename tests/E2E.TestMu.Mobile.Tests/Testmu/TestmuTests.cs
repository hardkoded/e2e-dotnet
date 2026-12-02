// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.TestMu.Mobile.Tests.Testmu;

/// <summary>
/// Ports <c>describe('testmu()')</c> of <c>packages/testmu/tests/unit/testmu.test.ts</c>: <c>TestMuDevices</c> against a stubbed lease
/// helper and plugin, the options it refuses, and the selectors, credentials, and plugin home it leases with. The lease lifecycle is
/// <c>E2E.Mobile</c>'s, tested there. <c>Recording/</c> covers <c>RecordAsync</c>.
/// </summary>
public sealed class TestmuTests
{
    private const string Root = "/project";

    private static readonly Dictionary<string, string?> Env = new()
    {
        ["LT_USERNAME"] = "ada",
        ["LT_ACCESS_KEY"] = "lt-key",
        ["PATH"] = "/bin",
    };

    private static readonly TestMuDevicesOptions Options = new()
    {
        Device = "Galaxy S22 Ultra 5G",
        OsVersion = "14",
        App = "https://example.com/app.apk",
    };

    private readonly FakeLeases _leases = new();
    private readonly FakePlugin _plugin = new();
    private AgentDeviceLeaseOptions? _leaseOptions;

    private TestMuDevices Provider(TestMuDevicesOptions options) =>
        new(
            options,
            leaseOptions =>
            {
                _leaseOptions = leaseOptions;
                return _leases;
            },
            _plugin,
            new HttpClient()
        );

    private static DeviceRequest Request(
        MobilePlatform platform = MobilePlatform.Android,
        string runId = "run-1",
        string targetName = "android",
        int slot = 0,
        int slots = 2,
        string? appPath = null,
        IReadOnlyDictionary<string, string?>? env = null,
        string agentDeviceVersion = AgentDeviceVersion.Pinned
    ) =>
        new()
        {
            Platform = platform,
            RunId = runId,
            TargetName = targetName,
            Slot = slot,
            Slots = slots,
            App = "com.example.app",
            AppPath = appPath,
            AgentDeviceVersion = agentDeviceVersion,
            ProjectRoot = Root,
            Env = env ?? Env,
            Log = _ => { },
        };

    private static DeviceReleaseContext Context() =>
        new()
        {
            RunId = "run-1",
            TargetName = "android",
            Env = Env,
            Log = _ => { },
        };

    private static ConfigurationException Invalid(Action create)
    {
        var error = Assert.Throws<ConfigurationException>(create);
        Assert.Equal("INVALID_CONFIG", error.Code);
        return error;
    }

    [Fact]
    public void Is_a_device_provider_named_testmu_that_leases_through_agent_devices_testmu_plugin_and_records_TestMu_AIs_session_video()
    {
        var provider = Provider(Options);

        Assert.Equal("testmu", provider.Name);
        Assert.IsAssignableFrom<IDeviceProvider>(provider);
        Assert.Equal(new AgentDeviceLeaseOptions { Provider = "testmu", Label = "TestMu AI" }, _leaseOptions);
    }

    [Fact]
    public async Task Checks_the_plugin_against_the_engines_agent_device_before_anything_starts()
    {
        _plugin.VersionError = new InvalidOperationException(
            "@agent-device/testmu 0.21.28 is installed, but E2E.Mobile runs agent-device 0.21.30. Install matching versions."
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(agentDeviceVersion: "0.21.30"), CancellationToken.None)
        );

        Assert.Contains("Install matching versions", error.Message, StringComparison.Ordinal);
        Assert.Equal(["0.21.30"], _plugin.Versions);
        Assert.Empty(_leases.Acquired);
    }

    [Fact]
    public async Task Leases_with_the_device_selectors_dashboard_labels_the_runs_credentials_the_plugin_in_the_daemons_home_and_a_summary_of_the_session()
    {
        var provider = Provider(Options);
        var request = Request(slot: 1);

        var lease = await provider.AcquireAsync(request, CancellationToken.None);

        var (seen, leased) = Assert.Single(_leases.Acquired);
        Assert.Same(request, seen);
        Assert.Equal(
            new Dictionary<string, string> { ["LT_USERNAME"] = "ada", ["LT_ACCESS_KEY"] = "lt-key" },
            leased.Env
        );
        Assert.Equal("Galaxy S22 Ultra 5G, android 14 (virtual); session e2e-run-1-android-2 started", leased.Summary);
        Assert.Equal(_plugin.PrepareHomeAsync, leased.PrepareHome);
        Assert.Equal(
            new LeaseSelectors
            {
                Device = "Galaxy S22 Ultra 5G",
                ProviderOsVersion = "14",
                ProviderApp = "https://example.com/app.apk",
                ProviderDeviceType = "virtual",
                ProviderProject = "e2e",
                ProviderBuild = "run-1",
                ProviderSessionName = "e2e-run-1-android-2",
            },
            leased.Selectors
        );
        var context = Context();
        await provider.ReleaseAsync(lease, context, CancellationToken.None);
        Assert.Equal([(lease, context)], _leases.Released);
    }

    [Fact]
    public async Task Leases_a_real_iOS_device_with_its_own_project_build_and_session_name()
    {
        await Provider(
                new TestMuDevicesOptions
                {
                    Device = "iPhone 16",
                    OsVersion = "18",
                    App = "lt://APP123",
                    DeviceType = TestMuDeviceType.Real,
                    Project = "shop",
                    Build = "nightly",
                    SessionName = "checkout",
                }
            )
            .AcquireAsync(Request(MobilePlatform.Ios), CancellationToken.None);

        Assert.Equal(
            new LeaseSelectors
            {
                Device = "iPhone 16",
                ProviderOsVersion = "18",
                ProviderApp = "lt://APP123",
                ProviderDeviceType = "real",
                ProviderProject = "shop",
                ProviderBuild = "nightly",
                ProviderSessionName = "checkout-1",
            },
            _leases.Selectors()
        );
    }

    [Fact]
    public async Task Names_each_slots_session_after_the_run_the_target_and_the_slot_and_keeps_a_given_name_unique_per_slot()
    {
        var provider = Provider(Options);
        await provider.AcquireAsync(
            Request(runId: "run-7", targetName: "pixel", slot: 0, slots: 3),
            CancellationToken.None
        );
        await provider.AcquireAsync(
            Request(runId: "run-7", targetName: "pixel", slot: 2, slots: 3),
            CancellationToken.None
        );
        await Provider(Options with { SessionName = "checkout" })
            .AcquireAsync(Request(slot: 2, slots: 3), CancellationToken.None);
        await Provider(Options with { SessionName = "checkout" })
            .AcquireAsync(Request(slot: 0, slots: 1), CancellationToken.None);

        Assert.Equal(
            ["e2e-run-7-pixel-1", "e2e-run-7-pixel-3", "checkout-3", "checkout"],
            _leases.Acquired.Select(call => call.Lease.Selectors!.ProviderSessionName)
        );
    }

    [Fact]
    public async Task Passes_the_device_features_to_the_allocation_and_the_worker_under_agent_devices_keys()
    {
        var lease = await Provider(
                Options with
                {
                    Orientation = TestMuOrientation.Landscape,
                    GeoLocation = "US",
                    Timezone = "UTC+05:30",
                    Language = "fr",
                    Locale = "fr_FR",
                    AppiumVersion = "2.16.2",
                }
            )
            .AcquireAsync(Request(), CancellationToken.None);

        var selectors = _leases.Selectors();
        Assert.Equal("landscape", selectors.ProviderDeviceOrientation);
        Assert.Equal("US", selectors.ProviderGeoLocation);
        Assert.Equal("UTC+05:30", selectors.ProviderTimezone);
        Assert.Equal("fr", selectors.ProviderLanguage);
        Assert.Equal("fr_FR", selectors.ProviderLocale);
        Assert.Equal("2.16.2", selectors.ProviderAppiumVersion);
        Assert.Equal("landscape", (string?)lease.Client!["providerDeviceOrientation"]);
        Assert.Equal("US", (string?)lease.Client["providerGeoLocation"]);
        Assert.Equal("UTC+05:30", (string?)lease.Client["providerTimezone"]);
        Assert.Equal("fr", (string?)lease.Client["providerLanguage"]);
        Assert.Equal("fr_FR", (string?)lease.Client["providerLocale"]);
        Assert.Equal("2.16.2", (string?)lease.Client["providerAppiumVersion"]);
    }

    [Fact]
    public async Task Resolves_a_local_build_against_the_project_root_never_the_working_directory()
    {
        var absolute = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "builds", "app.apk"));
        await Provider(Options with { App = "build/app.apk" }).AcquireAsync(Request(), CancellationToken.None);
        await Provider(Options with { App = absolute }).AcquireAsync(Request(), CancellationToken.None);

        Assert.Equal(Path.GetFullPath("build/app.apk", Root), _leases.Selectors(0).ProviderApp);
        Assert.Equal(absolute, _leases.Selectors(1).ProviderApp);
    }

    [Theory]
    [InlineData(null, null, "LT_USERNAME and LT_ACCESS_KEY are not set")]
    [InlineData("ada", null, "LT_ACCESS_KEY is not set")]
    [InlineData("  ", "lt-key", "LT_USERNAME is not set")]
    public async Task Leases_nothing_without_credentials_in_the_runs_environment(
        string? username,
        string? accessKey,
        string message
    )
    {
        var env = new Dictionary<string, string?> { ["LT_USERNAME"] = username, ["LT_ACCESS_KEY"] = accessKey };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(env: env), CancellationToken.None)
        );

        Assert.StartsWith($"{message}; set LT_USERNAME and LT_ACCESS_KEY", error.Message, StringComparison.Ordinal);
        Assert.Empty(_leases.Acquired);
    }

    [Fact]
    public async Task Refuses_the_targets_app_appPath_since_TestMu_AI_installs_app()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(appPath: "/project/build/app.apk"), CancellationToken.None)
        );

        Assert.Equal("TestMu AI installs the app from `App`; leave the target's `App.AppPath` out", error.Message);
        Assert.Empty(_leases.Acquired);
    }

    [Theory]
    [InlineData("Device")]
    [InlineData("OsVersion")]
    [InlineData("App")]
    public void Requires_the_option_with_INVALID_CONFIG_PARTIAL_a_missing_option_is_a_compile_error(string key)
    {
        var options = key switch
        {
            "Device" => Options with { Device = " " },
            "OsVersion" => Options with { OsVersion = " " },
            _ => Options with { App = " " },
        };

        var error = Invalid(() => Provider(options));

        Assert.Equal($"TestMuDevices: `{key}` is required, as a non-empty string", error.Message);
    }

    [Fact]
    public void Refuses_an_orientation_other_than_portrait_or_landscape()
    {
        var error = Invalid(() => Provider(Options with { Orientation = (TestMuOrientation)7 }));

        Assert.Equal("TestMuDevices: `Orientation` must be Portrait or Landscape, not 7", error.Message);
    }

    [Theory]
    [InlineData("GeoLocation")]
    [InlineData("Timezone")]
    [InlineData("Language")]
    [InlineData("Locale")]
    [InlineData("AppiumVersion")]
    public void Refuses_an_empty_option_with_INVALID_CONFIG_PARTIAL_a_non_string_is_a_compile_error(string key)
    {
        var options = key switch
        {
            "GeoLocation" => Options with { GeoLocation = " " },
            "Timezone" => Options with { Timezone = " " },
            "Language" => Options with { Language = " " },
            "Locale" => Options with { Locale = " " },
            _ => Options with { AppiumVersion = " " },
        };

        var error = Invalid(() => Provider(options));

        Assert.Equal($"TestMuDevices: `{key}` must be a non-empty string", error.Message);
    }

    [Fact]
    public void Refuses_a_device_type_other_than_virtual_or_real_PARTIAL_null_is_the_default_here()
    {
        var error = Invalid(() => Provider(Options with { DeviceType = (TestMuDeviceType)5 }));

        Assert.Equal("TestMuDevices: `DeviceType` must be Virtual or Real, not 5", error.Message);
    }

    [Theory]
    [InlineData("Project")]
    [InlineData("Build")]
    [InlineData("SessionName")]
    public void Refuses_an_empty_dashboard_option_with_INVALID_CONFIG_PARTIAL_a_non_string_is_a_compile_error(
        string key
    )
    {
        var options = key switch
        {
            "Project" => Options with { Project = " " },
            "Build" => Options with { Build = " " },
            _ => Options with { SessionName = " " },
        };

        var error = Invalid(() => Provider(options));

        Assert.Equal($"TestMuDevices: `{key}` must be a non-empty string", error.Message);
    }
}
