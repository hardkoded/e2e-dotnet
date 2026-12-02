// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.TestMu.Mobile;

/// <summary>
/// TestMu AI's hosted Android emulators, iOS simulators, and real devices as an <see cref="IDeviceProvider"/> for the mobile engine
/// (upstream's <c>testmu()</c>, <c>provider.ts</c>), through agent-device's <c>@agent-device/testmu</c> plugin: each lease comes from
/// its own agent-device daemon, which runs the session over TestMu AI's Appium hub. One hosted device and isolated daemon per worker
/// slot. Allocating the lease starts the TestMu AI session, which installs <see cref="TestMuDevicesOptions.App"/>; releasing it ends the
/// session via the daemon before stopping it (falling back to daemon stop if the RPC does not confirm release). The credentials are
/// <c>LT_USERNAME</c> and <c>LT_ACCESS_KEY</c> in the run's environment; they reach the daemon alone and are never logged.
/// </summary>
public sealed partial class TestMuDevices : IDeviceProvider
{
    /// <summary>agent-device's name for TestMu AI, as the lease provider and the tenant.</summary>
    private const string Provider = "testmu";

    private static readonly AgentDevicePlugin Plugin = new("@agent-device/testmu");

    private static readonly HttpClient SharedHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TestMuDevicesOptions _options;
    private readonly TestMuDeviceType _deviceType;
    private readonly IAgentDeviceLeases _leases;
    private readonly IAgentDevicePlugin _plugin;
    private readonly HttpClient _http;

    /// <summary>Creates the provider; throws <c>INVALID_CONFIG</c> for an option TestMu AI does not take.</summary>
    public TestMuDevices(TestMuDevicesOptions options)
        : this(options, static leaseOptions => new AgentDeviceLeases(leaseOptions), Plugin, SharedHttp) { }

    internal TestMuDevices(
        TestMuDevicesOptions options,
        Func<AgentDeviceLeaseOptions, IAgentDeviceLeases> leases,
        IAgentDevicePlugin plugin,
        HttpClient http
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = Validated(options);

        // Only an absent value takes the default.
        _deviceType = options.DeviceType ?? TestMuDeviceType.Virtual;
        _plugin = plugin;
        _http = http;
        _leases = leases(new AgentDeviceLeaseOptions { Provider = Provider, Label = "TestMu AI" });
    }

    /// <inheritdoc />
    public string Name => Provider;

    /// <inheritdoc />
    public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
    {
        _plugin.AssertVersion(request.AgentDeviceVersion);
        if (request.AppPath is not null)
        {
            throw new InvalidOperationException(
                "TestMu AI installs the app from `App`; leave the target's `App.AppPath` out"
            );
        }

        var (username, accessKey) = TestMuCredentials.Get(request.Env);
        var deviceType = _deviceType == TestMuDeviceType.Real ? "real" : "virtual";
        var selectors = new LeaseSelectors
        {
            Device = _options.Device,
            ProviderOsVersion = _options.OsVersion,
            ProviderApp = AppSource(_options.App, request.ProjectRoot),
            ProviderDeviceType = deviceType,
            ProviderProject = _options.Project ?? Dashboard.DefaultProject,
            ProviderBuild = _options.Build ?? request.RunId,
            ProviderSessionName = SlotSessionName(_options.SessionName, request),
            ProviderDeviceOrientation = _options.Orientation?.WireName(),
            ProviderGeoLocation = _options.GeoLocation,
            ProviderTimezone = _options.Timezone,
            ProviderLanguage = _options.Language,
            ProviderLocale = _options.Locale,
            ProviderAppiumVersion = _options.AppiumVersion,
        };
        return await _leases
            .AcquireAsync(
                request,
                new AgentDeviceLeaseRequest
                {
                    Env = new Dictionary<string, string> { ["LT_USERNAME"] = username, ["LT_ACCESS_KEY"] = accessKey },
                    Selectors = selectors,
                    Summary =
                        $"{_options.Device}, {request.Platform.WireName()} {_options.OsVersion} ({deviceType}); session {selectors.ProviderSessionName} started",
                    PrepareHome = _plugin.PrepareHomeAsync,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken) =>
        _leases.ReleaseAsync(lease, context, cancellationToken);

    /// <summary>Runs in the worker, from the lease alone. TestMu AI records the whole session, so its video starts when the session did.</summary>
    public async Task<ProviderRecording?> RecordAsync(
        DeviceLease lease,
        ProviderRecordContext context,
        CancellationToken cancellationToken
    )
    {
        var calledAt = DateTimeOffset.UtcNow;
        var session = SessionRefOf(lease)
            ?? throw new InvalidOperationException(
                $"lease {lease.Id} carries no TestMu AI build and session name to find its recording by"
            );
        var credentials = TestMuCredentials.Get(context.Env);
        var endpoint = TestMuSessions.ApiEndpoint(context.Env);
        var found = await TestMuSessions
            .FindSessionAsync(_http, endpoint, credentials, session, cancellationToken)
            .ConfigureAwait(false);

        // Without a usable start time from TestMu AI, the moment recording was asked for is the closest known bound.
        return new SessionRecording(_http, endpoint, credentials, session, found.Id, found.StartedAt ?? calledAt);
    }

    /// <summary>The recording of a session TestMu AI keeps: its video is linked once the session ends.</summary>
    private sealed class SessionRecording(
        HttpClient http,
        string endpoint,
        (string Username, string AccessKey) credentials,
        SessionRef session,
        string id,
        DateTimeOffset startedAt
    ) : ProviderRecording
    {
        public override DateTimeOffset StartedAt { get; } = startedAt;

        public override async Task<ProviderRecordingResult> StopAsync(
            ProviderRecordingStopContext context,
            CancellationToken cancellationToken
        ) =>
            new()
            {
                Url = await TestMuSessions
                    .SessionVideoUrlAsync(http, endpoint, credentials, id, session, cancellationToken)
                    .ConfigureAwait(false),
                MediaType = "video/mp4",
            };
    }

    /// <summary>Throws <c>INVALID_CONFIG</c> unless every option is one TestMu AI takes (the checks in upstream's <c>testmu()</c>).</summary>
    private static TestMuDevicesOptions Validated(TestMuDevicesOptions options)
    {
        Required(nameof(options.Device), options.Device);
        Required(nameof(options.OsVersion), options.OsVersion);
        Required(nameof(options.App), options.App);
        if (options.DeviceType is { } type && !Enum.IsDefined(type))
        {
            throw Invalid($"`DeviceType` must be Virtual or Real, not {(int)type}");
        }

        foreach (
            var (name, value) in new (string, string?)[]
            {
                (nameof(options.Project), options.Project),
                (nameof(options.Build), options.Build),
                (nameof(options.SessionName), options.SessionName),
                (nameof(options.GeoLocation), options.GeoLocation),
                (nameof(options.Timezone), options.Timezone),
                (nameof(options.Language), options.Language),
                (nameof(options.Locale), options.Locale),
                (nameof(options.AppiumVersion), options.AppiumVersion),
            }
        )
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw Invalid($"`{name}` must be a non-empty string");
            }
        }

        if (options.Orientation is { } orientation && !Enum.IsDefined(orientation))
        {
            throw Invalid($"`Orientation` must be Portrait or Landscape, not {(int)orientation}");
        }

        return options;
    }

    private static void Required(string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw Invalid($"`{name}` is required, as a non-empty string");
        }
    }

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", $"TestMuDevices: {message}");

    /// <summary>
    /// The dashboard name of a slot's session, unique among the run's slots of the target so <see cref="RecordAsync"/> can find the
    /// session by it within its build.
    /// </summary>
    private static string SlotSessionName(string? sessionName, DeviceRequest request)
    {
        if (sessionName is null)
        {
            return Dashboard.DefaultSessionName(request.RunId, request.TargetName, request.Slot);
        }

        return request.Slots > 1 ? $"{sessionName}-{request.Slot + 1}" : sessionName;
    }

    /// <summary><c>App</c> as the daemon reads it: an <c>lt://</c> id or URL as written, a local path resolved against the project root, never the daemon's working directory.</summary>
    private static string AppSource(string app, string projectRoot) =>
        Path.IsPathRooted(app) || UrlScheme().IsMatch(app) ? app : Path.GetFullPath(app, projectRoot);

    /// <summary>The build and session name <see cref="AcquireAsync"/> put on a lease's <c>Client</c>, when they are there.</summary>
    private static SessionRef? SessionRefOf(DeviceLease lease) =>
        Text(lease.Client?["providerBuild"]) is { Length: > 0 } build
        && Text(lease.Client?["providerSessionName"]) is { Length: > 0 } sessionName
            ? new SessionRef(build, sessionName)
            : null;

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [GeneratedRegex(@"^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase)]
    private static partial Regex UrlScheme();
}

/// <summary>The wire names of <see cref="TestMuOrientation"/>.</summary>
internal static class TestMuOrientations
{
    public static string WireName(this TestMuOrientation orientation) =>
        orientation switch
        {
            TestMuOrientation.Portrait => "portrait",
            TestMuOrientation.Landscape => "landscape",
            _ => throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "Unknown orientation."),
        };
}
