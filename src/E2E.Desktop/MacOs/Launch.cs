// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;

namespace E2E.Desktop.MacOs;

/// <summary>
/// Launching an app: always a new instance, through LaunchServices (<c>open -n</c>). The app gets launchd's environment plus the
/// variables the caller names, and never this process's environment, so the run's secrets stay behind.
/// </summary>
internal static class Launch
{
    /// <summary>The variable that carries a launch's token into the process it starts.</summary>
    public const string TokenVariable = "E2E_DESKTOP_LAUNCH";

    /// <summary>The environment entry of a launch's token.</summary>
    public static string TokenMarker(string token) => $"{TokenVariable}={token}";

    /// <summary>
    /// The argument that carries a launch's token into an app whose environment macOS hides: <c>-E2EDesktopLaunch=&lt;token&gt;</c>, one
    /// entry, so no app reads the token as a file or a URL to open.
    /// </summary>
    public static string TokenArgument(string token) => $"-E2EDesktopLaunch={token}";

    /// <summary>What <see cref="Start"/> was asked to start. Rust's <c>launch::LaunchRequest</c>.</summary>
    public sealed record Request
    {
        /// <summary>A <c>.app</c> bundle path, launched as it is.</summary>
        public string? Path { get; init; }

        /// <summary>A bundle id or an app name, looked up among the installed apps.</summary>
        public string? BundleId { get; init; }

        public IReadOnlyList<string> Arguments { get; init; } = [];

        /// <summary>The whole environment <c>open</c> runs with, which the app inherits.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> Environment { get; init; } = [];

        /// <summary>Marks the process the launch starts.</summary>
        public required string Token { get; init; }

        public bool Activate { get; init; }

        /// <summary>The whole launch's budget: <c>open</c>, then the search for the process it started.</summary>
        public TimeSpan Timeout { get; init; }

        /// <summary>
        /// How long the search for the process may take once <c>open</c> has exited, within <see cref="Timeout"/>: a slow <c>open</c>
        /// (a cold start, Gatekeeper checking a new build) does not eat into it.
        /// </summary>
        public TimeSpan Claim { get; init; }

        /// <summary>When the caller asked, which <see cref="Timeout"/> counts from: the lookup and the signature check before <c>open</c> take time.</summary>
        public Instant Asked { get; init; }

        /// <summary>Names the launch, so <see cref="Input.CancelInput"/> can stop it before <c>open</c> runs.</summary>
        public uint? InputId { get; init; }
    }

    /// <summary>The folders an app named by its name is looked for in, in order.</summary>
    private static List<string> AppFolders()
    {
        var folders = new List<string>
        {
            "/Applications",
            "/Applications/Utilities",
            "/System/Applications",
            "/System/Applications/Utilities",
        };
        if (Environment.GetEnvironmentVariable("HOME") is { } home)
        {
            folders.Add($"{home}/Applications");
        }

        return folders;
    }

    /// <summary>The path of the bundle of an installed app: by bundle id first, then by name in the usual folders, in any case, then by name through LaunchServices.</summary>
    private static string? Installed(string target)
    {
        var workspace = ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace");
        var url = ObjC.WithString(target, name => ObjC.Send(workspace, "URLForApplicationWithBundleIdentifier:", name));
        if (url != 0 && ObjC.Send(url, "path") is var urlPath && urlPath != 0)
        {
            return Cf.ToManaged(urlPath);
        }

        var stem = target;
        while (stem.EndsWith(".app", StringComparison.Ordinal))
        {
            stem = stem[..^4];
        }

        var wanted = $"{stem}.app".ToLowerInvariant();
        foreach (var folder in AppFolders())
        {
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(folder).ToList();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var entry in entries)
            {
                if (Path.GetFileName(entry).ToLowerInvariant() == wanted)
                {
                    return entry;
                }
            }
        }

        // An app LaunchServices knows by name anywhere else, such as a build in a project's directory or a subfolder of
        // Applications. Deprecated for `URLForApplicationWithBundleIdentifier`, which takes no name.
        var full = ObjC.WithString(target, name => ObjC.Send(workspace, "fullPathForApplication:", name));
        return full == 0 ? null : Cf.ToManaged(full);
    }

    /// <summary>
    /// The bundle a launch or a look for running copies means, and its bundle id: a <c>.app</c> path as it is, else an installed app by bundle
    /// id or name. Upstream's <c>resolve</c>.
    /// </summary>
    private static (string Bundle, string BundleId) Resolve(string? path, string? target)
    {
        string bundle;
        if (path is not null)
        {
            if (!File.Exists(Path.Combine(path, "Contents/Info.plist")))
            {
                throw Failure.Refused(Codes.AppNotFound, $"{path} is not an app bundle");
            }

            bundle = Standardize(path);
        }
        else if (target is not null)
        {
            bundle = Installed(target)
                ?? throw Failure.Refused(Codes.AppNotFound, $"no installed app has the name or bundle id \"{target}\"");
        }
        else
        {
            throw Failure.Refused(Codes.InvalidArgs, "a launch needs a bundle path or a bundle id");
        }

        var bundleId = BundleIdOf(bundle)
            ?? throw Failure.Refused(Codes.AppNotFound, $"{bundle} declares no CFBundleIdentifier");
        return (bundle, bundleId);
    }

    /// <summary>
    /// The copies of an app that run now. For a <c>.app</c> path, only copies started from that bundle, so a copy of another build with the
    /// same bundle id is not taken; for a bundle id or a name, every copy of that bundle id. A copy that is quitting, or whose start time cannot
    /// be read, or that quit while it was read, is left out, and so is a copy an e2e run launched, or one that cannot be told from such a copy.
    /// Upstream's <c>running</c>.
    /// </summary>
    public static List<RunningCopy> Running(string? path, string? target)
    {
        var (bundle, bundleId) = Resolve(path, target);
        var wanted = path is null ? null : LaunchOwnership.RealPath(bundle);
        var copies = new List<RunningCopy>();
        var apps = ObjC.WithString(bundleId, name =>
            ObjC.Send(ObjC.Class("NSRunningApplication"), "runningApplicationsWithBundleIdentifier:", name)
        );
        if (apps == 0)
        {
            return copies;
        }

        var count = (int)Native.CFArrayGetCount(apps);
        for (var index = 0; index < count; index++)
        {
            var app = Native.CFArrayGetValueAtIndex(apps, index);
            if (IsTrue(app, "isTerminated"))
            {
                continue;
            }

            if (wanted is not null)
            {
                var url = ObjC.Send(app, "bundleURL");
                var urlPath = url == 0 ? 0 : ObjC.Send(url, "path");
                if (urlPath == 0 || LaunchOwnership.RealPath(Cf.ToManaged(urlPath)) != wanted)
                {
                    continue;
                }
            }

            var pid = ObjC.SendInt(app, "processIdentifier");
            if (ProcessInfo.Started(pid) is not { } started)
            {
                continue;
            }

            // A copy an e2e run launched is that run's, which its end or a later sweep quits; one that cannot be read may be.
            if (ProcessInfo.LaunchedByEngine(pid) != false)
            {
                continue;
            }

            // The copy may have quit between the listing and the read, and its process id gone to another process: the start time is that
            // copy's only while the id still names a live copy of the bundle.
            var now = ObjC.SendPid(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
            if (now == 0 || IsTrue(now, "isTerminated"))
            {
                continue;
            }

            var id = ObjC.Send(now, "bundleIdentifier");
            if (id == 0 || Cf.ToManaged(id) != bundleId)
            {
                continue;
            }

            var localized = ObjC.Send(app, "localizedName");
            var name = localized == 0 ? null : Cf.ToManaged(localized);
            copies.Add(
                new RunningCopy(
                    pid,
                    name ?? Path.GetFileNameWithoutExtension(bundle),
                    bundleId,
                    started,
                    IsTrue(app, "isActive")
                )
            );
        }

        return copies;
    }

    /// <summary>A <c>BOOL</c> an object answers: the low byte of the return value, as the upper bits are not defined.</summary>
    private static bool IsTrue(nint receiver, string selector) => (ObjC.SendInt(receiver, selector) & 0xFF) != 0;

    /// <summary>The process ids of an app's copies running now.</summary>
    public static List<int> RunningCopies(string bundleId)
    {
        var apps = ObjC.WithString(bundleId, name =>
            ObjC.Send(ObjC.Class("NSRunningApplication"), "runningApplicationsWithBundleIdentifier:", name)
        );
        var pids = new List<int>();
        if (apps == 0)
        {
            return pids;
        }

        var count = (int)Native.CFArrayGetCount(apps);
        for (var index = 0; index < count; index++)
        {
            pids.Add(ObjC.SendInt(Native.CFArrayGetValueAtIndex(apps, index), "processIdentifier"));
        }

        return pids;
    }

    /// <summary>The bundle id of a bundle on disk.</summary>
    private static string? BundleIdOf(string bundle)
    {
        var plist = Path.Combine(bundle, "Contents/Info.plist");
        var dictionary = ObjC.WithString(plist, file =>
            ObjC.Send(ObjC.Class("NSDictionary"), "dictionaryWithContentsOfFile:", file)
        );
        if (dictionary == 0)
        {
            return null;
        }

        var value = ObjC.WithString("CFBundleIdentifier", key => ObjC.Send(dictionary, "objectForKey:", key));
        return value != 0 && Native.CFGetTypeID(value) == Cf.StringType ? Cf.ToManaged(value) : null;
    }

    /// <summary>Whether macOS hides the environment of the bundle's process from other processes, from its signature (<c>codesign -dvv</c>).</summary>
    private static bool HidesEnvironment(string bundle) =>
        Subprocess.RunForStderr("/usr/bin/codesign", ["-dvv", bundle], [], TimeSpan.FromSeconds(30)) is { } signature
        && HiddenBy(signature);

    /// <summary>
    /// Whether a signature, as <c>codesign -dvv</c> prints it, is one whose process macOS hides the environment of: Apple's own apps
    /// (a platform identifier), Apple's App Store apps (Numbers, Pages, Xcode: signed by Apple Mac OS Application Signing, with no
    /// platform identifier), and builds signed with the <c>restrict</c> flag. Every Mac App Store app carries that signature, so each
    /// gets the token as an argument too, which the claim reads only when the environment is hidden.
    /// </summary>
    internal static bool HiddenBy(string signature) =>
        signature
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Any(line =>
                line.StartsWith("Platform identifier=", StringComparison.Ordinal)
                || line == "Authority=Apple Mac OS Application Signing"
                || (
                    line.StartsWith("CodeDirectory ", StringComparison.Ordinal)
                    && line.Contains("restrict", StringComparison.Ordinal)
                )
            );

    /// <summary>
    /// Starts a new instance of the app with <c>open -n</c>, run with exactly the environment given (LaunchServices hands the app the
    /// environment of the process that asks), and finds the process it started: the new copy whose environment carries the launch
    /// token. An app whose environment macOS hides also gets the token as its last argument (<c>-E2EDesktopLaunch=&lt;token&gt;</c>, which
    /// AppKit ignores), which stays readable. A copy with neither is never taken: it may be one the user opened meanwhile.
    /// </summary>
    public static Launched Start(Request request)
    {
        var started = request.Asked;
        using var run = Input.TypingRun.Start(request.InputId);
        var (bundle, bundleId) = Resolve(request.Path, request.BundleId);
        var before = RunningCopies(bundleId);
        var token = request.Token;

        var arguments = new List<string> { "-n" };
        if (!request.Activate)
        {
            arguments.Add("-g");
        }

        arguments.Add("--env");
        arguments.Add(TokenMarker(token));
        arguments.Add(bundle);
        arguments.Add("--args");
        arguments.AddRange(request.Arguments);
        if (HidesEnvironment(bundle))
        {
            arguments.Add(TokenArgument(token));
        }

        // The lookup and `codesign` above can take a while: an app the caller gave up on is never started.
        if (run.Cancelled() || started.Elapsed >= request.Timeout)
        {
            throw Failure.Refused(Codes.Timeout, $"the launch of {bundle} was given up before open ran");
        }

        Subprocess child;
        try
        {
            child = Subprocess.Start("/usr/bin/open", arguments, request.Environment);
        }
        catch (Win32Exception error)
        {
            throw Failure.Refused(Codes.Internal, $"could not run open: {error.Message}");
        }

        using (child)
        {
            while (true)
            {
                var exit = child.TryWait();
                if (exit == 0)
                {
                    break;
                }

                if (exit is not null)
                {
                    // The copies that ran before: an app that always runs, such as Finder, refuses a second copy, and the caller
                    // then says to attach to the one that runs.
                    throw Failure
                        .Refused(Codes.ActionFailed, $"open could not start {bundle}: {child.Stderr.Trim()}")
                        .WithDetails(
                            new Dictionary<string, object?> { ["kind"] = "not_started", ["running_before"] = before }
                        );
                }

                if (started.Elapsed >= request.Timeout)
                {
                    child.Kill();
                    throw Failure.Unconfirmed(Codes.Timeout, $"opening {bundle} did not finish in time");
                }

                Thread.Sleep(10);
            }
        }

        var marker = TokenMarker(token);
        var claimUntil = Instant.Min(Instant.After(request.Claim), started + request.Timeout);
        while (true)
        {
            var fresh = RunningCopies(bundleId).Where(pid => !before.Contains(pid)).ToList();
            foreach (var pid in fresh)
            {
                var ours = ProcessInfo.Carries(pid, marker) ?? ProcessInfo.HoldsArgument(pid, TokenArgument(token));
                if (ours)
                {
                    return LaunchedApp(pid, bundle, bundleId, before);
                }
            }

            if (Instant.Now >= claimUntil)
            {
                throw Failure
                    .Unconfirmed(Codes.Timeout, $"{bundle} was opened, but no new process carries this launch's token")
                    .WithDetails(
                        new Dictionary<string, object?> { ["kind"] = "unclaimed", ["running_before"] = before }
                    );
            }

            Thread.Sleep(50);
        }
    }

    /// <summary>How long <see cref="Reopen"/> waits for the window the event opens, at most.</summary>
    private static readonly TimeSpan s_reopenWindowWait = TimeSpan.FromSeconds(3);

    /// <summary>Whether the app lists a window now. Upstream's <c>has_window</c>.</summary>
    private static bool HasWindow(int pid) => Windows.List(pid).Count > 0;

    /// <summary>
    /// Sends a running app that shows no window the reopen event (<c>kAEReopenApplication</c>), as a click on its Dock icon does, and waits
    /// for the window it opens: Finder opens one, and so do most apps that run on with their last window closed. The event goes through
    /// LaunchServices with <c>open -g -b</c>, which leaves the app in the background and the user's front app in front, and which needs no
    /// Automation permission, as an Apple Event this process sent itself would. LaunchServices takes the app by bundle id, so the event is
    /// sent only while <paramref name="pid"/> is the one copy of its bundle that runs: with two it could reach the other. An app with a
    /// window already gets nothing. A menu bar app may open no window, which is no failure: <c>Window</c> says what the app did. A call
    /// cancelled through <paramref name="inputId"/>, or past <paramref name="deadline"/>, before the event goes sends none. Upstream's <c>reopen</c>.
    /// </summary>
    public static Reopened Reopen(int pid, long? started, uint? inputId, Instant deadline)
    {
        using var run = Input.TypingRun.Start(inputId);

        // The id may now name a later process the OS gave it: that one, of whatever app, is never sent the event.
        void SameCopy()
        {
            if (started is { } expected && ProcessInfo.Started(pid) != expected)
            {
                throw Failure.Refused(
                    Codes.AppNotFound,
                    $"process {pid} is no longer the copy the session attached to"
                );
            }
        }

        var app = ObjC.SendPid(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
        if (app == 0 || IsTrue(app, "isTerminated"))
        {
            throw Failure.Refused(Codes.AppNotFound, $"no app runs as process {pid}");
        }

        var id = ObjC.Send(app, "bundleIdentifier");
        var bundleId = id == 0 ? null : Cf.ToManaged(id);
        if (bundleId is null)
        {
            throw Failure.Refused(Codes.ActionNotSupported, $"process {pid} has no bundle id to reopen it by");
        }

        SameCopy();
        // A list that fails says nothing about the windows, and an app that has one needs no event.
        if (HasWindow(pid))
        {
            return new Reopened(false, true);
        }

        var copies = RunningCopies(bundleId).Where(copy => !IsTerminated(copy)).ToList();
        if (copies.Count != 1 || copies[0] != pid)
        {
            throw Failure.Refused(
                Codes.ActionNotSupported,
                $"{copies.Count} copies of {bundleId} run, and the reopen event names the app by its bundle id, so it could reach another copy"
            );
        }

        // The window read and the lookups above take time: an open the caller gave up on sends the app nothing.
        if (run.Cancelled() || Instant.Now >= deadline)
        {
            throw Failure.Refused(Codes.Timeout, $"the reopen of {bundleId} was given up before open ran");
        }

        SameCopy();
        // With no environment of this process: should the app quit before the event goes, `open` starts it again, and that copy
        // must not get the run's variables.
        Subprocess child;
        try
        {
            child = Subprocess.Start("/usr/bin/open", ["-g", "-b", bundleId], []);
        }
        catch (Win32Exception error)
        {
            throw Failure.Refused(Codes.Internal, $"could not run open: {error.Message}");
        }

        using (child)
        {
            while (true)
            {
                var exit = child.TryWait();
                if (exit == 0)
                {
                    break;
                }

                if (exit is not null)
                {
                    throw Failure.Refused(
                        Codes.ActionFailed,
                        $"open could not reopen {bundleId}: {child.Stderr.Trim()}"
                    );
                }

                if (Instant.Now >= deadline)
                {
                    child.Kill();
                    throw Failure.Unconfirmed(Codes.Timeout, $"reopening {bundleId} did not finish in time");
                }

                Thread.Sleep(10);
            }
        }

        var waitUntil = Instant.Min(deadline, Instant.After(s_reopenWindowWait));
        while (true)
        {
            // A list that fails while the app opens its window is read again.
            if (HasWindowOrFalse(pid))
            {
                return new Reopened(true, true);
            }

            if (Instant.Now >= waitUntil)
            {
                return new Reopened(true, false);
            }

            Thread.Sleep(50);
        }
    }

    private static bool HasWindowOrFalse(int pid)
    {
        try
        {
            return HasWindow(pid);
        }
        catch (Failure)
        {
            return false;
        }
    }

    /// <summary>Whether no app runs as <paramref name="pid"/> any more, or it is quitting.</summary>
    private static bool IsTerminated(int pid)
    {
        var app = ObjC.SendPid(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
        return app == 0 || IsTrue(app, "isTerminated");
    }

    /// <summary>The path as an <c>NSURL</c> reads it back: absolute, without a trailing slash.</summary>
    private static string Standardize(string path)
    {
        var full = Path.GetFullPath(path);
        return full.Length > 1 ? full.TrimEnd('/') : full;
    }

    /// <summary>
    /// Whether the app shows in the Dock; null when no app runs as <paramref name="pid"/>. One that does not is an accessory, such as a
    /// menu bar app, which may run with no window at all. Upstream's <c>in_dock</c>.
    /// </summary>
    public static bool? InDock(int pid)
    {
        var app = ObjC.SendPid(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
        if (app == 0)
        {
            return null;
        }

        // NSApplicationActivationPolicyRegular
        return ObjC.Send(app, "activationPolicy") == 0;
    }

    private static Launched LaunchedApp(int pid, string bundle, string bundleId, IReadOnlyList<int> before)
    {
        var app = ObjC.SendPid(ObjC.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
        var localized = app == 0 ? 0 : ObjC.Send(app, "localizedName");
        var name = localized == 0 ? null : Cf.ToManaged(localized);
        return new Launched(
            pid,
            name ?? Path.GetFileNameWithoutExtension(bundle),
            bundleId,
            ProcessInfo.Started(pid),
            before
        );
    }
}
