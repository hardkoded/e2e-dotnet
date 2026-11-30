// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Revyl.Mobile;

/// <summary>
/// Revyl's hosted iOS simulators and Android emulators as an <see cref="IDeviceProvider"/> for the mobile engine (upstream's
/// <c>revyl()</c>, <c>provider.ts</c>), through agent-device's <c>@agent-device/revyl</c> plugin: each lease comes from its own
/// agent-device daemon, which starts a Revyl device with the app installed from an <c>https</c> URL, or with no app and then the
/// target's local <c>App.AppPath</c> installed on it. One hosted device and isolated daemon per worker slot. Allocating the lease
/// starts the Revyl device, which installs <see cref="RevylDevicesOptions.App"/>; releasing it ends the device session via the
/// daemon before stopping it (falling back to daemon stop if the RPC does not confirm release).
/// </summary>
public sealed class RevylDevices : IDeviceProvider
{
    /// <summary>agent-device's name for Revyl, as the lease provider and the tenant.</summary>
    private const string Provider = "revyl";

    private static readonly AgentDevicePlugin Plugin = new("@agent-device/revyl");

    private readonly RevylDevicesOptions _options;
    private readonly IAgentDeviceLeases _leases;
    private readonly IAgentDevicePlugin _plugin;

    public RevylDevices(RevylDevicesOptions options)
        : this(options, static leaseOptions => new AgentDeviceLeases(leaseOptions), Plugin) { }

    internal RevylDevices(
        RevylDevicesOptions options,
        Func<AgentDeviceLeaseOptions, IAgentDeviceLeases> leases,
        IAgentDevicePlugin plugin
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = Validated(options);
        _plugin = plugin;
        _leases = leases(new AgentDeviceLeaseOptions { Provider = Provider, Label = "Revyl" });
    }

    public string Name => Provider;

    public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
    {
        _plugin.AssertVersion(request.AgentDeviceVersion);
        if (request.AppPath is not null && _options.App is not null)
        {
            throw new InvalidOperationException(
                "Revyl installs the app from `App`; leave the target's `App.AppPath` out, or leave `App` out to install that build instead"
            );
        }

        var credentials = RevylCredentials.From(request.Env);
        var selectors = new LeaseSelectors
        {
            Device = _options.Device,
            ProviderApp = _options.App,
            ProviderOsVersion = _options.OsVersion,
        };
        return await _leases
            .AcquireAsync(
                request,
                new AgentDeviceLeaseRequest
                {
                    Env = credentials.ToEnvironment(),
                    Selectors = selectors,
                    Summary =
                        $"{_options.Device}, {_options.OsVersion ?? request.Platform.WireName()}; Revyl device started",
                    PrepareHome = _plugin.PrepareHomeAsync,
                    InstallAppPath = true,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken) =>
        _leases.ReleaseAsync(lease, context, cancellationToken);

    /// <summary>Throws <c>INVALID_CONFIG</c> unless every option is one Revyl takes (the checks in upstream's <c>revyl()</c>).</summary>
    private static RevylDevicesOptions Validated(RevylDevicesOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Device))
        {
            throw Invalid("`Device` is required, as a non-empty string");
        }

        if (options.OsVersion is not null && string.IsNullOrWhiteSpace(options.OsVersion))
        {
            throw Invalid("`OsVersion` must be a non-empty string");
        }

        if (options.App is not null && !IsHttpsUrl(options.App))
        {
            // The value is left out: a rejected URL can carry credentials or a presigned signature.
            throw Invalid("`App` must be an https URL, without credentials, that Revyl can download the build from");
        }

        return options;
    }

    /// <summary>An <c>https</c> URL without credentials in it, the only app source the Revyl plugin accepts.</summary>
    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps
        && url.UserInfo.Length == 0;

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", $"RevylDevices: {message}");
}
