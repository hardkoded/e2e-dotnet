// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.ExceptionServices;

namespace E2E.MobileExperimental.Core.Android;

// Apps, permissions, and the state of the device outside the screen. Upstream's `android/control.rs`.

/// <summary>The free functions and constants of upstream's <c>android/control.rs</c>.</summary>
internal static class Control
{
    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(32);

    /// <summary>Longer than Android takes to turn a radio or the display, and short enough to go on when it does not.</summary>
    public static readonly TimeSpan TakesEffect = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long a change that Android accepted may take to show. A busy device takes many times what an idle one does, and giving
    /// up sooner fails a call whose change is still on its way.
    /// </summary>
    public static readonly TimeSpan Shows = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How long Android may take to turn Wi-Fi off by itself after airplane mode came on. It tells the Wi-Fi service only after
    /// the setting shows.
    /// </summary>
    public static readonly TimeSpan WifiFollows = TimeSpan.FromMilliseconds(1500);

    public static readonly TimeSpan Folds = TimeSpan.FromSeconds(15);

    /// <summary>The lock screen can come up a moment after an emulator folded, so it has to stay away for this many looks in a row.</summary>
    public const uint ClearLooks = 3;

    public static readonly TimeSpan ClearLookGap = TimeSpan.FromMilliseconds(250);

    /// <summary>How long an app may take to be in front once Android said that it started.</summary>
    public static readonly TimeSpan ComesToFront = TimeSpan.FromSeconds(5);

    /// <summary>How long an emulator's GPS takes to start once location is on. It drops a place that comes earlier.</summary>
    public static readonly TimeSpan GpsStarts = TimeSpan.FromMilliseconds(250);

    /// <summary><c>Intent.FLAG_ACTIVITY_NEW_TASK | FLAG_ACTIVITY_RESET_TASK_IF_NEEDED</c>, with which a launcher brings a running app back.</summary>
    public const string AsLauncher = "0x10200000";

    /// <summary>The same with <c>FLAG_ACTIVITY_CLEAR_TASK</c>. The screens other apps put on top of the ended one stay otherwise.</summary>
    public const string Afresh = "0x10208000";

    /// <summary>The location providers an app can ask, each of which a phone lets the shell stand in for.</summary>
    public static readonly IReadOnlyList<string> Providers = ["gps", "network", "fused"];

    public const string Notifications = "android.permission.POST_NOTIFICATIONS";

    /// <summary>What the package manager says of a permission that a user cannot set either, such as one a device policy holds.</summary>
    public static readonly IReadOnlyList<string> Fixed =
    [
        "not a changeable permission",
        "managed by role",
        "is not a runtime permission",
    ];

    public const string Launcher = "android.intent.category.LAUNCHER";
    public const string Leanback = "android.intent.category.LEANBACK_LAUNCHER";

    /// <summary>The Android permissions behind each name. The older ones are what an older app declares.</summary>
    public static IReadOnlyList<string>? AndroidPermissions(Permission permission) =>
        permission switch
        {
            Permission.Camera => ["android.permission.CAMERA"],
            Permission.Microphone => ["android.permission.RECORD_AUDIO"],
            Permission.Photos =>
            [
                "android.permission.READ_MEDIA_IMAGES",
                "android.permission.READ_MEDIA_VIDEO",
                "android.permission.READ_MEDIA_VISUAL_USER_SELECTED",
                "android.permission.READ_EXTERNAL_STORAGE",
            ],
            Permission.Contacts => ["android.permission.READ_CONTACTS", "android.permission.WRITE_CONTACTS"],
            Permission.Notifications => [Notifications],
            // Android keeps reminders in the calendar.
            Permission.Calendar or Permission.Reminders =>
            [
                "android.permission.READ_CALENDAR",
                "android.permission.WRITE_CALENDAR",
            ],
            Permission.Location =>
            [
                "android.permission.ACCESS_COARSE_LOCATION",
                "android.permission.ACCESS_FINE_LOCATION",
            ],
            Permission.Motion => ["android.permission.ACTIVITY_RECOGNITION", "android.permission.BODY_SENSORS"],
            Permission.MediaLibrary =>
            [
                "android.permission.READ_MEDIA_AUDIO",
                "android.permission.READ_MEDIA_IMAGES",
                "android.permission.READ_MEDIA_VIDEO",
                "android.permission.READ_EXTERNAL_STORAGE",
                "android.permission.WRITE_EXTERNAL_STORAGE",
            ],
            _ => null,
        };

    public static DriverFailure DidNotFollow(string what, Call call) =>
        DriverFailure.Engine($"{call.Label}: Android accepted the change, but {what} did not follow");

    public static void Silent(Device device, IReadOnlyList<string> arguments, Call call)
    {
        var answer = device.Cmd(arguments, call);
        if (IsComplaint(answer))
        {
            throw new DriverFailureException(Adb.Said(call, "Android refused", answer));
        }
    }

    /// <summary>
    /// The mode <c>appops get</c> answers for the shell itself, next to one its uid may have. Android has none for an app nobody set
    /// one for, which is the default.
    /// </summary>
    public static string MockLocationMode(string answer)
    {
        var mode = AndroidBackend
            .Lines(answer)
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("MOCK_LOCATION:", StringComparison.Ordinal))
            .Select(line => line["MOCK_LOCATION:".Length..])
            .FirstOrDefault()
            ?? "";
        var word = string.Concat(mode.TrimStart().TakeWhile(char.IsAsciiLetter));
        return word.Length == 0 ? "default" : word;
    }

    public static InstalledAppInfo InstalledInfo(App app) =>
        new()
        {
            BundleId = app.Package,
            Name = app.Label,
            Version = app.Version,
            System = app.System,
        };

    /// <summary>The permissions of a user that <c>dumpsys package</c> lists as never to be asked for again.</summary>
    public static IEnumerable<string> DeniedForGood(string dump, string user)
    {
        var heading = $"User {user}:";
        var isTheirs = false;
        foreach (var line in AndroidBackend.Lines(dump).Select(line => line.Trim()))
        {
            if (line.StartsWith("User ", StringComparison.Ordinal))
            {
                isTheirs = line.StartsWith(heading, StringComparison.Ordinal);
            }

            var at = line.IndexOf(": granted=", StringComparison.Ordinal);
            if (
                at >= 0
                && isTheirs
                && line[(at + ": granted=".Length)..].Contains("USER_FIXED", StringComparison.Ordinal)
            )
            {
                yield return line[..at];
            }
        }
    }

    /// <summary>A system service's command says what went wrong in words alone.</summary>
    public static bool IsComplaint(string answer)
    {
        var said = answer.TrimStart();
        return new[]
            {
                "Error",
                "error",
                "Exception",
                "java.",
                "Failure",
                "Failed",
                "Unknown command",
                "Security exception",
                "Bad argument",
                "Invalid",
                "cmd: Can't find service",
                "Operation not allowed",
            }.Any(start => said.StartsWith(start, StringComparison.Ordinal))
            || said.Contains("Exception occurred while executing", StringComparison.Ordinal);
    }

    /// <summary>The package <c>start-activity</c> opened, when it names one, or why it opened none.</summary>
    public static (string? Package, string? Reason) StartedPackage(string answer)
    {
        var lines = AndroidBackend.Lines(answer).Select(line => line.Trim()).ToList();
        // These repeat the names of the app, which may have any word in them.
        static bool HasNames(string line) =>
            line.StartsWith("Starting:", StringComparison.Ordinal)
            || line.StartsWith("Activity:", StringComparison.Ordinal);
        var error = lines.FindIndex(line =>
            line.StartsWith("Error", StringComparison.Ordinal)
            || (line.Contains("Exception", StringComparison.Ordinal) && !HasNames(line))
        );
        if (error >= 0)
        {
            // A command's own usage follows some errors.
            return (null, string.Join(' ', lines.Skip(error).Take(2)));
        }

        var activity = lines.FirstOrDefault(line => line.StartsWith("Activity:", StringComparison.Ordinal));
        var package = activity?["Activity:".Length..].Trim().Split('/')[0];
        return (string.IsNullOrEmpty(package) ? null : package, null);
    }

    /// <summary>The id of a named posture, out of <c>device_state print-states</c>.</summary>
    public static string? DeviceState(string states, string name)
    {
        var line = AndroidBackend
            .Lines(states)
            .FirstOrDefault(line => line.Contains($"name='{name}'", StringComparison.Ordinal));
        var at = line?.IndexOf("identifier=", StringComparison.Ordinal) ?? -1;
        return at < 0 ? null : string.Concat(line![(at + "identifier=".Length)..].TakeWhile(char.IsAsciiDigit));
    }
}

internal sealed partial class AndroidSession
{
    /// <summary>Runs a command that changes something and prints nothing when it worked.</summary>
    private void Silent(IReadOnlyList<string> arguments, Call call) => Control.Silent(_device, arguments, call);

    private void PutSetting(string @namespace, string name, string? value, Call call)
    {
        if (value is not null)
        {
            Silent(["settings", "put", @namespace, name, value], call);
        }
        else
        {
            _device.Cmd(["settings", "delete", @namespace, name], call);
        }
    }

    // Apps

    private string User(Call call)
    {
        if (_user is null)
        {
            var user = _device.Ask(["activity", "get-current-user"], call);
            _user = uint.TryParse(user, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
                ? user
                : "0";
        }

        return _user;
    }

    private bool IsInstalled(string package, Call call)
    {
        var user = User(call);
        return _device
            .Ask(["package", "path", "--user", user, package], call)
            .StartsWith("package:", StringComparison.Ordinal);
    }

    private void RequireInstalled(string package, Call call)
    {
        if (!IsInstalled(package, call))
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.AppNotInstalled,
                    $"{call.Label}: {package} is not installed on {_device.Serial}"
                )
            );
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: the app opened, whatever a failed look says is in front")]
    public ForegroundAppInfo LaunchApp(AppOpenParams @params, Call call)
    {
        if (@params.Environment.Count > 0)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported(
                    $"{call.Label}: Android starts an app with no environment of its own; pass launch arguments"
                )
            );
        }

        var bundleId = @params.BundleId;
        List<string> command = ["activity", "start-activity", "-W"];
        if (@params.Url is { } url)
        {
            command.AddRange([
                "-a",
                "android.intent.action.VIEW",
                "-c",
                "android.intent.category.BROWSABLE",
                "-d",
                url,
            ]);
            if (bundleId is not null)
            {
                RequireInstalled(bundleId, call);
                command.AddRange(["-p", bundleId]);
            }
        }
        else if (bundleId is not null)
        {
            var (category, component) = LauncherOf(bundleId, call);
            command.AddRange([
                "-a",
                "android.intent.action.MAIN",
                "-c",
                category,
                "-f",
                @params.Relaunch ? Control.Afresh : Control.AsLauncher,
                "-n",
                component,
            ]);
        }
        else
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: name an app, a url, or both")
            );
        }

        command.AddRange(@params.Arguments);
        if (!IsTv() && LockState(call).Locked)
        {
            throw new DriverFailureException(
                new DriverFailure(DriverErrorCode.AppNotOpen, $"{call.Label}: the Android screen is locked").WithHint(
                    "unlock the device before opening the app"
                )
            );
        }

        var ended = @params.Relaunch ? bundleId : null;
        if (ended is not null)
        {
            StopApp(ended, call);
        }

        string package;
        try
        {
            var answer = _device.Cmd(command, call);
            var (started, reason) = Control.StartedPackage(answer);
            if (reason is not null)
            {
                throw new DriverFailureException(Adb.Said(call, "Android did not open the app", reason));
            }

            package = bundleId
                ?? started
                ?? throw new DriverFailureException(
                    Adb.Said(call, "Android did not name the app it opened", answer).AsDelivered()
                );
        }
        catch (DriverFailureException failure) when (ended is not null)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }

        if (@params.Url is null)
        {
            ForegroundAppInfo shown;
            try
            {
                shown = WaitForFront(package, call);
            }
            catch (DriverFailureException failure)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            _opened = package;
            return shown;
        }

        _opened = package;
        ForegroundAppInfo? front = null;
        try
        {
            front = Front(call);
        }
        catch (DriverFailureException)
        {
            // The app opened, whatever is in front.
        }

        return front is not null && front.BundleId == package ? front : new ForegroundAppInfo { BundleId = package };
    }

    /// <summary>Waits until the app is in front, or under a prompt of the system.</summary>
    private ForegroundAppInfo WaitForFront(string package, Call call)
    {
        string? other = null;
        var front = call.Until(Control.ComesToFront, Control.Poll, () =>
        {
            var front = Foreground(call);
            if (front.Package == package)
            {
                return new ForegroundAppInfo
                {
                    BundleId = package,
                    Name = front.Label,
                    Pid = front.Pid,
                };
            }

            if (front.Package is { } prompt && Android.Tree.Prompts.Contains(prompt))
            {
                return new ForegroundAppInfo { BundleId = package };
            }

            other = front.Package;
            return null;
        });
        return front
            ?? throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.AppNotOpen,
                    $"{call.Label}: {package} did not come to the front, where {other ?? "no app"} is"
                ).WithHint("the app may have crashed as it started")
            );
    }

    /// <summary>The activity a launcher starts for the app, after the category that has it.</summary>
    private (string Category, string Component) LauncherOf(string package, Call call)
    {
        string[] categories = IsTv() ? [Control.Leanback, Control.Launcher] : [Control.Launcher, Control.Leanback];
        var user = User(call);
        foreach (var category in categories)
        {
            // An app with two such activities resolves to the system's chooser, and only the query names them.
            foreach (var lookup in (string[])["resolve-activity", "query-activities"])
            {
                string[] command =
                [
                    "package",
                    lookup,
                    "--brief",
                    "--user",
                    user,
                    "-a",
                    "android.intent.action.MAIN",
                    "-c",
                    category,
                    package,
                ];
                var answer = _device.Ask(command, call);
                var component = AndroidBackend
                    .Lines(answer)
                    .Select(line => line.Trim())
                    .FirstOrDefault(line => line.StartsWith($"{package}/", StringComparison.Ordinal));
                if (component is not null)
                {
                    return (category, component);
                }
            }
        }

        RequireInstalled(package, call);
        throw new DriverFailureException(
            DriverFailure
                .Engine($"{call.Label}: {package} has no screen a launcher can open")
                .WithHint("open it with a url it handles")
        );
    }

    public void StopApp(string package, Call call)
    {
        Silent(["activity", "force-stop", package], call);
        HasEnded(package);
    }

    private void HasEnded(string package)
    {
        if (_opened == package)
        {
            _opened = null;
        }
    }

    public InstalledAppInfo Install(AppInstallParams @params, Call call)
    {
        DriverFailureException Unreadable(Exception error) =>
            new(DriverFailure.InvalidArgument($"{call.Label}: could not read {@params.Path}: {error.Message}"));
        DriverFailureException NotAFile() =>
            new(DriverFailure.InvalidArgument($"{call.Label}: {@params.Path} is not an APK file"));

        if (Directory.Exists(@params.Path))
        {
            throw NotAFile();
        }

        FileStream opened;
        try
        {
            opened = File.OpenRead(@params.Path);
        }
        catch (Exception error)
            when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw Unreadable(error);
        }

        using var file = opened;
        // .NET-only check of the length: .NET does not tell a device such as `/dev/null` from a file, and a reinstall must not
        // remove the app for one. Upstream asks `is_file`.
        if (!file.CanSeek || file.Length == 0)
        {
            throw NotAFile();
        }

        var size = file.Length;
        var user = User(call);
        var removed = false;
        if (@params.Reinstall)
        {
            var package = @params.BundleId
                ?? throw new DriverFailureException(
                    DriverFailure.InvalidArgument($"{call.Label}: name the app a reinstall removes")
                );
            removed = RemoveApp(package, call);
        }

        try
        {
            return InstallFile(@params, file, size, user, call);
        }
        catch (DriverFailureException failure) when (removed)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    private InstalledAppInfo InstallFile(AppInstallParams @params, Stream file, long size, string user, Call call)
    {
        var bytes = size.ToString(CultureInfo.InvariantCulture);
        string[] command = ["package", "install", "-r", "-t", "--user", user, "-S", bytes];
        var answer = _device.CmdWithFile(command, file, size, call);
        if (!answer.Contains("Success", StringComparison.Ordinal))
        {
            var failure = Adb.Said(call, "Android did not install the app", answer);
            var clashes = new[] { "INSTALL_FAILED_UPDATE_INCOMPATIBLE", "INSTALL_FAILED_VERSION_DOWNGRADE" }.Any(
                reason => answer.Contains(reason, StringComparison.Ordinal)
            );
            throw new DriverFailureException(
                clashes
                    ? failure.WithHint(
                        "the installed copy cannot be updated to this one: reinstall it, which removes its data"
                    )
                    : failure
            );
        }

        var installed = @params.BundleId;
        if (installed is null)
        {
            byte[] newest;
            try
            {
                newest = Agent.Request(Operation.NewestApp, new Arguments(), call);
            }
            catch (DriverFailureException failure)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            installed = new Reader(newest).Text()
                ?? throw new DriverFailureException(
                    Adb.Said(call, "Android did not name the app it installed", "").AsDelivered()
                );
        }

        byte[] app;
        try
        {
            app = Agent.Request(Operation.App, new Arguments().Text(installed), call);
        }
        catch (DriverFailureException thrown)
        {
            var failure = thrown.Failure;
            var named = @params.BundleId is not null && failure.Code == DriverErrorCode.AppNotInstalled;
            failure = named ? failure.WithHint("the APK holds another app: check its bundle id") : failure;
            throw new DriverFailureException(failure.AsDelivered());
        }

        return Control.InstalledInfo(new Reader(app).App());
    }

    public bool RemoveApp(string package, Call call)
    {
        if (!IsInstalled(package, call))
        {
            return false;
        }

        var user = User(call);
        var answer = _device.Cmd(["package", "uninstall", "--user", user, package], call);
        HasEnded(package);
        return answer.Contains("Success", StringComparison.Ordinal)
            ? true
            : throw new DriverFailureException(Adb.Said(call, $"Android did not remove {package}", answer));
    }

    public List<InstalledAppInfo> InstalledApps(Call call)
    {
        var answer = Agent.Request(Operation.Apps, new Arguments(), call);
        return new Reader(answer).List(reader => reader.App()).Select(Control.InstalledInfo).ToList();
    }

    public void ClearData(string package, Call call)
    {
        RequireInstalled(package, call);
        var user = User(call);
        var answer = _device.Cmd(["package", "clear", "--user", user, package], call);
        HasEnded(package);
        if (!answer.Contains("Success", StringComparison.Ordinal))
        {
            throw new DriverFailureException(Adb.Said(call, $"Android did not clear {package}", answer));
        }
    }

    private Foreground Foreground(Call call)
    {
        var answer = Agent.Request(Operation.Foreground, new Arguments(), call);
        return new Reader(answer).Foreground();
    }

    /// <summary>
    /// The app in front. The home screen is an app too, but only where the user went there from one: with none open, it is what
    /// is left.
    /// </summary>
    public ForegroundAppInfo? Front(Call call)
    {
        var front = Foreground(call);
        var leftover = front.IsHome && _opened is null;
        return front.Package is { } bundleId && !leftover
            ? new ForegroundAppInfo
            {
                BundleId = bundleId,
                Name = front.Label,
                Pid = front.Pid,
            }
            : null;
    }

    /// <summary>Android goes home a moment after it took the key, and the app stays in front until then.</summary>
    public void GoHome(Call call)
    {
        Agent.Key(Keycode.Home, 0, call);
        var missing = DriverFailure
            .Engine($"{call.Label}: the home screen did not show")
            .WithHint("unlock the device first, if it is locked");
        AndroidBackend.Confirm(call, Control.Shows, Control.Poll, missing, () => Foreground(call).IsHome);
    }

    /// <summary>The name of an app under its icon, asked for once.</summary>
    public void LearnName(string package, Call call)
    {
        if (_appNames.ContainsKey(package))
        {
            return;
        }

        var (answer, _) = Agent.Attempt(Operation.App, new Arguments().Text(package), call);
        _appNames[package] = answer is null ? null : new Reader(answer).App().Label;
    }

    // Permissions

    public void ChangePermission(PermissionParams @params, Call call)
    {
        var package = @params.BundleId;
        // Before Android 13 every app may notify until the user turns it off in Settings.
        var asksToNotify = Hello.Sdk >= 33;
        if (@params.Permission == Permission.Notifications && !asksToNotify)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: notifications are no permission before Android 13")
            );
        }

        var wanted =
            @params.Permission == Permission.All
                ? null
                : Control.AndroidPermissions(@params.Permission)
                    ?? throw new DriverFailureException(
                        DriverFailure.Unsupported($"{call.Label}: Android has no Siri permission")
                    );
        var answer = Agent.Request(Operation.Permissions, new Arguments().Text(package), call);
        var declared = new Reader(answer).List(reader => reader.Text() ?? "");
        var targets = declared.Where(name => wanted is null || wanted.Contains(name)).ToList();
        if (!asksToNotify)
        {
            targets.RemoveAll(name => name == Control.Notifications);
        }

        if (wanted is not null && targets.Count == 0 && @params.State == PermissionState.Grant)
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidArgument($"{call.Label}: {package} asks for none of {string.Join(", ", wanted)}")
                    .WithHint("declare the permission in the app's manifest")
            );
        }

        if (@params.State == PermissionState.Reset && Hello.Sdk < 33)
        {
            RequireForgettable(package, targets, call);
        }

        for (var at = 0; at < targets.Count; at++)
        {
            try
            {
                ChangeOne(package, targets[at], @params.State, wanted is null, call);
            }
            catch (DriverFailureException failure) when (at > 0)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }
        }
    }

    /// <summary>
    /// Before Android 13 no command makes Android ask again for what the user denied for good, so a reset would change nothing
    /// and say that it did.
    /// </summary>
    private void RequireForgettable(string package, List<string> permissions, Call call)
    {
        var user = User(call);
        var dump = _device.Shell($"dumpsys package {Adb.Quote(package)}", call).Text();
        if (!dump.Contains($"Package [{package}]", StringComparison.Ordinal))
        {
            throw new DriverFailureException(
                Adb.Said(
                    call,
                    $"Android did not say which permissions of {package} are denied for good",
                    AndroidBackend.Lines(dump).FirstOrDefault() ?? ""
                )
            );
        }

        if (Control.DeniedForGood(dump, user).FirstOrDefault(permissions.Contains) is { } permission)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported(
                        $"{call.Label}: {permission} was denied for good, which Android forgets on command only from version 13 on"
                    )
                    .WithHint("clear the app's data, which resets its permissions too")
            );
        }
    }

    private void ChangeOne(string package, string permission, PermissionState state, bool skipFixed, Call call)
    {
        var user = User(call);
        var verb = state == PermissionState.Grant ? "grant" : "revoke";
        var answer = _device.Cmd(["package", verb, "--user", user, package, permission], call);
        if (skipFixed && Control.Fixed.Any(reason => answer.Contains(reason, StringComparison.Ordinal)))
        {
            return;
        }

        if (Control.IsComplaint(answer))
        {
            throw new DriverFailureException(Adb.Said(call, $"Android did not {verb} {permission}", answer));
        }

        // Android asks again only once it forgot that the user was asked, and stops asking once the user said no for good.
        // Before Android 13 there is no command that says either.
        if (Hello.Sdk < 33 || state == PermissionState.Grant)
        {
            return;
        }

        var flags = state == PermissionState.Reset ? "clear-permission-flags" : "set-permission-flags";
        try
        {
            Silent(["package", flags, "--user", user, package, permission, "user-set", "user-fixed"], call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    // Radios, looks, and place

    public void SwitchWifi(bool enabled, Call call)
    {
        if (Hello.Sdk < 30)
        {
            var output = _device.ShellChange($"svc wifi {(enabled ? "enable" : "disable")}", call);
            if (output.Code != 0)
            {
                throw new DriverFailureException(Adb.Said(call, "Android did not switch Wi-Fi", output.Text()));
            }

            return;
        }

        Silent(["wifi", "set-wifi-enabled", enabled ? "enabled" : "disabled"], call);
        AndroidBackend.Confirm(call, Control.Shows, Control.Poll, Control.DidNotFollow("Wi-Fi", call), () =>
            WifiIsEnabled(call) == enabled
        );
    }

    private bool WifiIsEnabled(Call call)
    {
        var status = _device.Ask(["wifi", "status"], call);
        var enabled = status.Contains("Wifi is enabled", StringComparison.Ordinal);
        var disabled = status.Contains("Wifi is disabled", StringComparison.Ordinal);
        return enabled != disabled
            ? enabled
            : throw new DriverFailureException(Adb.Said(call, "Android did not say whether Wi-Fi is on", status));
    }

    [SlopwatchSuppress("SW003", "As upstream: whether Wi-Fi follows airplane mode is checked right after")]
    public void SwitchAirplaneMode(bool enabled, Call call)
    {
        if (Hello.Sdk < 30)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: airplane mode takes Android 11 or later")
            );
        }

        if (enabled)
        {
            // Android remembers if Wi-Fi was enabled during an earlier airplane-mode window (`wifi_apm_state=1`)
            // and leaves Wi-Fi connected on later toggles; clearing it ensures airplane mode cuts both radios.
            try
            {
                _device.Cmd(["settings", "put", "secure", "wifi_apm_state", "0"], call);
            }
            catch (DriverFailureException)
            {
                // Whether Wi-Fi follows is looked at below.
            }
        }

        Silent(["connectivity", "airplane-mode", enabled ? "enable" : "disable"], call);
        var wanted = enabled ? "1" : "0";
        AndroidBackend.Confirm(call, Control.Shows, Control.Poll, Control.DidNotFollow("airplane mode", call), () =>
            _device.Ask(["settings", "get", "global", "airplane_mode_on"], call) == wanted
        );
        try
        {
            if (enabled)
            {
                CutWifi(call);
            }
            else
            {
                GiveBackWifi(call);
            }
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>
    /// Makes sure that Wi-Fi is off in airplane mode. Android turns it on again afterwards only when it turned it off itself,
    /// so this does it only when Android does not.
    /// </summary>
    private void CutWifi(Call call)
    {
        if (call.Until(Control.WifiFollows, Control.Poll, () => WifiIsEnabled(call) ? null : "") is not null)
        {
            return;
        }

        // Before the switch, whose answer may get lost.
        _airplaneDisabledWifi = true;
        SwitchWifi(false, call);
    }

    /// <summary>Turns Wi-Fi on again when airplane mode did not turn it off by itself.</summary>
    public void GiveBackWifi(Call call)
    {
        if (_airplaneDisabledWifi)
        {
            SwitchWifi(true, call);
            _airplaneDisabledWifi = false;
        }
    }

    public void SwitchAppearance(Appearance appearance, Call call)
    {
        var mode = appearance == Appearance.Dark ? "yes" : "no";
        var answer = _device.Cmd(["uimode", "night", mode], call);
        if (!answer.Contains($"Night mode: {mode}", StringComparison.Ordinal))
        {
            throw new DriverFailureException(Adb.Said(call, "Android did not change its appearance", answer));
        }
    }

    /// <summary>The emulator's console, which listens on the machine the emulator runs on alone.</summary>
    private Console? Console(Call call) =>
        Android.Console.PortOf(_device.Serial) is { } port && _device.Server.IsLocal()
            ? Android.Console.Open(port, call)
            : null;

    private Console RequireConsole(string needs, Call call) =>
        Console(call)
        ?? throw new DriverFailureException(
            DriverFailure.Unsupported($"{call.Label}: {needs} takes an emulator on this machine")
        );

    private void EnableLocation(bool enabled, Call call)
    {
        if (Hello.Sdk >= 30)
        {
            Silent(["location", "set-location-enabled", enabled ? "true" : "false"], call);
        }
        else if (Hello.Sdk == 29)
        {
            PutSetting("secure", "location_mode", enabled ? "3" : "0", call);
        }
        else
        {
            // Android 9 goes by its providers, each of which is added or removed by itself.
            PutSetting("secure", "location_providers_allowed", enabled ? "+gps,+network" : "-gps,-network", call);
        }
    }

    public void Place(LocationParams @params, Call call)
    {
        var (latitude, longitude) = (@params.Latitude, @params.Longitude);
        if (!(latitude is >= -90.0 and <= 90.0) || !(longitude is >= -180.0 and <= 180.0))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument(
                    $"{call.Label}: no place on Earth is at {Android.Console.Display(latitude)}, {Android.Console.Display(longitude)}"
                )
            );
        }

        using var console = Console(call);
        if (console is null)
        {
            PlaceByProvider(latitude, longitude, call);
            return;
        }

        WithLocation(call, (_, starts) =>
        {
            console.SetLocation(latitude, longitude, call);
            if (starts)
            {
                call.Wait(Control.GpsStarts);
                console.SetLocation(latitude, longitude, call);
            }
        });
    }

    /// <summary>Stands in for the providers of a phone, which has no console.</summary>
    [SlopwatchSuppress("SW003", "As upstream: the first failure is rethrown, and what stays is taken back later")]
    public void PlaceByProvider(double latitude, double longitude, Call call)
    {
        if (Hello.Sdk < 31)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: a phone takes a location from Android 12 on")
            );
        }

        WithLocation(call, (session, _) =>
        {
            try
            {
                var place = $"{Android.Console.Display(latitude)},{Android.Console.Display(longitude)}";
                session.StandIn.Report(session._device, place, call);
            }
            catch (DriverFailureException)
            {
                // Half a stand-in would leave the phone with no place at all.
                try
                {
                    session.StopStandingIn(call.Cleanup(AndroidBackend.Cleanup));
                }
                catch (DriverFailureException)
                {
                    // What stays is taken back the next time.
                }

                throw;
            }
        });
    }

    /// <summary>
    /// Turns location on for a place that <paramref name="setUp"/> gives the device. It stays on with the place, and goes off
    /// again when there is none and it was off before. <paramref name="setUp"/> learns whether it only starts now.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "As upstream: the first failure is rethrown, and the location goes off with the session"
    )]
    private void WithLocation(Call call, Action<AndroidSession, bool> setUp)
    {
        var off = !LocationIsEnabled(call);
        _locationWasOff |= off;
        var placed = false;
        try
        {
            if (off)
            {
                EnableLocation(true, call);
            }

            try
            {
                setUp(this, off);
            }
            catch (DriverFailureException failure)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            placed = true;
            _locationWasOff = false;
        }
        finally
        {
            if (!placed)
            {
                try
                {
                    GiveBackLocation(call.Cleanup(AndroidBackend.Cleanup));
                }
                catch (DriverFailureException)
                {
                    // It goes off at the end of the session.
                }
            }
        }
    }

    private bool LocationIsEnabled(Call call)
    {
        if (Hello.Sdk < 29)
        {
            var allowed = _device.Ask(["settings", "get", "secure", "location_providers_allowed"], call);
            return allowed.Split(',').Any(provider => provider is "gps" or "network");
        }

        if (Hello.Sdk < 31)
        {
            return _device.Ask(["settings", "get", "secure", "location_mode"], call) is not ("0" or "null");
        }

        var answer = _device.Ask(["location", "is-location-enabled"], call);
        return answer switch
        {
            "true" => true,
            "false" => false,
            _ => throw new DriverFailureException(Adb.Said(call, "Android did not say whether location is on", answer)),
        };
    }

    /// <summary>Turns location off when a place that could not be set up turned it on.</summary>
    public void GiveBackLocation(Call call)
    {
        if (_locationWasOff)
        {
            EnableLocation(false, call);
            _locationWasOff = false;
        }
    }

    /// <summary>Gives a phone its own location back.</summary>
    public void StopStandingIn(Call call) => StandIn.End(_device, call);

    [SlopwatchSuppress("SW003", "As upstream: an earlier failure is the one that is told")]
    public void ForgetPlace(Call call)
    {
        DriverFailureException? ended = null;
        try
        {
            StopStandingIn(call);
        }
        catch (DriverFailureException failure)
        {
            ended = new DriverFailureException(failure.Failure.AsDelivered());
        }

        _locationWasOff = true;
        try
        {
            GiveBackLocation(call);
        }
        catch (DriverFailureException) when (ended is not null)
        {
            // The first failure is told.
        }

        if (ended is not null)
        {
            throw ended;
        }
    }

    public LocaleChange ChangeLocale(string? locale, Call call)
    {
        string? Read() => new Reader(Agent.Request(Operation.ReadLocale, new Arguments(), call)).Text();

        // Every language of the device, in order, since only all of them put it back as it was.
        var previous = Read();
        static bool IsSet(string? now, string wanted) =>
            now is not null
            && (now == wanted || (!wanted.Contains(',', StringComparison.Ordinal) && now.Split(',')[0] == wanted));

        var wanted = locale ?? Hello.FactoryLocale ?? "en-US";
        if (!IsSet(previous, wanted))
        {
            // Arm rollback before dispatch so a lost write reply cannot lose the device's original language list.
            _localeToRestore ??= previous;
            try
            {
                Agent.Request(Operation.WriteLocale, new Arguments().Text(wanted), call);
                AndroidBackend.Confirm(
                    call,
                    Control.Shows,
                    Control.Poll,
                    Control.DidNotFollow("the locale", call),
                    () => IsSet(Read(), wanted)
                );
            }
            catch (DriverFailureException failure)
            {
                try
                {
                    RestoreLocale(call.Cleanup(AndroidBackend.Cleanup));
                }
                catch (DriverFailureException rollback)
                {
                    throw new DriverFailureException(
                        failure.Failure.WithHint(
                            $"restoring the previous locale also failed: {rollback.Failure.Message}"
                        )
                    );
                }

                throw;
            }

            _localeToRestore = null;
        }

        return new LocaleChange { Previous = previous };
    }

    public void RestoreLocale(Call call)
    {
        if (_localeToRestore is not { } previous)
        {
            return;
        }

        Agent.Request(Operation.WriteLocale, new Arguments().Text(previous), call);
        _localeToRestore = null;
    }

    public void Turn(Orientation orientation, Call call)
    {
        ReadTree(call);
        var rotation = Geometry.RotationFor(orientation).ToString(CultureInfo.InvariantCulture);
        if (Hello.Sdk >= 30)
        {
            // Android 12 gave the command its shorter name.
            var command = Hello.Sdk >= 31 ? "user-rotation" : "set-user-rotation";
            Silent(["window", command, "lock", rotation], call);
        }
        else
        {
            PutSetting("system", "accelerometer_rotation", "0", call);
            try
            {
                PutSetting("system", "user_rotation", rotation, call);
            }
            catch (DriverFailureException failure)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }
        }

        // An app may keep to one orientation, so a screen that does not turn is no failure.
        try
        {
            call.Until(Control.TakesEffect, Control.Poll, () =>
            {
                ReadTree(call);
                return Geometry.Orientation() == orientation ? "" : null;
            });
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    // Emulator sensors

    public void ShakeDevice(Call call)
    {
        if (IsTv())
        {
            throw new DriverFailureException(DriverFailure.Unsupported($"{call.Label}: a TV has no accelerometer"));
        }

        using var console = RequireConsole("a shake", call);
        console.Shake(call);
    }

    public void AnswerBiometric(BiometricParams @params, Call call)
    {
        if (@params.Sensor != BiometricSensor.Fingerprint)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: Android simulates a fingerprint alone")
            );
        }

        var known = @params.Result == BiometricMatch.Match;
        using var console = RequireConsole("a fingerprint", call);
        console.TouchFingerprint(known, call);
    }

    public void SetFold(FoldPose pose, Call call)
    {
        using var console = RequireConsole("a fold", call);
        var (posture, state) = pose switch
        {
            FoldPose.Closed => (Posture.Closed, "CLOSED"),
            FoldPose.HalfOpen => (Posture.HalfOpened, "HALF_OPENED"),
            _ => (Posture.Opened, "OPENED"),
        };
        var states = _device.Ask(["device_state", "print-states"], call);
        var id = Control.DeviceState(states, state);
        if (id is null || !console.HasHinge(call))
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported($"{call.Label}: {Info.Name} does not fold that way")
                    .WithHint("use an emulator with a foldable profile")
            );
        }

        DisplaySwitched = true;
        try
        {
            console.SetPosture(posture, call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }

        var missing = DriverFailure.Engine($"{call.Label}: the emulator did not reach {state}");
        AndroidBackend.Confirm(call, Control.Folds, Control.Poll, missing, () =>
        {
            var shown = _device.Ask(["device_state", "print-state"], call);
            var digits = string.Concat(
                shown.SkipWhile(character => !char.IsAsciiDigit(character)).TakeWhile(char.IsAsciiDigit)
            );
            return digits.Length > 0 && digits == id;
        });
        // The display that comes on can start at the lock screen.
        var (gap, looks) = pose == FoldPose.Closed ? (Control.ClearLookGap, Control.ClearLooks) : (Control.Poll, 1u);
        uint clear = 0;
        try
        {
            var opened = call.Until(Control.TakesEffect, gap, () =>
            {
                clear = DismissLock(call) ? clear + 1 : 0;
                return clear == looks ? "" : null;
            });
            if (opened is null)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the emulator reached {state}, but its screen is still locked")
                );
            }
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    // Lock

    public LockState LockState(Call call)
    {
        var answer = Agent.Request(Operation.LockState, new Arguments(), call);
        return new Reader(answer).LockState();
    }

    private void RefuseTvLock(Call call)
    {
        if (IsTv())
        {
            throw new DriverFailureException(DriverFailure.Unsupported($"{call.Label}: a TV has no lock screen"));
        }
    }

    public void LockScreen(Call call)
    {
        RefuseTvLock(call);
        if (LockState(call).Locked)
        {
            return;
        }

        var user = User(call);
        if (_device.Ask(["lock_settings", "get-disabled", "--user", user], call) == "true")
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported($"{call.Label}: the device's screen lock is set to None, so nothing locks it")
                    .WithHint("set the screen lock to Swipe in Settings > Security")
            );
        }

        Agent.Key(Keycode.Sleep, 0, call);
        // A lock with a credential may wait for its "lock after screen timeout" first, up to a minute.
        var waiting = TimeSpan.FromSeconds(65);
        var missing = DriverFailure.Engine(
            $"{call.Label}: the display is off, but Android still reports the screen unlocked"
        );
        AndroidBackend.Confirm(call, waiting, Control.Poll, missing, () => LockState(call).Locked);
    }

    private void Wake(Call call)
    {
        Agent.Key(Keycode.Wakeup, 0, call);
        try
        {
            _device.Cmd(["window", "dismiss-keyguard"], call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>
    /// Whether the screen is on and unlocked. Android drops a dismissal that comes while the display still turns on, so each
    /// look that finds the lock sends another.
    /// </summary>
    private bool DismissLock(Call call)
    {
        var state = LockState(call);
        if (state.Locked && !state.Credential)
        {
            Wake(call);
        }

        return state.Awake && !state.Locked;
    }

    public void UnlockScreen(Call call)
    {
        RefuseTvLock(call);
        var state = LockState(call);
        if (state.Locked && state.Credential)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported($"{call.Label}: the screen lock asks for a PIN, a pattern, or a password")
                    .WithHint("unlock the device by hand, or set its screen lock to Swipe")
            );
        }

        if (state.Awake && !state.Locked)
        {
            return;
        }

        Wake(call);
        var missing = DriverFailure.Engine($"{call.Label}: Android still reports the screen locked");
        AndroidBackend.Confirm(call, Control.Shows, Control.Poll, missing, () => DismissLock(call));
    }

    // Clipboard

    public string Clipboard(Call call)
    {
        var answer = Agent.Request(Operation.ReadClipboard, new Arguments(), call);
        return new Reader(answer).Text() ?? "";
    }

    public void Copy(string text, Call call) =>
        Agent.Request(Operation.WriteClipboard, new Arguments().Text(text), call);

    // The status bar of a screenshot

    /// <summary>Shows a fixed time, a full battery, and full signal while <paramref name="capture"/> runs.</summary>
    [SlopwatchSuppress("SW003", "As upstream: an earlier failure is the one that is told")]
    public T WithDemoStatusBar<T>(Call call, Func<AndroidSession, T> capture)
        where T : class
    {
        const string Allowed = "sysui_demo_allowed";
        var before = _device.Ask(["settings", "get", "global", Allowed], call);
        string[][] shows =
        [
            ["clock", "-e", "hhmm", "0941"],
            ["battery", "-e", "level", "100", "-e", "plugged", "false"],
            ["network", "-e", "wifi", "show", "-e", "level", "4", "-e", "fully", "true"],
            ["notifications", "-e", "visible", "false"],
        ];
        T? captured = null;
        ExceptionDispatchInfo? failed = null;
        try
        {
            PutSetting("global", Allowed, "1", call);
            foreach (var show in shows)
            {
                Demo(show, call);
            }

            _changedAt = Call.Now;
            WaitStill(new SettleParams { QuietMs = 100, TimeoutMs = 1000 }, call);
            captured = capture(this);
        }
        catch (DriverFailureException failure)
        {
            failed = ExceptionDispatchInfo.Capture(failure);
        }

        // The device gets its own status bar back even when the call gave up, and the setting even when the exit hangs.
        DriverFailureException? left = null;
        try
        {
            Demo(["exit"], call.Cleanup(Control.TakesEffect));
        }
        catch (DriverFailureException failure)
        {
            left = failure;
        }

        try
        {
            PutSetting("global", Allowed, before == "null" ? null : before, call.Cleanup(Control.TakesEffect));
        }
        catch (DriverFailureException) when (failed is not null || left is not null)
        {
            // An earlier failure is told.
        }

        failed?.Throw();
        return left is null ? captured! : throw left;
    }

    private void Demo(IReadOnlyList<string> command, Call call) =>
        _device.Cmd(["activity", "broadcast", "-a", "com.android.systemui.demo", "-e", "command", .. command], call);
}

/// <summary>
/// What reports a place instead of a phone's own sensors. Each part is noted before it is set up, so that one that failed, or
/// whose answer was lost, is taken back as well.
/// </summary>
internal sealed class StandIn : IDisposable
{
    private readonly List<string> _providers = [];

    /// <summary>What the shell could do before it was let stand in for a provider.</summary>
    private string? _allowed;

    private Reporter? _reporter;

    /// <summary>What is still to be taken back.</summary>
    internal (bool Allowed, IReadOnlyList<string> Providers) Left() => (_allowed is not null, _providers);

    public void Report(Device device, string place, Call call)
    {
        _allowed ??= Control.MockLocationMode(
            device.Ask(["appops", "get", "com.android.shell", "android:mock_location"], call)
        );
        Control.Silent(device, ["appops", "set", "com.android.shell", "android:mock_location", "allow"], call);
        foreach (var provider in Control.Providers)
        {
            if (_reporter is null)
            {
                if (!_providers.Contains(provider))
                {
                    _providers.Add(provider);
                }

                Control.Silent(device, ["location", "providers", "add-test-provider", provider], call);
                Control.Silent(device, ["location", "providers", "set-test-provider-enabled", provider, "true"], call);
            }
        }

        StopReporter(device, call);
        foreach (var provider in Control.Providers)
        {
            Control.Silent(
                device,
                ["location", "providers", "set-test-provider-location", provider, "--location", place],
                call
            );
        }

        _reporter = Reporter.Start(device, place, call);
    }

    private void StopReporter(Device device, Call call)
    {
        if (_reporter is not null)
        {
            _reporter.End(device, call);
            _reporter.Dispose();
            _reporter = null;
        }
    }

    /// <summary>Takes back every part it can, and keeps the others for the next time.</summary>
    public void End(Device device, Call call)
    {
        DriverFailureException? ended = null;
        try
        {
            StopReporter(device, call);
        }
        catch (DriverFailureException failure)
        {
            ended = failure;
        }

        bool TakeBack(IReadOnlyList<string> command)
        {
            try
            {
                Control.Silent(device, command, call);
                return true;
            }
            catch (DriverFailureException failure)
            {
                ended ??= failure;
                return false;
            }
        }

        foreach (var provider in _providers.ToList())
        {
            if (TakeBack(["location", "providers", "remove-test-provider", provider]))
            {
                _providers.Remove(provider);
            }
        }

        if (_allowed is { } before && TakeBack(["appops", "set", "com.android.shell", "android:mock_location", before]))
        {
            _allowed = null;
        }

        if (ended is not null)
        {
            ExceptionDispatchInfo.Throw(ended);
        }
    }

    public void Dispose()
    {
        _reporter?.Dispose();
        _reporter = null;
    }
}

/// <summary>
/// Reports a phone's place once a second, as its GPS does. An app that asks where it is waits for a report newer than its
/// question.
/// </summary>
internal sealed class Reporter : IDisposable
{
    private readonly string _pid;

    /// <summary>The loop ends when this closes, however this process ends.</summary>
    private readonly Shell _reporter;

    private Reporter(string pid, Shell reporter)
    {
        _pid = pid;
        _reporter = reporter;
    }

    public static Reporter Start(Device device, string place, Call call)
    {
        var report =
            $"for provider in {string.Join(' ', Control.Providers)}; do cmd location providers set-test-provider-location $provider --location {place}; done";
        var reporter = device.Start($"echo e2e-pid=$$; while echo; do {report}; sleep 1; done", call);
        try
        {
            return new Reporter(reporter.LineAfter("e2e-pid=", call), reporter);
        }
        catch
        {
            reporter.Dispose();
            throw;
        }
    }

    public void End(Device device, Call call) => device.Shell($"kill {_pid}", call);

    public void Dispose() => _reporter.Dispose();
}
