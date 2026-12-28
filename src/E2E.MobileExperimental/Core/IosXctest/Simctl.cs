// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace E2E.MobileExperimental.Core.IosXctest;

// A simulator's side of a session: what `simctl` does faster than the runner, or what the runner cannot do at all.
// Upstream's `ios_xctest/simctl.rs`.

internal sealed class Simctl(string udid) : IHost
{
    public static Command Command(params IEnumerable<string> arguments) => Tool.XcodeTool("simctl").Args(arguments);

    public static DeviceInfo Find(string udid, Call call)
    {
        var listed = Read(["list", "devices", "--json"], call);
        try
        {
            using var document = JsonDocument.Parse(listed.Stdout);
            return FindIn(document.RootElement, udid)
                ?? throw new DriverFailureException(
                    DriverFailure
                        .InvalidConfig($"this Mac has no simulator {udid}")
                        .WithHint("list them with: xcrun simctl list devices available")
                );
        }
        catch (JsonException error)
        {
            throw new DriverFailureException(DriverFailure.Engine($"simctl's list could not be read: {error.Message}"));
        }
    }

    internal static DeviceInfo? FindIn(JsonElement listed, string udid)
    {
        if (
            listed.ValueKind != JsonValueKind.Object
            || !listed.TryGetProperty("devices", out var runtimes)
            || runtimes.ValueKind != JsonValueKind.Object
        )
        {
            return null;
        }

        foreach (var runtime in runtimes.EnumerateObject())
        {
            if (runtime.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var device in runtime.Value.EnumerateArray())
            {
                if (
                    Text(device, "udid") is not { } id
                    || !string.Equals(id, udid, StringComparison.OrdinalIgnoreCase)
                    || Text(device, "name") is not { } name
                )
                {
                    continue;
                }

                // `com.apple.CoreSimulator.SimRuntime.iOS-27-0`
                var last = runtime.Name.Split('.')[^1];
                var dash = last.IndexOf('-', StringComparison.Ordinal);
                return new DeviceInfo
                {
                    Id = id,
                    Name = name,
                    Platform = Platform.Ios,
                    Kind = DeviceKind.Simulator,
                    Backend = DeviceBackend.IosXctest,
                    OsVersion = dash < 0 ? null : last[(dash + 1)..].Replace('-', '.'),
                    Booted = Text(device, "state") == "Booted",
                };
            }
        }

        return null;

        static string? Text(JsonElement element, string key) =>
            element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }

    /// <summary>The folder an app is installed in, or keeps its data in; null when it is not installed.</summary>
    public static string? Container(string udid, string bundleId, string kind, Call call)
    {
        var output = Tool.Run(Command("get_app_container", udid, bundleId, kind), call);
        return output.Ok ? output.Text() : null;
    }

    public static DriverFailure NotInstalled(string bundleId, Call call) =>
        new(DriverErrorCode.AppNotInstalled, $"{call.Label}: {bundleId} is not installed");

    /// <summary>What an app's <c>Info.plist</c> says about it.</summary>
    public static InstalledAppInfo? Describe(object? info, bool system)
    {
        if (info is not Dictionary<string, object> values)
        {
            return null;
        }

        string? Text(string key) => values.GetValueOrDefault(key) is string { Length: > 0 } text ? text : null;
        return Text("CFBundleIdentifier") is { } bundleId
            ? new InstalledAppInfo
            {
                BundleId = bundleId,
                Name = Text("CFBundleDisplayName") ?? Text("CFBundleName"),
                Version = Text("CFBundleShortVersionString") ?? Text("CFBundleVersion"),
                System = system,
            }
            : null;
    }

    /// <summary>Reads what an <c>.app</c> or <c>.ipa</c> says it is.</summary>
    public static InstalledAppInfo Inspect(string path, Call call)
    {
        DriverFailureException Refused(string why) => new(DriverFailure.InvalidArgument($"{call.Label}: {path} {why}"));
        if (!Path.IsPathRooted(path) || !(File.Exists(path) || Directory.Exists(path)))
        {
            throw Refused("does not exist, or is not an absolute path");
        }

        object? info;
        if (Directory.Exists(path))
        {
            info = PropertyList.ReadFile(Path.Combine(path, "Info.plist"));
        }
        else
        {
            // Its `*` matches a `/` too, and so the apps for a watch and the App Clips inside.
            var unzip = new Command("/usr/bin/unzip").Args(
                "-p",
                path,
                "Payload/*.app/Info.plist",
                "-x",
                "Payload/*/*/*"
            );
            info = PropertyList.Read(Tool.Run(unzip, call).Stdout);
        }

        return Describe(info, system: false) ?? throw Refused("is not an iOS app: it has no Info.plist that names one");
    }

    /// <summary>The names simctl knows a permission by. Its own <c>all</c> is one more grant of its own, which iOS 27 does not go by.</summary>
    internal static string[] Services(Permission permission) =>
        permission switch
        {
            Permission.All =>
            [
                "camera",
                "microphone",
                "photos",
                "photos-add",
                "contacts",
                "calendar",
                "reminders",
                "motion",
                "siri",
                "media-library",
                "location-always",
            ],
            Permission.Camera => ["camera"],
            Permission.Microphone => ["microphone"],
            Permission.Photos => ["photos", "photos-add"],
            Permission.Contacts => ["contacts"],
            Permission.Calendar => ["calendar"],
            Permission.Location => ["location"],
            Permission.Reminders => ["reminders"],
            Permission.Motion => ["motion"],
            Permission.Siri => ["siri"],
            Permission.MediaLibrary => ["media-library"],
            _ => [],
        };

    /// <summary>
    /// Changes one service after another. Once one is changed, the failure of a later one comes after a change of the device.
    ///
    /// Not every simctl knows the camera, and one that refuses it still sets the rest of <c>all</c>.
    /// </summary>
    [SlopwatchSuppress("SW003", "As upstream: a simctl that does not know the camera still sets the rest")]
    internal static void ChangeEach(IReadOnlyList<string> services, bool all, Action<string> change)
    {
        var changed = false;
        foreach (var service in services)
        {
            try
            {
                change(service);
                changed = true;
            }
            // simctl ran to its end and said no.
            catch (DriverFailureException failure)
                when (all
                    && service == "camera"
                    && failure.Failure.Code == DriverErrorCode.EngineFailure
                    && !failure.Failure.Delivered
                ) { }
            catch (DriverFailureException failure) when (changed)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }
        }
    }

    /// <summary>Removes an app and puts it back. A removal that was cut short may have happened all the same.</summary>
    [SlopwatchSuppress("SW003", "As upstream: the failure of the removal goes up before that of the restore")]
    internal static void RemoveAndRestore(Action remove, Action restore)
    {
        DriverFailureException? removal = null;
        try
        {
            remove();
        }
        catch (DriverFailureException failure) when (failure.Failure.Delivered)
        {
            removal = failure;
        }

        try
        {
            restore();
        }
        catch (DriverFailureException failure) when (removal is null)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
        catch (DriverFailureException)
        {
            // The removal's failure goes first.
        }

        if (removal is not null)
        {
            throw new DriverFailureException(removal.Failure);
        }
    }

    public void Launch(AppOpenParams parameters, string bundleId, Call call)
    {
        var command = Command("launch");
        if (parameters.Relaunch)
        {
            command.Args("--terminate-running-process");
        }

        command.Args([udid, bundleId, .. parameters.Arguments]);
        foreach (var (name, value) in parameters.Environment)
        {
            command.Env($"SIMCTL_CHILD_{name}", value);
        }

        var output = Tool.Act(command, call);
        if (output.Ok)
        {
            return;
        }

        string? container;
        try
        {
            container = Container(udid, bundleId, "app", call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }

        throw new DriverFailureException(
            container is null ? NotInstalled(bundleId, call) : Complain(call, output).AsDelivered()
        );
    }

    public void Terminate(string bundleId, Call call)
    {
        var output = Tool.Act(Command("terminate", udid, bundleId), call);
        if (output.Ok || output.Stderr.Contains("found nothing to terminate", StringComparison.Ordinal))
        {
            return;
        }

        AppDir(bundleId, call);
        throw new DriverFailureException(Complain(call, output).AsDelivered());
    }

    public InstalledAppInfo Install(AppInstallParams parameters, Call call)
    {
        var app = Inspect(parameters.Path, call);
        var old = parameters.BundleId ?? app.BundleId;
        Tool.Reinstall(
            () => parameters.Reinstall && Uninstall(old, call),
            () => Change(["install", udid, parameters.Path], call)
        );
        return app;
    }

    public bool Uninstall(string bundleId, Call call)
    {
        if (Container(udid, bundleId, "app", call) is null)
        {
            return false;
        }

        Change(["uninstall", udid, bundleId], call);
        return true;
    }

    public IReadOnlyList<InstalledAppInfo> ListApps(Call call)
    {
        var output = Read(["listapps", udid], call);
        if (PropertyList.Read(output.Stdout) is not Dictionary<string, object> apps)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: simctl's list of apps could not be read")
            );
        }

        static bool IsSystem(object app) =>
            (app as Dictionary<string, object>)?.GetValueOrDefault("ApplicationType") as string != "User";
        return apps.Values.Select(app => Describe(app, IsSystem(app))).OfType<InstalledAppInfo>().ToList();
    }

    /// <summary>Reinstalls the app from a copy of itself: the system alone knows every place an app keeps data.</summary>
    public void ClearAppData(string bundleId, Call call)
    {
        var installed = AppDir(bundleId, call);
        if (!installed.Split('/').Contains("Containers"))
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: {bundleId} belongs to the system, and cannot be reinstalled")
            );
        }

        var name = Path.GetFileName(installed);
        var copy = Path.Combine(
            Path.GetTempPath(),
            string.Create(CultureInfo.InvariantCulture, $"e2e-app-{udid}-{Environment.ProcessId}")
        );
        Build.TryRemove(copy);
        try
        {
            try
            {
                Directory.CreateDirectory(copy);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the app could not be copied: {error.Message}")
                );
            }

            var app = Path.Combine(copy, name);
            var copied = Tool.Run(new Command("/bin/cp").Args("-Rc", installed, app), call);
            if (!copied.Ok)
            {
                throw new DriverFailureException(Complain(call, copied));
            }

            // Once the app is gone, a cancel must not keep it from coming back.
            RemoveAndRestore(
                () => Change(["uninstall", udid, bundleId], call),
                () => Change(["install", udid, app], call.Cleanup(TimeSpan.FromSeconds(60)))
            );
        }
        finally
        {
            Build.TryRemove(copy);
        }
    }

    public void SetPermission(PermissionParams parameters, Call call)
    {
        var services = Services(parameters.Permission);
        if (services.Length == 0)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported($"{call.Label}: simctl cannot set this permission on a simulator")
                    .WithHint("answer the app's own prompt")
            );
        }

        var action = parameters.State switch
        {
            PermissionState.Grant => "grant",
            PermissionState.Deny => "revoke",
            _ => "reset",
        };
        AppDir(parameters.BundleId, call);
        ChangeEach(services, parameters.Permission == Permission.All, service =>
            Change(["privacy", udid, action, service, parameters.BundleId], call)
        );
    }

    public void ClearKeychain(Call call) => Change(["keychain", udid, "reset"], call);

    public void FixStatusBar(bool @fixed, Call call)
    {
        if (!@fixed)
        {
            Change(["status_bar", udid, "clear"], call);
            return;
        }

        const string Shown =
            "--time 9:41 --dataNetwork wifi --wifiMode active --wifiBars 3 --cellularMode active --cellularBars 4 --batteryState charged --batteryLevel 100";
        Change(["status_bar", udid, "override", .. Shown.Split(' ')], call);
        // It draws the change a few frames later.
        call.Wait(TimeSpan.FromMilliseconds(250));
    }

    /// <summary>The runner would have to ask iOS for text that another app copied.</summary>
    public string? ReadClipboard(Call call)
    {
        var output = Tool.Run(Command("pbpaste", udid).Env("LC_ALL", "en_US.UTF-8"), call);
        return output.Ok
            ? Encoding.UTF8.GetString(output.Stdout)
            : throw new DriverFailureException(Complain(call, output));
    }

    private static DriverFailure Complain(Call call, Output output) =>
        DriverFailure.Engine($"{call.Label}: {output.Complaint()}");

    private static Output Read(string[] arguments, Call call)
    {
        var output = Tool.Run(Command(arguments), call);
        return output.Ok ? output : throw new DriverFailureException(Complain(call, output));
    }

    private static void Change(string[] arguments, Call call)
    {
        var output = Tool.Act(Command(arguments), call);
        if (!output.Ok)
        {
            throw new DriverFailureException(Complain(call, output));
        }
    }

    private string AppDir(string bundleId, Call call) =>
        Container(udid, bundleId, "app", call) ?? throw new DriverFailureException(NotInstalled(bundleId, call));
}
