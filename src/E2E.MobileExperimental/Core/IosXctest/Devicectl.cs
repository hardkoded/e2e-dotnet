// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace E2E.MobileExperimental.Core.IosXctest;

// iPhones and iPads as CoreDevice sees them, through `devicectl`. Upstream's `ios_xctest/devicectl.rs`.

/// <summary>Xcode 27 moved every field under <c>properties</c>, and keeps the older places for now; Xcode 26 has the older ones alone.</summary>
internal sealed record Phone
{
    public required string Udid { get; init; }

    public required string Name { get; init; }

    public required string Model { get; init; }

    public required string? OsVersion { get; init; }

    public required bool Paired { get; init; }

    /// <summary>Null when CoreDevice does not know, as for a phone it cannot reach.</summary>
    public required bool? DeveloperMode { get; init; }

    /// <summary>Whether the services of the developer disk image run.</summary>
    public required bool? DeveloperServices { get; init; }

    /// <summary>CoreDevice's word for the connection: <c>connected</c>, <c>disconnected</c> while no tunnel is up, or <c>unavailable</c>.</summary>
    public required string State { get; init; }

    /// <summary>Null for what is no iPhone or iPad: a watch, or one of the simulators that Xcode 27 lists too.</summary>
    internal static Phone? Read(JsonElement device)
    {
        var real = Devicectl.Text(device, "/properties/hardware/reality", "/hardwareProperties/reality") == "physical";
        var platform = Devicectl.Text(device, "/properties/hardware/platform", "/hardwareProperties/platform");
        if (!real || platform is not ("iOS" or "iPadOS"))
        {
            return null;
        }

        var udid = Devicectl.Text(device, "/properties/hardware/udid", "/hardwareProperties/udid");
        if (udid is null)
        {
            return null;
        }

        var name = Devicectl.Text(device, "/properties/state/name", "/deviceProperties/name");
        var model = Devicectl.Text(device, "/properties/hardware/marketingName", "/hardwareProperties/marketingName")
            ?? "iPhone";
        bool? developerMode = Devicectl.Pointer(device, "/properties/state/developerModeStatus") switch
        {
            { ValueKind: JsonValueKind.Object } status => status.TryGetProperty("enabled", out _),
            { ValueKind: JsonValueKind.String } status => status.GetString() == "enabled",
            _ => Devicectl.Text(device, "/deviceProperties/developerModeStatus") is { } status
                ? status == "enabled"
                : null,
        };
        return new Phone
        {
            Udid = udid,
            Name = name ?? model,
            Model = model,
            OsVersion = Devicectl.Text(
                device,
                "/properties/software/osVersionNumber/stringValue",
                "/deviceProperties/osVersionNumber"
            ),
            Paired =
                Devicectl.Text(device, "/properties/connection/pairingState", "/connectionProperties/pairingState")
                == "paired",
            DeveloperMode = developerMode,
            DeveloperServices = Devicectl.Bool(device, "/deviceProperties/ddiServicesAvailable"),
            State = Devicectl.Text(device, "/properties/connection/state", "/connectionProperties/tunnelState")
                ?? "unavailable",
        };
    }

    public bool Reachable() => Paired && State != "unavailable";

    public DeviceInfo Info() =>
        new()
        {
            Id = Udid,
            Name = Name,
            Platform = Platform.Ios,
            Kind = DeviceKind.Device,
            Backend = DeviceBackend.IosXctest,
            OsVersion = OsVersion,
            Booted = Reachable(),
        };

    /// <summary>What stops a session on the phone, if anything does.</summary>
    public DriverFailure? Obstacle()
    {
        if (!Paired)
        {
            return DriverFailure
                .Engine($"{Name} is not paired with this Mac")
                .WithHint("connect it with a cable, unlock it, and tap Trust");
        }

        if (!Reachable())
        {
            return DriverFailure
                .Engine($"{Name} is not connected")
                .WithHint("connect it with a cable, or to this Mac's Wi-Fi, and unlock it")
                .AsRetryable();
        }

        return DeveloperMode == false
            ? DriverFailure
                .Engine($"Developer Mode is off on {Name}")
                .WithHint("on the device: Settings, Privacy & Security, Developer Mode, then restart it")
            : null;
    }
}

internal sealed class Devicectl(string udid) : IHost
{
    private static readonly JsonSerializerOptions s_environment = new()
    {
        // As `serde_json` writes a text.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>.NET-only: <c>serde_json</c>'s <c>Value::pointer</c>, for the paths used here.</summary>
    internal static JsonElement? Pointer(JsonElement element, string path)
    {
        foreach (var key in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(key, out element))
            {
                return null;
            }
        }

        return element;
    }

    /// <summary>The first of the places that holds a text, which is not empty.</summary>
    internal static string? Text(JsonElement device, params ReadOnlySpan<string> places)
    {
        foreach (var place in places)
        {
            if (Pointer(device, place) is { ValueKind: JsonValueKind.String } value)
            {
                return value.GetString() is { Length: > 0 } text ? text : null;
            }
        }

        return null;
    }

    internal static bool? Bool(JsonElement element, string place) =>
        Pointer(element, place) switch
        {
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            _ => null,
        };

    internal static List<Phone> PhonesIn(JsonElement listed) =>
        Items(listed, "/result/devices").Select(Phone.Read).OfType<Phone>().ToList();

    public static IReadOnlyList<Phone> List(Call call) => PhonesIn(Json(["list", "devices"], call));

    public static Phone Find(string udid, Call call) =>
        List(call).FirstOrDefault(phone => string.Equals(phone.Udid, udid, StringComparison.OrdinalIgnoreCase))
        ?? throw new DriverFailureException(
            DriverFailure
                .InvalidConfig($"this Mac knows no iPhone or iPad {udid}")
                .WithHint(
                    "connect it with a cable and trust this Mac; xcrun devicectl list devices shows what it knows"
                )
        );

    /// <summary>The phone's address inside CoreDevice's tunnel, which the question itself brings up.</summary>
    public static IPAddress TunnelAddress(string udid, Call call) =>
        AddressIn(Json(["device", "info", "details", "--device", udid], call))
        ?? throw new DriverFailureException(
            DriverFailure
                .Engine($"{call.Label}: the device is on no cable, and CoreDevice has no tunnel to it")
                .WithHint("connect it with a cable, or to this Mac's Wi-Fi, and unlock it")
                .AsRetryable()
        );

    internal static IPAddress? AddressIn(JsonElement details)
    {
        if (details.ValueKind == JsonValueKind.Object)
        {
            if (
                details.TryGetProperty("tunnelIPAddress", out var address)
                && address.ValueKind == JsonValueKind.String
                && IPAddress.TryParse(address.GetString(), out var parsed)
            )
            {
                return parsed;
            }

            return details
                .EnumerateObject()
                .Select(field => AddressIn(field.Value))
                .FirstOrDefault(found => found is not null);
        }

        return details.ValueKind == JsonValueKind.Array
            ? details.EnumerateArray().Select(AddressIn).FirstOrDefault(found => found is not null)
            : null;
    }

    public static bool IsLockedPhone(string udid, Call call) =>
        Bool(Json(["device", "info", "lockState", "--device", udid], call), "/result/passcodeRequired")
        ?? throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the device did not say"));

    /// <summary>Whether a command failed because the process it is for had already ended: <c>ESRCH</c>, which is 3.</summary>
    internal static bool FoundNoProcess(Output output)
    {
        static bool IsThree(string rest) =>
            string.Concat(rest.SkipWhile(letter => !char.IsAsciiDigit(letter)).TakeWhile(char.IsAsciiDigit)) == "3";
        return !output.Ok && output.Stderr.Split("NSPOSIXErrorDomain").Skip(1).Any(IsThree);
    }

    /// <summary>The apps of <c>devicectl</c>'s answer, each with the folder it is installed in, as a <c>file:</c> URL that its processes' executables start with. Upstream's <c>App</c>.</summary>
    internal static List<(InstalledAppInfo Info, string Url)> AppsIn(JsonElement listed)
    {
        var apps = new List<(InstalledAppInfo, string)>();
        foreach (var app in Items(listed, "/result/apps"))
        {
            if (Text(app, "/bundleIdentifier") is not { } bundleId)
            {
                continue;
            }

            var system =
                !(Bool(app, "/removable") ?? true)
                || (
                    Bool(app, "/builtByDeveloper") == false
                    && bundleId.StartsWith("com.apple.", StringComparison.Ordinal)
                );
            var info = new InstalledAppInfo
            {
                BundleId = bundleId,
                Name = Text(app, "/name"),
                Version = Text(app, "/version"),
                System = system,
            };
            apps.Add((info, Text(app, "/url") ?? ""));
        }

        return apps;
    }

    /// <summary>The processes that run from an app's folder, its extensions included. iOS names the folder with and without <c>/private</c>.</summary>
    internal static List<ulong> ProcessesOf(JsonElement running, string app)
    {
        static string Plain(string url)
        {
            var path = url.StartsWith("file://", StringComparison.Ordinal) ? url["file://".Length..] : url;
            path = path.StartsWith("/private", StringComparison.Ordinal) ? path["/private".Length..] : path;
            return path.TrimEnd('/');
        }

        var folder = $"{Plain(app)}/";
        var found = new List<ulong>();
        foreach (var process in Items(running, "/result/runningProcesses"))
        {
            if (
                folder != "/"
                && Text(process, "/executable") is { } executable
                && Plain(executable).StartsWith(folder, StringComparison.Ordinal)
                && Pointer(process, "/processIdentifier") is { ValueKind: JsonValueKind.Number } pid
                && pid.TryGetUInt64(out var id)
            )
            {
                found.Add(id);
            }
        }

        return found;
    }

    /// <summary>What follows <c>devicectl device process launch</c>.</summary>
    internal static List<string> LaunchArguments(AppOpenParams parameters, string bundleId)
    {
        var arguments = new List<string>();
        if (parameters.Relaunch)
        {
            arguments.Add("--terminate-existing");
        }

        if (parameters.Environment.Count != 0)
        {
            arguments.AddRange([
                "--environment-variables",
                JsonSerializer.Serialize(parameters.Environment, s_environment),
            ]);
        }

        arguments.Add(bundleId);
        if (parameters.Arguments.Count != 0)
        {
            // Without it, devicectl takes `-AppleLanguages` for an option of its own.
            arguments.Add("--");
            arguments.AddRange(parameters.Arguments);
        }

        return arguments;
    }

    public void Launch(AppOpenParams parameters, string bundleId, Call call)
    {
        var command = Command("--quiet", "device", "process", "launch", "--device", udid)
            .Args(LaunchArguments(parameters, bundleId));
        var output = Tool.Act(command, call);
        if (output.Ok)
        {
            return;
        }

        bool installed;
        try
        {
            installed = App(bundleId, call) is not null;
        }
        catch (DriverFailureException error)
        {
            throw new DriverFailureException(error.Failure.AsDelivered());
        }

        throw new DriverFailureException(
            installed ? Failure(call, output).AsDelivered() : Simctl.NotInstalled(bundleId, call)
        );
    }

    public void Terminate(string bundleId, Call call)
    {
        var app = App(bundleId, call) ?? throw new DriverFailureException(Simctl.NotInstalled(bundleId, call));
        var running = Json(["device", "info", "processes", "--device", udid], call);
        var count = 0;
        foreach (var pid in ProcessesOf(running, app.Url))
        {
            try
            {
                var output = Attempt(
                    ["device", "process", "terminate", "--kill", "--pid", pid.ToString(CultureInfo.InvariantCulture)],
                    call
                );
                // iOS ends an app's extensions by itself soon after the app.
                if (!output.Ok && !FoundNoProcess(output))
                {
                    throw new DriverFailureException(Failure(call, output));
                }
            }
            catch (DriverFailureException failure) when (count > 0)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            count++;
        }
    }

    public InstalledAppInfo Install(AppInstallParams parameters, Call call)
    {
        var app = Simctl.Inspect(parameters.Path, call);
        var old = parameters.BundleId ?? app.BundleId;
        Tool.Reinstall(
            () => parameters.Reinstall && Uninstall(old, call),
            () => Change(["device", "install", "app", parameters.Path], call)
        );
        return app;
    }

    public bool Uninstall(string bundleId, Call call)
    {
        if (App(bundleId, call) is null)
        {
            return false;
        }

        Change(["device", "uninstall", "app", bundleId], call);
        return true;
    }

    public IReadOnlyList<InstalledAppInfo> ListApps(Call call) => Apps([], call).Select(app => app.Info).ToList();

    public bool IsLocked(Call call) => IsLockedPhone(udid, call);

    private static IEnumerable<JsonElement> Items(JsonElement element, string place) =>
        Pointer(element, place) is { ValueKind: JsonValueKind.Array } items ? items.EnumerateArray() : [];

    private static Command Command(params IEnumerable<string> arguments) => Tool.XcodeTool("devicectl").Args(arguments);

    private static DriverFailure Failure(Call call, Output output) =>
        DriverFailure.Engine($"{call.Label}: {output.Complaint()}");

    /// <summary>Runs a command whose answer is JSON. Its options go first, since an app's arguments may follow the command's own.</summary>
    private static JsonElement Json(string[] command, Call call)
    {
        var output = Tool.Run(Command(["--quiet", "--json-output", "/dev/stdout", .. command]), call);
        if (!output.Ok)
        {
            throw new DriverFailureException(Failure(call, output));
        }

        try
        {
            using var document = JsonDocument.Parse(output.Stdout);
            return document.RootElement.Clone();
        }
        catch (JsonException error)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: devicectl's answer could not be read: {error.Message}")
            );
        }
    }

    private Output Attempt(string[] command, Call call) =>
        Tool.Act(Command(["--quiet", .. command, "--device", udid]), call);

    private void Change(string[] command, Call call)
    {
        var output = Attempt(command, call);
        if (!output.Ok)
        {
            throw new DriverFailureException(Failure(call, output));
        }
    }

    private List<(InstalledAppInfo Info, string Url)> Apps(string[] filter, Call call) =>
        AppsIn(Json(["device", "info", "apps", "--device", udid, "--include-all-apps", .. filter], call));

    private (InstalledAppInfo Info, string Url)? App(string bundleId, Call call)
    {
        foreach (var app in Apps(["--bundle-id", bundleId], call))
        {
            if (app.Info.BundleId == bundleId)
            {
                return app;
            }
        }

        return null;
    }
}
