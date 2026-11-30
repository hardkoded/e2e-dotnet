// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Revyl.Mobile.Tests.Revyl;

/// <summary>
/// Ports <c>describe('revyl()')</c> of <c>packages/revyl/tests/unit/revyl.test.ts</c>: <c>RevylDevices</c> against a stubbed lease helper
/// and plugin, the options it refuses, and the selectors, credentials, and plugin home it leases with. The lease lifecycle is
/// <c>E2E.Mobile</c>'s, tested there.
/// </summary>
public sealed class RevylTests
{
    private const string Root = "/project";

    private static readonly Dictionary<string, string?> Env = new()
    {
        ["REVYL_API_KEY"] = "revyl-key",
        ["PATH"] = "/bin",
    };

    private static readonly RevylDevicesOptions Options = new()
    {
        App = "https://builds.example.com/app.apk",
        Device = "Pixel 7",
    };

    private readonly FakeLeases _leases = new();
    private readonly FakePlugin _plugin = new();
    private AgentDeviceLeaseOptions? _leaseOptions;

    private RevylDevices Provider(RevylDevicesOptions options) =>
        new(
            options,
            leaseOptions =>
            {
                _leaseOptions = leaseOptions;
                return _leases;
            },
            _plugin
        );

    private static DeviceRequest Request(
        MobilePlatform platform = MobilePlatform.Android,
        string? appPath = null,
        IReadOnlyDictionary<string, string?>? env = null,
        string agentDeviceVersion = AgentDeviceVersion.Pinned
    ) =>
        new()
        {
            Platform = platform,
            RunId = "run-1",
            TargetName = "android",
            Slot = 0,
            Slots = 2,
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
    public void Is_a_device_provider_named_revyl_that_leases_through_agent_devices_revyl_plugin()
    {
        var provider = Provider(Options);

        Assert.Equal("revyl", provider.Name);
        Assert.Equal(new AgentDeviceLeaseOptions { Provider = "revyl", Label = "Revyl" }, _leaseOptions);
        Assert.IsAssignableFrom<IDeviceProvider>(provider);
    }

    [Fact]
    public async Task Checks_the_plugin_against_the_engines_agent_device_before_anything_starts()
    {
        _plugin.VersionError = new InvalidOperationException(
            "@agent-device/revyl 0.21.37 is installed, but E2E.Mobile runs agent-device 0.21.42. Install matching versions."
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(agentDeviceVersion: "0.21.42"), CancellationToken.None)
        );

        Assert.Contains("Install matching versions", error.Message, StringComparison.Ordinal);
        Assert.Equal(["0.21.42"], _plugin.Versions);
        Assert.Empty(_leases.Acquired);
    }

    [Fact]
    public async Task Leases_with_the_device_and_app_selectors_the_runs_API_key_the_plugin_in_the_daemons_home_and_a_summary()
    {
        var provider = Provider(Options);
        var request = Request();

        var lease = await provider.AcquireAsync(request, CancellationToken.None);

        var (seen, leased) = Assert.Single(_leases.Acquired);
        Assert.Same(request, seen);
        Assert.Equal(new Dictionary<string, string> { ["REVYL_API_KEY"] = "revyl-key" }, leased.Env);
        Assert.Equal("Pixel 7, android; Revyl device started", leased.Summary);
        Assert.Equal(
            new LeaseSelectors { Device = "Pixel 7", ProviderApp = "https://builds.example.com/app.apk" },
            leased.Selectors
        );
        Assert.True(leased.InstallAppPath);
        await leased.PrepareHome!("/home", CancellationToken.None);
        Assert.Equal(1, _plugin.Installs);
        var context = Context();
        await provider.ReleaseAsync(lease, context, CancellationToken.None);
        Assert.Equal((lease, context), Assert.Single(_leases.Released));
    }

    [Fact]
    public async Task Leases_an_iOS_device_with_its_OS_version_and_passes_a_REVYL_API_URL_override_to_the_daemon()
    {
        await Provider(
                new RevylDevicesOptions
                {
                    App = "https://builds.example.com/App.zip",
                    Device = "iPhone 17 Pro Max",
                    OsVersion = "iOS 27.0",
                }
            )
            .AcquireAsync(
                Request(
                    MobilePlatform.Ios,
                    env: new Dictionary<string, string?>(Env)
                    {
                        ["REVYL_API_URL"] = " https://backend-staging.revyl.ai ",
                    }
                ),
                CancellationToken.None
            );

        var (_, leased) = Assert.Single(_leases.Acquired);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["REVYL_API_KEY"] = "revyl-key",
                ["REVYL_API_URL"] = "https://backend-staging.revyl.ai",
            },
            leased.Env
        );
        Assert.Equal("iPhone 17 Pro Max, iOS 27.0; Revyl device started", leased.Summary);
        Assert.Equal(
            new LeaseSelectors
            {
                Device = "iPhone 17 Pro Max",
                ProviderApp = "https://builds.example.com/App.zip",
                ProviderOsVersion = "iOS 27.0",
            },
            leased.Selectors
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leases_nothing_without_REVYL_API_KEY_in_the_runs_environment(bool blank)
    {
        var env = blank
            ? new Dictionary<string, string?> { ["REVYL_API_KEY"] = "  " }
            : new Dictionary<string, string?>();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(env: env), CancellationToken.None)
        );

        Assert.StartsWith(
            "REVYL_API_KEY is not set; set it to a Revyl API key",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(_leases.Acquired);
    }

    [Fact]
    public async Task Refuses_the_targets_app_appPath_beside_app_since_Revyl_installs_app()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider(Options).AcquireAsync(Request(appPath: $"{Root}/build/app.apk"), CancellationToken.None)
        );

        Assert.Equal(
            "Revyl installs the app from `App`; leave the target's `App.AppPath` out, or leave `App` out to install that build instead",
            error.Message
        );
        Assert.Empty(_leases.Acquired);
    }

    [Fact]
    public async Task Without_app_starts_the_device_with_no_app_and_has_the_lease_install_the_targets_app_appPath()
    {
        await Provider(new RevylDevicesOptions { Device = "Pixel 7" })
            .AcquireAsync(Request(appPath: $"{Root}/build/app.apk"), CancellationToken.None);

        var (_, leased) = Assert.Single(_leases.Acquired);
        Assert.Equal(new LeaseSelectors { Device = "Pixel 7" }, leased.Selectors);
        Assert.True(leased.InstallAppPath);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("")]
    public void Requires_device_with_INVALID_CONFIG_PARTIAL_a_missing_device_is_a_compile_error(string device)
    {
        var error = Invalid(() => Provider(Options with { Device = device }));

        Assert.Equal("RevylDevices: `Device` is required, as a non-empty string", error.Message);
    }

    [Fact]
    public void Refuses_an_empty_or_non_string_osVersion_with_INVALID_CONFIG_PARTIAL_a_non_string_osVersion_is_a_compile_error()
    {
        var error = Invalid(() => Provider(Options with { OsVersion = " " }));

        Assert.Equal("RevylDevices: `OsVersion` must be a non-empty string", error.Message);
    }

    [Theory]
    [InlineData("build/app.apk")]
    [InlineData("/builds/app.apk")]
    [InlineData("http://builds.example.com/app.apk")]
    [InlineData("https://user:pass@builds.example.com/app.apk")]
    [InlineData("lt://APP123")]
    [InlineData(" ")]
    public void Refuses_an_app_Revyl_cannot_download_over_https_PARTIAL_a_non_string_app_is_a_compile_error(string app)
    {
        var error = Invalid(() => Provider(Options with { App = app }));

        Assert.Equal(
            "RevylDevices: `App` must be an https URL, without credentials, that Revyl can download the build from",
            error.Message
        );
    }
}
