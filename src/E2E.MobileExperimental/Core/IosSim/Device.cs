// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using E2E.MobileExperimental.Core.IosXctest;

namespace E2E.MobileExperimental.Core.IosSim;

// CoreSimulator, in process: the simulators of this Mac, their apps, and their settings. Upstream's `ios_sim/device.rs`.
//
// It is the framework `simctl` calls, so every method here does what the `simctl` command of its name does, without the
// 100 ms and more that a new process costs.

/// <summary>The default device set: what Xcode's Devices window and <c>simctl list</c> show.</summary>
internal sealed class Simulators
{
    private const string CoreSimulator = "/Library/Developer/PrivateFrameworks/CoreSimulator.framework/CoreSimulator";

    private readonly Id _set;

    private Simulators(Id set) => _set = set;

    public static Simulators Connect()
    {
        try
        {
            ObjC.Load(CoreSimulator);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(
                failure.Failure.WithHint("install Xcode, open it once, and let it install its components")
            );
        }

        try
        {
            return ObjC.Guard("CoreSimulator", () =>
            {
                var type = ObjC.Class("SimServiceContext");
                var directory = ObjC.Ns(Tool.DeveloperDir());
                var slot = Marshal.AllocHGlobal(nint.Size);
                try
                {
                    Marshal.WriteIntPtr(slot, 0);
                    var context = ObjC.SomeOr(
                        ObjC.Send(type, "sharedServiceContextForDeveloperDir:error:", directory, slot).Id,
                        "CoreSimulator could not start",
                        Id.Retain(Marshal.ReadIntPtr(slot))
                    );
                    var (set, error) = ObjC.SendError(context, "defaultDeviceSetWithError:");
                    return new Simulators(ObjC.SomeOr(set.Id, "CoreSimulator could not list its devices", error));
                }
                finally
                {
                    Marshal.FreeHGlobal(slot);
                }
            });
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(
                failure.Failure.WithHint("check `xcode-select -p`, and that `xcrun simctl list devices` works")
            );
        }
    }

    /// <summary>The iPhones, iPads, and Apple TVs whose runtime is installed.</summary>
    public IReadOnlyList<Device> Devices() =>
        ObjC.Guard("listing the simulators", () =>
            ObjC.Items(ObjC.Send(_set, "availableDevices").Id)
                .Select(device => new Device(device))
                .Where(device => device.Family() is not null)
                .ToList()
        );

    public Device Find(string udid) =>
        Devices().FirstOrDefault(device => device.Udid().Equals(udid, StringComparison.OrdinalIgnoreCase))
        ?? throw new DriverFailureException(
            DriverFailure
                .InvalidConfig($"no iOS simulator has the id {udid}")
                .WithHint("list the simulators with `xcrun simctl list devices available`")
        );
}

/// <summary>The families this backend drives.</summary>
internal enum Family
{
    Phone,
    Pad,
    Tv,
}

/// <summary>An installed app, and where its files are on this Mac.</summary>
internal sealed record App(InstalledAppInfo Info, string? Data, IReadOnlyList<string> Groups);

internal sealed class Device
{
    /// <summary>How often a wait looks for a cancel, and a poll at the device.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(25);

    /// <summary>How long a service that was ended takes to start again.</summary>
    public static readonly TimeSpan ServiceStarts = TimeSpan.FromMilliseconds(300);

    private const ulong Shutdown = 1;
    private const ulong Booted = 3;

    /// <summary>Holds SpringBoard's process id once it took over the screen.</summary>
    private const string HomeScreenUp = "com.apple.springboard.finishedstartup";

    private const string Defaults = "usr/bin/defaults";

    /// <summary>The settings all apps share, as <c>defaults</c> names them.</summary>
    private const string GlobalDomain = "-g";

    private const string KeyboardsKey = "AppleKeyboards";

    /// <summary>Set once the list of <see cref="KeyboardsKey"/> is all there is. Without it the keyboards of the languages come before those of the list.</summary>
    private const string KeyboardsExpandedKey = "AppleKeyboardsExpanded";

    private const string KeyboardsChanged = "AppleKeyboardsPreferencesChangedNotification";

    private const string Accessible = "ApplicationAccessibilityEnabled";
    private const string Automated = "AutomationEnabled";

    private const uint RotationSize = 0x6c;

    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    /// <summary>What the container manager keeps in a container, not the app.</summary>
    private static readonly string[] s_keptInContainer =
    [
        ".com.apple.mobile_container_manager.metadata.plist",
        "SystemData",
    ];

    public Device(Id value) => Object = value;

    public Id Object { get; }

    public string Udid() =>
        ObjC.Guarded(() => ObjC.Send(Object, "UDID").Id is { } udid ? ObjC.StringOf(udid, "UUIDString") : null)
        ?? string.Empty;

    public string Name() => ObjC.StringOf(Object, "name") ?? string.Empty;

    public string? OsVersion() => Runtime() is { } runtime ? ObjC.StringOf(runtime, "versionString") : null;

    /// <summary>Such as <c>iOS 27.0 (24A434)</c>.</summary>
    public string RuntimeName()
    {
        if (Runtime() is not { } runtime)
        {
            return "no runtime";
        }

        return $"{ObjC.StringOf(runtime, "name")} ({ObjC.StringOf(runtime, "buildVersionString")})";
    }

    /// <summary>What the system asks before a link leaves for another app, in every language it knows.</summary>
    [SlopwatchSuppress("SW003", "As upstream: languages that cannot be read leave the English texts")]
    public IReadOnlyList<LinkPrompt> LinkPrompts()
    {
        var prompts = new List<LinkPrompt>();
        if (RuntimeRoot() is { } root)
        {
            var framework = Path.Combine(root, "System/Library/Frameworks/CoreServices.framework");
            try
            {
                foreach (var language in Directory.EnumerateDirectories(framework))
                {
                    if (LinkPrompt.Read(Path.Combine(language, "SchemeApproval.strings")) is { } prompt)
                    {
                        prompts.Add(prompt);
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The English texts are still there.
            }
        }

        prompts.Add(LinkPrompt.English());
        return prompts;
    }

    public Family? Family()
    {
        if (DeviceType() is not { } kind)
        {
            return null;
        }

        return FamilyOf(ObjC.Guarded<int>(() => ObjC.Send(kind, "productFamilyID").Int));
    }

    /// <summary>The screen held upright: its width and height in points, and the pixels of a point.</summary>
    public (ViewportSize Size, double Scale) Screen() => ObjC.Guard("reading the screen size", () =>
        {
            var kind = DeviceType()
                ?? throw new DriverFailureException(DriverFailure.Engine("the simulator has no device type"));
            var (width, height) = ObjC.Send(kind, "mainScreenSize").Size;
            double scale = ObjC.Send(kind, "mainScreenScale").Float;
            if (scale < 1.0 || width < 1.0 || height < 1.0)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"the simulator reports a screen of {width}x{height} at {scale}"
                        )
                    )
                );
            }

            return (new ViewportSize(width / scale, height / scale), scale);
        });

    public bool IsBooted() => State() == Booted;

    /// <summary>
    /// Names one boot of the device, so a session notices a reboot under it: when it started, in milliseconds. The device
    /// also has a <c>bootSessionUUID</c>, but only in the process that booted it.
    /// </summary>
    public long? BootId()
    {
        if (ObjC.Guarded(() => ObjC.Send(Object, "lastBootedAt").Id) is not { } started)
        {
            return null;
        }

        return (long)(ObjC.Guarded<double>(() => ObjC.Send(started, "timeIntervalSince1970").Double) * 1000.0);
    }

    /// <summary>The process of the home screen, once it is up.</summary>
    public int? HomeScreen() => NotifyState(HomeScreenUp) is var pid and > 0 and <= int.MaxValue ? (int)pid : null;

    public DeviceInfo Info()
    {
        var tv = Family() == IosSim.Family.Tv;
        return new DeviceInfo
        {
            Id = Udid(),
            Name = Name(),
            Platform = Platform.Ios,
            Kind = tv ? DeviceKind.Tv : DeviceKind.Simulator,
            Backend = DeviceBackend.IosSim,
            OsVersion = OsVersion(),
            Booted = IsBooted(),
        };
    }

    /// <summary>Boots the device, or waits out a boot that runs.</summary>
    [SlopwatchSuppress("SW003", "As upstream: another process may boot it, and a session claims its input again")]
    public void Boot(Call call)
    {
        var wasUp = IsBooted();
        // A device that is shutting down boots only once it is down.
        while (State() is not (Shutdown or 2 or Booted))
        {
            call.Wait(Tick);
        }

        if (State() == Shutdown)
        {
            try
            {
                ObjC.Attempt("booting the simulator", Object, "bootWithOptions:error:", ObjC.Dict());
            }
            catch (DriverFailureException) when (State() != Shutdown)
            {
                // Another process booted it in between.
            }
        }

        while (!IsBooted())
        {
            call.Wait(Tick);
        }

        // Input has to be claimed before another tool does, and works as soon as the device takes connections, long before the
        // system finished starting. A device that was up already may be driven by another session.
        if (!wasUp)
        {
            try
            {
                Hid.Connect(this, new AtomicBool(), call);
            }
            catch (DriverFailureException)
            {
                // As upstream: a session claims it again, and says what is wrong.
            }
        }

        while (!FinishedBoot())
        {
            call.Wait(Tick * 4);
        }
    }

    /// <summary>The parts of the device this process can talk to: its displays, its input, its audio.</summary>
    public IReadOnlyList<Id> IoDescriptors() => ObjC.Guard("the simulator's IO ports", () =>
        {
            var io = ObjC.Send(Object, "io").Id
                ?? throw new DriverFailureException(
                    DriverFailure.Engine("the simulator has no IO ports; is it booted?").AsRetryable()
                );
            return ObjC.Items(ObjC.Send(io, "ioPorts").Id)
                .Select(port => ObjC.Send(port, "descriptor").Id)
                .OfType<Id>()
                .ToList();
        });

    /// <summary>The Mach port of a service that runs in the simulator. Each lookup adds a reference to it.</summary>
    public SendRight Lookup(string service) => ObjC.Guard("looking up a simulator service", () =>
        {
            var (reply, error) = ObjC.SendError(Object, "lookup:error:", ObjC.Ns(service));
            return reply.UInt == 0
                ? throw ObjC.Failure($"the simulator has no {service}", error)
                : new SendRight(reply.UInt);
        });

    // Apps.

    public IReadOnlyList<App> Apps() => ObjC.Guard("listing the apps", () =>
        {
            var (reply, error) = ObjC.SendError(Object, "installedAppsWithError:");
            var apps = ObjC.SomeOr(reply.Id, "listing the apps", error);
            var found = new List<App>();
            foreach (var id in ObjC.Items(ObjC.Send(apps, "allKeys").Id))
            {
                if (ObjC.Text(id) is { } bundleId && ObjC.AsDict(ObjC.Send(apps, "objectForKey:", id).Id) is { } info)
                {
                    found.Add(ReadApp(bundleId, info));
                }
            }

            found.Sort((a, b) => string.CompareOrdinal(a.Info.BundleId, b.Info.BundleId));
            return found;
        });

    public App App(string bundleId) => ObjC.Guard("reading an app", () =>
        {
            var (reply, _) = ObjC.SendError(Object, "propertiesOfApplication:error:", ObjC.Ns(bundleId));
            var info = ObjC.AsDict(reply.Id)
                ?? throw new DriverFailureException(
                    new DriverFailure(DriverErrorCode.AppNotInstalled, $"{bundleId} is not installed on {Name()}")
                );
            return ReadApp(bundleId, info);
        });

    public void Install(string bundle) =>
        ObjC.Attempt(
            "installing the app",
            Object,
            "installApplication:withOptions:error:",
            ObjC.FileUrl(bundle),
            ObjC.Dict()
        );

    public void Uninstall(string bundleId) =>
        ObjC.Attempt(
            "uninstalling the app",
            Object,
            "uninstallApplication:withOptions:error:",
            ObjC.Ns(bundleId),
            ObjC.Dict()
        );

    /// <summary>Starts the app, or brings a running one to the front, and answers its process id.</summary>
    public int Launch(
        string bundleId,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        bool relaunch
    ) => ObjC.Guard("launching the app", () =>
        {
            var variables = ObjC.Dict([
                .. environment
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => (pair.Key, ObjC.Ns(pair.Value))),
            ]);
            var options = ObjC.Dict(
                ("arguments", ObjC.Strings(arguments)),
                ("environment", variables),
                ("terminate_running_process", ObjC.Number(relaunch))
            );
            var pid = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                Marshal.WriteInt32(pid, 0);
                var (reply, error) = ObjC.SendError(
                    Object,
                    "launchApplicationWithID:options:pid:error:",
                    ObjC.Ns(bundleId),
                    options,
                    pid
                );
                ObjC.OkOr(reply.Bool, $"launching {bundleId}", error);
                return Marshal.ReadInt32(pid);
            }
            finally
            {
                Marshal.FreeHGlobal(pid);
            }
        });

    /// <summary>Ends the app. One that does not run is left as it is.</summary>
    [SlopwatchSuppress("SW003", "As upstream: an app that does not run is left as it is")]
    public void Terminate(string bundleId)
    {
        try
        {
            ObjC.Attempt("ending the app", Object, "terminateApplicationWithID:error:", ObjC.Ns(bundleId));
        }
        catch (DriverFailureException failure)
            when (failure.Failure.Message.Contains("found nothing to terminate", StringComparison.Ordinal)) { }
    }

    public void OpenUrl(string url)
    {
        var parsed = ObjC.Url(url)
            ?? throw new DriverFailureException(DriverFailure.InvalidArgument($"\"{url}\" is not a URL"));
        try
        {
            ObjC.Attempt("opening the URL", Object, "openURL:error:", parsed);
        }
        // `LSApplicationWorkspaceErrorDomain` 115: no app claims the scheme.
        catch (DriverFailureException failure)
            when (failure.Failure.Message.Contains(
                    "LSApplicationWorkspaceErrorDomain error 115",
                    StringComparison.Ordinal
                )
            )
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidArgument($"no app on {Name()} opens {url}")
                    .WithHint("install the app that handles this kind of link")
            );
        }
    }

    /// <summary>
    /// Runs one of the simulator's own command line tools, such as <c>usr/bin/defaults</c>, and answers what it printed. The
    /// failure of one says what it complained about.
    /// </summary>
    public string RunTool(string tool, IReadOnlyList<string> arguments, Call call)
    {
        try
        {
            return SpawnTool(tool, arguments, call);
        }
        catch (IOException error)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{tool}: {error.Message}"));
        }
    }

    /// <summary>The process of one of the simulator's services, by its label.</summary>
    public int? ServicePid(string label, Call call) =>
        JobPid(job => string.Equals(job, label, StringComparison.Ordinal), call);

    /// <summary>The process of an app, whether or not it is in front.</summary>
    public int? AppPid(string bundleId, Call call)
    {
        var prefix = $"UIKitApplication:{bundleId}[";
        return JobPid(job => job.StartsWith(prefix, StringComparison.Ordinal), call);
    }

    /// <summary>
    /// Ends one of the simulator's services, by its label and the name of its process, and answers whether it did. The system
    /// starts it again when it is needed, which takes it <see cref="ServiceStarts"/>.
    /// </summary>
    public bool EndService(string label, string process, Call call)
    {
        call.Check();
        return ServicePid(label, call) is { } pid && EndProcess(pid, process, call);
    }

    /// <summary>
    /// Empties the app's containers, which must not be running. The files of its preferences go through <c>defaults</c>,
    /// since the simulator's preferences daemon would write its copy back.
    /// </summary>
    [SlopwatchSuppress("SW003", "As upstream: a refused defaults delete is followed by a check of the call")]
    public void ClearData(App app, Call call)
    {
        var data = app.Data
            ?? throw new DriverFailureException(
                DriverFailure.Unsupported($"{app.Info.BundleId} keeps its data where it cannot be cleared")
            );
        foreach (var container in (IEnumerable<string>)[data, .. app.Groups])
        {
            var preferences = Path.Combine(container, "Library/Preferences");
            foreach (var file in Children(preferences))
            {
                if (Path.GetExtension(file) == ".plist")
                {
                    // A file with no keys is refused, and removed with the others.
                    try
                    {
                        RunTool(Defaults, ["delete", file], call);
                    }
                    catch (DriverFailureException)
                    {
                        // The check below tells a call that ended.
                    }

                    call.Check();
                }
            }

            foreach (var entry in Children(container))
            {
                if (!s_keptInContainer.Contains(Path.GetFileName(entry), StringComparer.Ordinal))
                {
                    Remove(entry);
                }
            }
        }

        foreach (var name in (string[])["Documents", "Library/Preferences", "Library/Caches", "tmp"])
        {
            var directory = Path.Combine(data, name);
            try
            {
                Directory.CreateDirectory(directory);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new DriverFailureException(DriverFailure.Engine($"{directory}: {error.Message}"));
            }
        }
    }

    // Settings.

    public void SetAppearance(Appearance appearance)
    {
        long style = appearance == Appearance.Light ? 1 : 2;
        ObjC.Attempt("setting the appearance", Object, "setUIInterfaceStyle:error:", style);
    }

    public void SetLocation(LocationParams to)
    {
        if (!(Math.Abs(to.Latitude) <= 90.0 && Math.Abs(to.Longitude) <= 180.0))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{to.Latitude}, {to.Longitude} is not a place on Earth"
                    )
                )
            );
        }

        ObjC.Attempt(
            "setting the location",
            Object,
            "setLocationWithLatitude:andLongitude:error:",
            to.Latitude,
            to.Longitude
        );
    }

    /// <summary>The location service keeps the last place it was given, and answers it to apps for good, until it starts again.</summary>
    public void ClearLocation(Call call)
    {
        ObjC.Attempt("clearing the location", Object, "clearSimulatedLocationWithError:");
        if (EndService("com.apple.locationd", "locationd", call))
        {
            call.Wait(ServiceStarts);
        }
    }

    /// <summary>Sets one of <see cref="PrivacyServices"/>.</summary>
    public void SetPrivacy(string service, string bundleId, PermissionState state)
    {
        if (state == PermissionState.Reset)
        {
            ObjC.Attempt(
                "resetting a permission",
                Object,
                "resetPrivacyAccessForService:bundleID:error:",
                ObjC.Ns(service),
                ObjC.Ns(bundleId)
            );
            return;
        }

        ObjC.Attempt(
            "setting a permission",
            Object,
            "setPrivacyAccessForService:bundleID:granted:error:",
            ObjC.Ns(service),
            ObjC.Ns(bundleId),
            state == PermissionState.Grant
        );
    }

    public void ResetKeychain() => ObjC.Attempt("resetting the keychain", Object, "resetKeychainWithError:");

    /// <summary>
    /// Whether key events come from a keyboard on the desk. Without one, the system shows the software keyboard, and does
    /// not capitalize what the keys type.
    /// </summary>
    public void SetHardwareKeyboard(bool attached) =>
        ObjC.Attempt(
            "setting the hardware keyboard",
            Object,
            "setHardwareKeyboardEnabled:keyboardType:error:",
            attached,
            (byte)0
        );

    /// <summary>A time, full signal, and a full battery in the status bar, until <see cref="ClearStatusBar"/>.</summary>
    public void SetStatusBar()
    {
        const ulong WifiActive = 3;
        const ulong CellularActive = 3;
        const ulong Charged = 2;
        const string What = "setting the status bar";
        ObjC.Attempt(What, Object, "overrideStatusBarTimeString:error:", ObjC.Ns("9:41"));
        ObjC.Attempt(What, Object, "overrideStatusBarWiFiMode:bars:error:", WifiActive, 3UL);
        ObjC.Attempt(
            What,
            Object,
            "overrideStatusBarCellularMode:operatorName:bars:error:",
            CellularActive,
            ObjC.Ns(string.Empty),
            4UL
        );
        ObjC.Attempt(
            What,
            Object,
            "overrideStatusBarBatteryState:batteryLevel:showNotCharging:error:",
            Charged,
            100UL,
            false
        );
    }

    public void ClearStatusBar() =>
        ObjC.Attempt("clearing the status bar", Object, "clearStatusBarOverrides:error:", ulong.MaxValue);

    /// <summary>Posts a Darwin notification inside the simulator.</summary>
    public void Post(string name) =>
        ObjC.Attempt("posting a notification", Object, "postDarwinNotification:error:", ObjC.Ns(name));

    public void SetNotifyState(string name, ulong state) =>
        ObjC.Attempt(
            "setting a notification's state",
            Object,
            "darwinNotificationSetState:name:error:",
            state,
            ObjC.Ns(name)
        );

    public ulong NotifyState(string name) => ObjC.Guard("reading a notification's state", () =>
        {
            var state = Marshal.AllocHGlobal(sizeof(ulong));
            try
            {
                Marshal.WriteInt64(state, 0);
                var (reply, error) = ObjC.SendError(
                    Object,
                    "darwinNotificationGetState:name:error:",
                    state,
                    ObjC.Ns(name)
                );
                ObjC.OkOr(reply.Bool, name, error);
                return unchecked((ulong)Marshal.ReadInt64(state));
            }
            finally
            {
                Marshal.FreeHGlobal(state);
            }
        });

    public void EnrollBiometrics(bool enrolled)
    {
        const string Enrollment = "com.apple.BiometricKit.enrollmentChanged";
        SetNotifyState(Enrollment, enrolled ? 1UL : 0UL);
        Post(Enrollment);
    }

    /// <summary>Whether the device type lists the capability, such as <c>biometric</c> hardware of one kind.</summary>
    public bool? HasCapability(string name)
    {
        if (DeviceType() is not { } kind)
        {
            return null;
        }

        return ObjC.Guarded<bool?>(() =>
        {
            if (ObjC.AsDict(ObjC.Send(kind, "capabilities").Id) is not { } all)
            {
                return null;
            }

            var listed = ObjC.AsDict(ObjC.Entry(all, "capabilities")) ?? all;
            return ObjC.Entry(listed, name) is { } value && ObjC.IsKind(value, "NSNumber")
                ? ObjC.Send(value, "boolValue").Bool
                : null;
        });
    }

    /// <summary>The device's language and region as <c>defaults</c> writes them, or null for one that was never set.</summary>
    public LocaleSetting Locale(Call call) =>
        new(SharedSetting("AppleLanguages", call), SharedSetting("AppleLocale", call));

    public void SetLocale(LocaleSetting setting, Call call)
    {
        SetSharedSetting("AppleLanguages", setting.Languages, call);
        SetSharedSetting("AppleLocale", setting.Region, call);
    }

    public Keyboards Keyboards(Call call) =>
        new(SharedSetting(KeyboardsKey, call), SharedSetting(KeyboardsExpandedKey, call));

    public void SetKeyboards(Keyboards keyboards, Call call)
    {
        SetSharedSetting(KeyboardsKey, keyboards.List, call);
        if (keyboards.Expanded is { } number)
        {
            RunTool(Defaults, ["write", GlobalDomain, KeyboardsExpandedKey, "-int", number], call);
        }
        else
        {
            SetSharedSetting(KeyboardsExpandedKey, null, call);
        }

        Post(KeyboardsChanged);
    }

    /// <summary>
    /// Lets a key type what it does on a US keyboard, whatever the language. The keyboard on the screen stays the one of
    /// <paramref name="list"/>, or of the language where that is null.
    /// </summary>
    public void SetUsKeys(string? list, Call call)
    {
        var modes = list is not null
            ? Listed(list)
            : [.. Listed(SharedSetting("AppleLanguages", call) ?? string.Empty).SelectMany(DefaultKeyboards), "emoji"];
        SetKeyboards(new Keyboards(WithUsKeys(modes), "1"), call);
    }

    /// <summary>
    /// Stops the system from changing what is typed: <c>"</c> into a curly quote, <c>--</c> into a dash, two spaces into a
    /// period, a word into another. These are switches of Settings &gt; General &gt; Keyboard, and stay off after the session.
    /// The lesson "Speed up your typing", which covers the first keyboard a simulator shows, counts as seen.
    /// </summary>
    public void SetLiteralTyping(Call call)
    {
        const string Domain = "com.apple.keyboard.preferences";
        const string LessonSeen = "DidShowContinuousPathIntroduction";
        string[] switches =
        [
            "KeyboardAutocorrection",
            "KeyboardAutocapitalization",
            "KeyboardPeriodShortcut",
            "KeyboardPrediction",
            "SmartQuotesEnabled",
            "SmartDashesEnabled",
        ];
        var off = Switches(Domain, switches);
        if (
            off.Count == switches.Length
            && off.All(value => value == false)
            && Switches(Domain, [LessonSeen]) is [true]
        )
        {
            return;
        }

        foreach (var (key, value) in switches.Select(key => (key, "NO")).Append((LessonSeen, "YES")))
        {
            RunTool(Defaults, ["write", Domain, key, "-bool", value], call);
        }

        Post(KeyboardsChanged);
        Post("AppleKeyboardsSettingsChangedNotification");
    }

    /// <summary>
    /// Lets the apps that start from now on tell all they show. A test runner of Xcode's turns the first switch off when it
    /// ends, for all apps, also while this session runs. The second it turns on and leaves so: without it, some of Apple's
    /// own screens, such as the switches in Settings, have rows with no name and no state.
    /// </summary>
    public void KeepAccessible(Call call)
    {
        const string Domain = "com.apple.Accessibility";
        foreach (var key in AccessibilityToTurnOn(Switches(Domain, [Accessible, Automated])))
        {
            RunTool(Defaults, ["write", Domain, key, "-bool", "YES"], call);
        }
    }

    /// <summary>Turns the device, as Simulator's Device &gt; Rotate does: a Purple event to SpringBoard's workspace port.</summary>
    public void Rotate(Orientation to)
    {
        using var port = Lookup("PurpleWorkspacePort");
        Hid.SendMach(RotationMessage(port.Name, to), RotationSize);
    }

    /// <summary>The names CoreSimulator knows a permission by. <c>simctl</c>'s short ones are refused.</summary>
    public static IReadOnlyList<string> PrivacyServices(Permission permission) =>
        permission switch
        {
            Permission.All =>
            [
                "kTCCServiceCamera",
                "kTCCServiceMicrophone",
                "kTCCServicePhotos",
                "kTCCServicePhotosAdd",
                "kTCCServiceAddressBook",
                "kTCCServiceCalendar",
                "kTCCServiceReminders",
                "kTCCServiceMotion",
                "kTCCServiceSiri",
                "kTCCServiceMediaLibrary",
                // Without `WhenInUse`: CoreLocation keeps one answer, and the last one set is it.
                "__CoreLocationAlways",
            ],
            Permission.Camera => ["kTCCServiceCamera"],
            Permission.Microphone => ["kTCCServiceMicrophone"],
            Permission.Photos => ["kTCCServicePhotos", "kTCCServicePhotosAdd"],
            Permission.Contacts => ["kTCCServiceAddressBook"],
            Permission.Calendar => ["kTCCServiceCalendar"],
            Permission.Reminders => ["kTCCServiceReminders"],
            Permission.Motion => ["kTCCServiceMotion"],
            Permission.Siri => ["kTCCServiceSiri"],
            Permission.MediaLibrary => ["kTCCServiceMediaLibrary"],
            Permission.Location => ["__CoreLocationAlways"],
            _ => throw new DriverFailureException(
                DriverFailure
                    .Unsupported("an iOS simulator cannot set the notifications permission")
                    .WithHint(
                        "let the app ask, and answer its prompt with context.alert('accept') or context.alert('dismiss')"
                    )
            ),
        };

    /// <summary>What an <c>.app</c> says about itself.</summary>
    public static BundleInfo? BundleInfoOf(string bundle)
    {
        if (
            PropertyList.ReadFile(Path.Combine(bundle, "Info.plist")) is not Dictionary<string, object> info
            || info.GetValueOrDefault("CFBundleIdentifier") is not string bundleId
        )
        {
            return null;
        }

        var platforms = info.GetValueOrDefault("CFBundleSupportedPlatforms") is List<object> list
            ? list.OfType<string>().ToList()
            : [];
        var name =
            info.GetValueOrDefault("CFBundleDisplayName") as string ?? info.GetValueOrDefault("CFBundleName") as string;
        return new BundleInfo(bundleId, name, platforms);
    }

    /// <summary>The bundle a process runs from.</summary>
    public static string? BundleOfProcess(int pid)
    {
        for (var directory = PathOfProcess(pid); directory is not null; directory = Path.GetDirectoryName(directory))
        {
            if (Path.GetExtension(directory) == ".app")
            {
                return directory;
            }
        }

        return null;
    }

    public static string? ProcessName(int pid) => PathOfProcess(pid) is { } path ? Path.GetFileName(path) : null;

    public static bool IsRunning(int pid) => Kill(pid, 0) == 0;

    /// <summary>Gives a process <paramref name="limit"/> to end by itself, and answers whether it did.</summary>
    public static bool EndsWithin(int pid, TimeSpan limit, Call call) =>
        call.Until(limit, Tick, () => IsRunning(pid) ? null : new object()) is not null;

    /// <summary>Ends a process that still has this name, unless the call ended first, and answers whether it did.</summary>
    internal static bool EndProcess(int pid, string name, Call call)
    {
        const int SigKill = 9;
        var isIt = string.Equals(ProcessName(pid), name, StringComparison.Ordinal);
        call.Check();
        return isIt && Kill(pid, SigKill) == 0;
    }

    /// <summary>Which of the two to turn on, by how <see cref="Accessible"/> and <see cref="Automated"/> are set. The first is on unless something turned it off.</summary>
    internal static IReadOnlyList<string> AccessibilityToTurnOn(IReadOnlyList<bool?> set)
    {
        bool? Is(int at) => at < set.Count ? set[at] : null;
        var turnOn = new List<string>(2);
        if (Is(0) == false)
        {
            turnOn.Add(Accessible);
        }

        if (Is(1) != true)
        {
            turnOn.Add(Automated);
        }

        return turnOn;
    }

    /// <summary>
    /// What <c>defaults read</c> said about a setting: null when it is not there. A read that failed another way does not tell,
    /// and who takes it for a missing setting would later remove the user's own.
    /// </summary>
    internal static string? SettingRead(Func<string> answer)
    {
        try
        {
            var text = answer().Trim();
            return text.Length == 0 ? null : text;
        }
        // iOS 26 and 27 word it each in their own way.
        catch (DriverFailureException failure)
            when (failure.Failure.Message.Contains("The domain/default pair of", StringComparison.Ordinal)
                || failure.Failure.Message.Contains("Could not find key", StringComparison.Ordinal)
            )
        {
            return null;
        }
    }

    internal static uint[] RotationMessage(uint port, Orientation to)
    {
        const uint CopySend = 0x13;
        const uint GsEvent = 0x7b;
        const uint OrientationChanged = 50;
        const uint FromHost = 0x2_0000;
        var message = new uint[28];
        message[0] = CopySend;
        message[1] = RotationSize;
        message[2] = port;
        message[5] = GsEvent;
        message[6] = OrientationChanged | FromHost;
        message[0x48 / 4] = 4;
        // `UIDeviceOrientation`.
        message[0x4c / 4] = to switch
        {
            Orientation.Portrait => 1,
            Orientation.PortraitUpsideDown => 2,
            Orientation.LandscapeLeft => 3,
            _ => 4,
        };
        return message;
    }

    /// <summary>The items of a list of strings as <c>defaults</c> writes it.</summary>
    internal static IReadOnlyList<string> Listed(string list) =>
        list.Trim()
            .TrimStart('(')
            .TrimEnd(')')
            .Split(',')
            .Select(item => item.Trim().Trim('"'))
            .Where(item => item.Length != 0)
            .ToList();

    /// <summary><c>zh_Hans_CN</c>, <c>zh_Hans</c>, and <c>zh</c>.</summary>
    internal static IEnumerable<string> Broader(string language)
    {
        for (var next = language; ; )
        {
            yield return next;
            var at = next.LastIndexOf('_');
            if (at < 0)
            {
                yield break;
            }

            next = next[..at];
        }
    }

    /// <summary>
    /// These keyboards, each with the keys of a US one. A keyboard that makes one character of several keys, as Pinyin, Kana,
    /// Telex, and Hangul do, would still change what is typed, as would the Thai one, which curls quotes, so English takes its
    /// place.
    /// </summary>
    internal static string WithUsKeys(IReadOnlyList<string> modes)
    {
        const string English = "en_US@hw=US";
        var list = new List<string>();
        foreach (var value in modes)
        {
            var at = value.IndexOf('@', StringComparison.Ordinal);
            var name = at < 0 ? value : value[..at];
            var options = at < 0 ? string.Empty : value[(at + 1)..];
            string mode;
            if (name == "emoji")
            {
                mode = value;
            }
            else if (name.Contains('-', StringComparison.Ordinal) || name is "ko_KR" or "th_TH")
            {
                mode = English;
            }
            else
            {
                var kept = options
                    .Split(';')
                    .Where(option => option.Length != 0 && !option.StartsWith("hw=", StringComparison.Ordinal));
                mode = $"{name}@{string.Join(';', kept.Append("hw=US"))}";
            }

            if (!list.Contains(mode))
            {
                list.Add(mode);
            }
        }

        if (list.TrueForAll(mode => mode == "emoji"))
        {
            list.Insert(0, English);
        }

        return $"(\"{string.Join("\",\"", list)}\")";
    }

    /// <summary>What is inside a directory, and nothing for a link to one or for anything else.</summary>
    internal static IReadOnlyList<string> Children(string directory)
    {
        try
        {
            // An app may have put a link in place of its directory, and what it points at is not the app's.
            var found = new DirectoryInfo(directory);
            return !found.Exists || found.LinkTarget is not null
                ? []
                : Directory.EnumerateFileSystemEntries(directory).ToList();
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{directory}: {error.Message}"));
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: what is gone already needs no removal")]
    internal static void Remove(string path)
    {
        try
        {
            var found = new DirectoryInfo(path);
            if (found.Exists && found.LinkTarget is null)
            {
                found.Delete(recursive: true);
            }
            else
            {
                // A link goes, also one to a directory, and what it points at stays.
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is DirectoryNotFoundException or FileNotFoundException)
        {
            // Gone already.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{path}: {error.Message}"));
        }
    }

    private static Family? FamilyOf(int productFamily) =>
        productFamily switch
        {
            1 => IosSim.Family.Phone,
            2 => IosSim.Family.Pad,
            3 => IosSim.Family.Tv,
            _ => null,
        };

    private static App ReadApp(string bundleId, Id info)
    {
        string? Text(string key) => ObjC.EntryText(info, key) is { Length: > 0 } text ? text : null;
        var groups = ObjC.AsDict(ObjC.Entry(info, "GroupContainers"));
        var found = new InstalledAppInfo
        {
            BundleId = bundleId,
            Name = Text("CFBundleDisplayName") ?? Text("CFBundleName"),
            Version = Text("CFBundleShortVersionString") ?? Text("CFBundleVersion"),
            System = Text("ApplicationType") is { } kind && kind != "User",
        };
        return new App(
            found,
            ObjC.Entry(info, "DataContainer") is { } data ? ObjC.PathOf(data) : null,
            groups is null
                ? []
                : ObjC.Items(ObjC.Send(groups, "allValues").Id)
                    .Select(value => ObjC.PathOf(value))
                    .OfType<string>()
                    .ToList()
        );
    }

    /// <summary>The descriptor a child process writes to.</summary>
    private static int WriteEnd(AnonymousPipeServerStream pipe) =>
        checked((int)pipe.ClientSafePipeHandle.DangerousGetHandle());

    /// <summary>The file a process runs. A simulator's processes are this Mac's own.</summary>
    private static string? PathOfProcess(int pid)
    {
        const int MaxSize = 4096;
        var path = new byte[MaxSize];
        var length = ProcPidPath(pid, path, MaxSize);
        return length > 0 ? Encoding.UTF8.GetString(path, 0, length) : null;
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("libc", EntryPoint = "kill")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Kill(int pid, int signal);

    [DllImport(LibSystem, EntryPoint = "proc_pidpath")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int ProcPidPath(int pid, byte[] buffer, uint size);
#pragma warning restore SYSLIB1054

    private Id? DeviceType() => ObjC.Guarded(() => ObjC.Send(Object, "deviceType").Id);

    private Id? Runtime() => ObjC.Guarded(() => ObjC.Send(Object, "runtime").Id);

    /// <summary>Where the simulator's system files are on this Mac.</summary>
    private string? RuntimeRoot() => Runtime() is { } runtime ? ObjC.StringOf(runtime, "root") : null;

    private ulong State() => ObjC.Guarded<ulong>(() => ObjC.Send(Object, "state").ULong);

    /// <summary>
    /// Whether the system finished starting, which <c>state</c> does not wait for, and neither does the boot status: it is about
    /// the data the system migrates, and the home screen comes seconds later.
    /// </summary>
    private bool FinishedBoot()
    {
        var migrated = ObjC.Guarded<bool>(() =>
        {
            // A device that was up before this process connected may have no status to tell.
            var status = ObjC.Send(Object, "bootStatus").Id;
            return status is null || ObjC.Send(status, "isTerminalStatus").Bool;
        });
        if (!migrated)
        {
            return false;
        }

        if (Family() == IosSim.Family.Tv)
        {
            return true;
        }

        try
        {
            return HomeScreen() is not null;
        }
        catch (DriverFailureException)
        {
            return false;
        }
    }

    private int? JobPid(Func<string, bool> isIt, Call call)
    {
        var list = RunTool("bin/launchctl", ["list"], call);
        var row = list.Split('\n').Select(line => line.Split('\t')).FirstOrDefault(row => isIt(row[^1]));
        return row is not null && int.TryParse(row[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid)
            ? pid
            : null;
    }

    private string? SharedSetting(string key, Call call)
    {
        var value = SettingRead(() => RunTool(Defaults, ["read", GlobalDomain, key], call));
        call.Check();
        return value;
    }

    private void SetSharedSetting(string key, string? value, Call call)
    {
        if (value is not null)
        {
            RunTool(Defaults, ["write", GlobalDomain, key, value], call);
            return;
        }

        try
        {
            RunTool(Defaults, ["delete", GlobalDomain, key], call);
        }
        // Refused when the key is not there, which is what was asked for.
        catch (DriverFailureException)
        {
            if (SharedSetting(key, call) is not null)
            {
                throw;
            }

            call.Check();
        }
    }

    private string SpawnTool(string tool, IReadOnlyList<string> arguments, Call call)
    {
        var root = RuntimeRoot()
            ?? throw new DriverFailureException(DriverFailure.Engine("the simulator's runtime has no files"));
        var path = Path.Combine(root, tool);
        using var output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        using var complaint = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        // Not disposed: the handler may come after this call gave up.
        var exited = new ManualResetEventSlim();
        var status = 0;
        using var onExit = new Block(code =>
        {
            status = code;
            exited.Set();
        });
        ObjC.Guard("running a simulator tool", () =>
        {
            var options = ObjC.Dict(
                ("arguments", ObjC.Strings([path, .. arguments])),
                ("environment", ObjC.Dict()),
                ("stdout", ObjC.Number(WriteEnd(output))),
                ("stderr", ObjC.Number(WriteEnd(complaint)))
            );
            var pid = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                var (reply, error) = ObjC.SendError(
                    Object,
                    "spawnWithPath:options:terminationQueue:terminationHandler:pid:error:",
                    ObjC.Ns(path),
                    options,
                    ObjC.Queue(),
                    onExit.Handle,
                    pid
                );
                ObjC.OkOr(reply.Bool, tool, error);
            }
            finally
            {
                Marshal.FreeHGlobal(pid);
            }
        });
        // No tool prints more than a pipe holds, so the output can wait for the end.
        while (!exited.Wait(Tick))
        {
            call.Check();
        }

        // This process's copies of the write ends would keep the reads below from ending.
        output.DisposeLocalCopyOfClientHandle();
        complaint.DisposeLocalCopyOfClientHandle();
        if (status != 0)
        {
            using var said = new StreamReader(complaint, Encoding.UTF8);
            throw new DriverFailureException(
                DriverFailure.Engine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{tool} failed with status {status >> 8}: {said.ReadToEnd().Trim()}"
                    )
                )
            );
        }

        using var reader = new StreamReader(output, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The keyboards iOS has for a language such as <c>de-DE</c> before the user picks any.</summary>
    private IReadOnlyList<string> DefaultKeyboards(string language)
    {
        var name = language.Split('-')[0];
        if (RuntimeRoot() is not { } root)
        {
            return [];
        }

        var file = Path.Combine(root, $"System/Library/TextInput/TextInput_{name}.bundle/InputMode_{name}.plist");
        if (
            PropertyList.ReadFile(file) is not Dictionary<string, object> plist
            || plist.GetValueOrDefault("UIKeyboardDefaultLanguageInputModes") is not Dictionary<string, object> defaults
        )
        {
            return [];
        }

        return
            Broader(language.Replace('-', '_'))
                .Select(found => defaults.GetValueOrDefault(found))
                .FirstOrDefault(modes => modes is not null)
                is List<object> modes
            ? modes.OfType<string>().ToList()
            : [];
    }

    /// <summary>The switches of a domain as its file has them, or null for one that was never set.</summary>
    private IReadOnlyList<bool?> Switches(string domain, IReadOnlyList<string> keys)
    {
        var data = ObjC.StringOf(Object, "dataPath") ?? string.Empty;
        var set =
            PropertyList.ReadFile(Path.Combine(data, $"Library/Preferences/{domain}.plist"))
            as Dictionary<string, object>;
        return keys.Select(key => set?.GetValueOrDefault(key) as bool?).ToList();
    }
}

/// <summary>A build to install, unpacked when it came as an <c>.ipa</c>.</summary>
internal sealed class Build : IDisposable
{
    private readonly string? _unpacked;

    private Build(string bundle, string bundleId, string? unpacked)
    {
        Bundle = bundle;
        BundleId = bundleId;
        _unpacked = unpacked;
    }

    public string Bundle { get; }

    public string BundleId { get; }

    public static Build Open(string path, Call call)
    {
        if (!Path.IsPathRooted(path))
        {
            throw Refused($"{path} is not an absolute path");
        }

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw Refused($"there is no build at {path}");
        }

        var bundle = path;
        string? unpacked = null;
        try
        {
            switch (Path.GetExtension(Path.TrimEndingDirectorySeparator(path)))
            {
                case ".app":
                    break;
                case ".ipa":
                    unpacked = Directory.CreateTempSubdirectory("e2e-ipa-").FullName;
                    bundle = Unpack(path, unpacked, call);
                    break;
                default:
                    throw Refused($"{path} is neither an .app nor an .ipa");
            }

            var info = Device.BundleInfoOf(bundle) ?? throw Refused($"{path} has no Info.plist");
            if (
                info.Platforms.Count != 0
                && info.Platforms.All(platform => !platform.EndsWith("Simulator", StringComparison.Ordinal))
            )
            {
                throw new DriverFailureException(
                    DriverFailure
                        .InvalidArgument(
                            $"{path} is built for {string.Join(", ", info.Platforms)}, not for a simulator"
                        )
                        .WithHint("build it with `-sdk iphonesimulator`")
                );
            }

            return new Build(bundle, info.BundleId, unpacked);
        }
        catch
        {
            Delete(unpacked);
            throw;
        }
    }

    public void Dispose() => Delete(_unpacked);

    private static DriverFailureException Refused(string message) => new(DriverFailure.InvalidArgument(message));

    [SlopwatchSuppress("SW003", "As upstream: a directory that stays is left to the system cleanup")]
    private static void Delete(string? directory)
    {
        if (directory is null)
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left to the system's cleanup of its temporary directory.
        }
    }

    private static string Unpack(string archive, string into, Call call)
    {
        var ditto = Tool.Run(new IosXctest.Command("/usr/bin/ditto").Args("-xk", archive, into), call);
        if (!ditto.Ok)
        {
            throw Refused($"could not unpack {archive}: {ditto.Complaint()}");
        }

        return Device.Children(Path.Combine(into, "Payload")).FirstOrDefault(path => Path.GetExtension(path) == ".app")
            ?? throw Refused($"{archive} holds no app");
    }
}

/// <summary>What an <c>.app</c> says about itself.</summary>
internal sealed record BundleInfo(string BundleId, string? Name, IReadOnlyList<string> Platforms);

/// <summary>The texts of one language for the question whether to open a link, in which <c>%@</c> is the name of an app.</summary>
internal sealed record LinkPrompt(string Title, string TitleWithSource, string Open)
{
    public static LinkPrompt English() => new("Open in “%@”?", "“%@” wants to open “%@”", "Open");

    /// <summary>The texts of a <c>SchemeApproval.strings</c> file, or null when it does not have all three.</summary>
    public static LinkPrompt? Read(string path) =>
        PropertyList.ReadFile(path) is Dictionary<string, object> texts
        && texts.GetValueOrDefault("SCHEME_APPROVAL_PROMPT_TITLE_NO_SOURCE") is string title
        && texts.GetValueOrDefault("SCHEME_APPROVAL_PROMPT_TITLE") is string titleWithSource
        && texts.GetValueOrDefault("SCHEME_APPROVAL_OPEN_BUTTON") is string open
            ? new LinkPrompt(title, titleWithSource, open)
            : null;
}

/// <summary><c>AppleLanguages</c> and <c>AppleLocale</c>, each as the property list text <c>defaults</c> reads and writes.</summary>
internal sealed record LocaleSetting(string? Languages = null, string? Region = null)
{
    /// <summary>From a BCP 47 tag: <c>zh-Hans-CN</c> is the language <c>zh-Hans-CN</c> in the region <c>zh-Hans_CN</c>.</summary>
    public static LocaleSetting FromTag(string tag)
    {
        var parts = tag.Split('-');
        static bool Word(string part) => part.Length is > 0 and <= 8 && part.All(char.IsAsciiLetterOrDigit);
        if (parts.Length > 3 || !parts.All(Word) || !parts[0].All(char.IsAsciiLetter))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"\"{tag}\" is not a language tag such as fr-FR")
            );
        }

        var last = parts[^1];
        var isRegion = last.Length == 2 || (last.Length == 3 && last.All(char.IsAsciiDigit));
        var region = parts.Length > 1 && isRegion ? $"{string.Join('-', parts[..^1])}_{last}" : tag;
        return new LocaleSetting($"(\"{tag}\")", region);
    }

    /// <summary>The BCP 47 tag of the region setting, whose extensions (<c>en_US@rg=plzzzz</c>) have no place in one.</summary>
    public string? Tag()
    {
        var tag = Region?.Split('@')[0].Replace('_', '-');
        return string.IsNullOrEmpty(tag) ? null : tag;
    }
}

/// <summary>The keyboards of Settings &gt; General &gt; Keyboard as <c>defaults</c> writes them.</summary>
/// <param name="List">Null when they follow the language.</param>
/// <param name="Expanded">Whether the list is all there is, as <c>defaults</c> writes it.</param>
internal sealed record Keyboards(string? List = null, string? Expanded = null);
