// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// Starting and ending the app of an instance, and what is installed there. Upstream's `android/apksim/launch.rs`.

[UnsupportedOSPlatform("windows")]
internal sealed partial class ApksimSession
{
    private static readonly TimeSpan LaunchPoll = TimeSpan.FromMilliseconds(8);

    /// <summary>The options of <c>am start</c> that the CLI takes too, each with a name and a value after it.</summary>
    private static readonly string[] s_extras = ["-e", "--es", "--ez", "--ei", "--ef"];

    internal static void CheckExtras(IReadOnlyList<string> arguments, Call call)
    {
        if (arguments.Chunk(3).All(extra => extra.Length == 3 && s_extras.Contains(extra[0], StringComparer.Ordinal)))
        {
            return;
        }

        throw new DriverFailureException(
            DriverFailure
                .Unsupported($"{call.Label}: apksim takes no launch arguments but extras")
                .WithHint("write each as `--es`, `--ez`, `--ei`, or `--ef`, then its name, then its value")
        );
    }

    /// <summary>The app whose activity is in front, from <c>dumpsys activity activities</c>.</summary>
    internal static string? Resumed(string activities)
    {
        const string Mark = "mResumedActivity: ActivityRecord{";
        var line = AndroidBackend
            .Lines(activities)
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith(Mark, StringComparison.Ordinal));
        var activity = line
            ?[Mark.Length..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(word => word.Contains('/', StringComparison.Ordinal));
        return activity is null ? null : ViewTree.PackageIn(activity);
    }

    /// <summary>Whether the activity in front has nothing left to do for its start.</summary>
    internal static bool IsIdle(string activities) =>
        AndroidBackend
            .Lines(activities)
            .Any(line =>
                line.Contains("idle=true", StringComparison.Ordinal)
                && line.Contains("topResumed=true", StringComparison.Ordinal)
            );

    /// <summary>The app in front, or null when none runs.</summary>
    private ForegroundAppInfo? Front(Call call)
    {
        string activities;
        try
        {
            activities = _control.ReadText("dumpsys activity activities", call);
        }
        catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.AppNotOpen)
        {
            return null;
        }

        return Resumed(activities) is { } package ? About(package) : null;
    }

    private ForegroundAppInfo About(string package) =>
        new() { BundleId = package, Name = _appNames.GetValueOrDefault(package) };

    /// <summary>Runs <paramref name="act"/>, whose failure is delivered when something already changed. .NET-only: upstream's <c>map_err</c>.</summary>
    private static T After<T>(bool changed, Func<T> act)
    {
        try
        {
            return act();
        }
        catch (DriverFailureException failure) when (changed)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    private static void After(bool changed, Action act) => After(changed, () =>
        {
            act();
            return true;
        });

    private ForegroundAppInfo LaunchApp(AppOpenParams parameters, Call call)
    {
        if (parameters.Environment.Count > 0)
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported(
                    $"{call.Label}: Android starts an app with no environment of its own; pass launch arguments"
                )
            );
        }

        CheckExtras(parameters.Arguments, call);
        var front = Front(call)?.BundleId;
        var package = parameters.BundleId
            ?? (parameters.Url is not null ? front : null)
            ?? throw new DriverFailureException(
                DriverFailure.InvalidArgument(
                    $"{call.Label}: no app runs in the apksim instance, so name the one to open"
                )
            );
        var directory = _instance.RequireApp(package, call);
        if (!parameters.Relaunch && front == package)
        {
            if (parameters.Url is { } url)
            {
                SendLink(package, url, parameters.Arguments, call);
            }
            else if (parameters.Arguments.Count > 0)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Unsupported($"{call.Label}: a running app takes no launch arguments")
                        .WithHint("relaunch the app to start it with them")
                );
            }

            return About(package);
        }

        var cli = Cli.Find(call);
        try
        {
            Libs.Unpack(directory, call);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine(
                    $"{call.Label}: could not unpack the native libraries of {package}: {error.Message}"
                )
            );
        }

        var ended = Stop(call);
        After(ended, () => Start(cli, package, parameters, call));
        return About(package);
    }

    /// <summary>Starts the app in an engine of this session's own. One that does not come up is ended again.</summary>
    private void Start(Cli cli, string package, AppOpenParams parameters, Call call)
    {
        _lastReport = _instance.LastReport();
        // The app opens on the link alone, not on its first screen and then on the link.
        var (options, extras) = parameters.Url is not null
            ? (["--no-activity"], [])
            : ((IReadOnlyList<string>)[], parameters.Arguments);
        Engine = cli.Start(package, options, extras, _instance, call);
        try
        {
            WaitUntilUp(package, parameters, call);
        }
        catch (DriverFailureException failure)
        {
            Engine.Dispose();
            Engine = null;
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: an app that is not up yet is asked again")]
    private void WaitUntilUp(string package, AppOpenParams parameters, Call call)
    {
        var (answers, hasSettings, link) = (false, false, parameters.Url);
        while (true)
        {
            if (Engine is null || Engine.HasEnded())
            {
                throw new DriverFailureException(Crashed(package, call));
            }

            answers = answers || _control.Answers(call);
            // An engine that just came up refuses most of what it is asked, until the app in it is there.
            var isUp = false;
            if (answers)
            {
                try
                {
                    isUp = IsUp(package, call);
                }
                catch (DriverFailureException)
                {
                    // Not yet.
                }
            }

            if (answers && !hasSettings)
            {
                try
                {
                    RestoreSettings(call);
                    hasSettings = true;
                }
                catch (DriverFailureException) when (!isUp)
                {
                    // Not yet.
                }

                if (hasSettings)
                {
                    // A turn starts the activity anew.
                    continue;
                }
            }

            if (link is not null && hasSettings)
            {
                try
                {
                    SendLink(package, link, parameters.Arguments, call);
                    link = null;
                    continue;
                }
                catch (DriverFailureException failure)
                    when (failure.Failure is { Code: DriverErrorCode.AppNotOpen, Delivered: false })
                {
                    // Not yet.
                }
            }
            else if (link is null && hasSettings && isUp)
            {
                return;
            }

            try
            {
                call.Wait(LaunchPoll);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
            {
                throw new DriverFailureException(
                    new DriverFailure(
                        DriverErrorCode.Timeout,
                        $"{call.Label}: {package} did not show its first screen in time"
                    )
                );
            }
        }
    }

    private bool IsUp(string package, Call call)
    {
        var windows = ViewTree.Listed(_control.Read("windows", call), call);
        return windows.Any(window => window.IsUp(package))
            && IsIdle(_control.ReadText("dumpsys activity activities", call));
    }

    private DriverFailure Crashed(string package, Call call)
    {
        if (_instance.LastReport() == _lastReport)
        {
            return DriverFailure
                .Engine($"{call.Label}: apksim ended before {package} came up, and left no crash report")
                .WithHint(
                    $"see what it says with `ANDROID_CLI_APKSIM=1 android apksim -- run {package} --instance {_instance.Name}`"
                );
        }

        var reason = _instance.CrashReason() ?? "the report gives no reason";
        return DriverFailure
            .Engine($"{call.Label}: {package} crashed as it started: {reason}")
            .WithHint(
                $"the report is {_instance.CrashReport()}; an app that runs on an emulator can still crash in apksim"
            );
    }

    private void SendLink(string package, string url, IReadOnlyList<string> extras, Call call)
    {
        // With no package named, a link the app does not take opens in the browser of this machine.
        string[] words =
        [
            "start",
            "-W",
            "-a",
            "android.intent.action.VIEW",
            "-c",
            "android.intent.category.BROWSABLE",
            "-d",
            url,
            "-p",
            package,
            .. extras,
        ];
        var command = $"am [{string.Join(',', words.Select(Posix.Json))}]";
        _control.Deliver(
            command,
            () =>
                DriverFailure
                    .Engine($"{call.Label}: {package} has no screen that takes the link")
                    .WithHint("check the app's intent filters"),
            call
        );
    }

    /// <summary>Ends the app that runs, whoever started it. True when one did. A call that is over by now leaves it running.</summary>
    internal bool Stop(Call call)
    {
        call.Check();
        var own = Engine is not null;
        if (Engine is { } engine)
        {
            Engine = null;
            engine.Stop(_instance, call);
        }

        var other = _control.Listens();
        if (other)
        {
            Cli.Quit(_instance, call);
        }

        Secrets = new Secrets();
        _frames = null;
        return own || other;
    }

    private void StopApp(string package, Call call)
    {
        var front = Front(call);
        // One with no activity in front is about to end, or hangs.
        if (front is null || front.BundleId == package)
        {
            Stop(call);
        }
    }

    private InstalledAppInfo Install(AppInstallParams parameters, Call call)
    {
        if (!parameters.Path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument(
                    $"{call.Label}: {parameters.Path} is no APK, which is all that apksim installs"
                )
            );
        }

        try
        {
            using var file = File.OpenRead(parameters.Path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: could not read {parameters.Path}: {error.Message}")
            );
        }

        var cli = Cli.Find(call);
        // The installer waits for a running app, and does not say so.
        var stopped = Stop(call);
        var old = parameters.Reinstall && parameters.BundleId is { } id && _instance.App(id) is not null ? id : null;
        var changed = stopped || old is not null;
        if (old is not null)
        {
            After(stopped, () => cli.Uninstall(old, _instance, call));
        }

        var package = After(changed, () => cli.Install(parameters.Path, _instance, call));
        if (parameters.Reinstall && old is null)
        {
            After(true, () => Wipe(package, call));
        }

        var apps = After(true, () => InstalledApps(call));
        return apps.FirstOrDefault(app => app.BundleId == package)
            ?? new InstalledAppInfo { BundleId = package, System = false };
    }

    private bool RemoveApp(string package, Call call)
    {
        if (_instance.App(package) is null)
        {
            return false;
        }

        var cli = Cli.Find(call);
        var stopped = Stop(call);
        After(stopped, () => cli.Uninstall(package, _instance, call));
        return true;
    }

    private List<InstalledAppInfo> InstalledApps(Call call)
    {
        // The CLI creates the instance it is asked about.
        if (!Directory.Exists(_instance.Directory))
        {
            return [];
        }

        var apps = Cli.Find(call).List(_instance, call);
        _appNames = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var app in apps)
        {
            _appNames[app.BundleId] = app.Name;
        }

        return apps;
    }

    /// <summary>A call that ended while its app was stopped or installed deletes nothing.</summary>
    private void Wipe(string package, Call call)
    {
        call.Check();
        try
        {
            _instance.ClearData(package);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: could not clear the data of {package}: {error.Message}")
            );
        }
    }

    private void ClearData(string package, Call call)
    {
        _instance.RequireApp(package, call);
        StopApp(package, call);
        After(true, () => Wipe(package, call));
    }
}
