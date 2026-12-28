// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CoreSettle = E2E.MobileExperimental.Core.Settle;

namespace E2E.MobileExperimental.Core.IosXctest;

// One open device behind a runner: every decision about where to tap, when to wait, and what a gesture means is here,
// and the runner only carries it out. Upstream's `ios_xctest/session.rs`.

/// <summary>What Xcode's tools do on the Mac that holds the device, and the runner cannot. Upstream's <c>Host</c>.</summary>
internal interface IHost
{
    /// <summary>Starts an app or brings it to the front.</summary>
    void Launch(AppOpenParams parameters, string bundleId, Call call);

    /// <summary>Ends an app; one that does not run is left at that.</summary>
    void Terminate(string bundleId, Call call);

    InstalledAppInfo Install(AppInstallParams parameters, Call call);

    bool Uninstall(string bundleId, Call call);

    IReadOnlyList<InstalledAppInfo> ListApps(Call call);

    void ClearAppData(string bundleId, Call call) =>
        throw Refusal(call, "an iPhone gives no access to an app's data; reinstall the app instead");

    void SetPermission(PermissionParams parameters, Call call) =>
        throw Refusal(call, "an iPhone's permissions change only in Settings, or by answering the prompt");

    void ClearKeychain(Call call) => throw Refusal(call, "an iPhone's keychain cannot be cleared");

    /// <summary>Fixes the time and signal in the status bar and waits until it shows them, or gives the real ones back. An iPhone
    /// has no way to, and shows its own.</summary>
    void FixStatusBar(bool @fixed, Call call) { }

    /// <summary>Null when the runner has to read it.</summary>
    string? ReadClipboard(Call call) => null;

    bool IsLocked(Call call) => throw Refusal(call, "a simulator has no lock state to read");

    private static DriverFailureException Refusal(Call call, string why) =>
        new(DriverFailure.Unsupported($"{call.Label}: {why}"));
}

internal sealed class Session : MobileSession
{
    /// <summary>How fast text is typed, in characters a second. Apps start to lose characters well above it.</summary>
    private const uint TypingRate = 60;

    /// <summary>The time between two keys for an app that lost some.</summary>
    private const uint SlowDelayMs = 40;

    /// <summary>The same for backspaces: an app that falls behind catches up later, and loses none.</summary>
    private const uint ErasingRate = 250;

    /// <summary>How many backspaces go at the rate of the text that follows them.</summary>
    private const int FewBackspaces = 12;

    /// <summary>The most characters in one request. The runner cannot stop one it plays, so a cancel ends a long text within a second.</summary>
    private const int TypingChunk = 60;

    /// <summary>How many paragraphs are erased one by one before a field counts as one that cannot be emptied.</summary>
    private const int MostParagraphs = 12;

    /// <summary>A longer text is faster to select than to erase key by key.</summary>
    private const int MostBackspaces = 200;

    /// <summary>How many characters are erased from a password field that does not tell whether it is empty.</summary>
    private const int LongestSecret = 64;

    /// <summary>How often everything in a password field is selected and erased before it counts as one that cannot be emptied.</summary>
    private const int MostSelections = 3;

    /// <summary>What is good enough to compare two frames.</summary>
    private const double MotionQuality = 0.4;

    /// <summary>How long a field may take to get the focus after a tap.</summary>
    private static readonly TimeSpan s_focus = TimeSpan.FromMilliseconds(1500);

    /// <summary>How long a field's value holds still once the app has taken every key.</summary>
    private static readonly TimeSpan s_caughtUp = TimeSpan.FromMilliseconds(250);

    /// <summary>The same for a field that shows nothing of a text, as one does whose app is slow to take the first key.</summary>
    private static readonly TimeSpan s_takesNone = TimeSpan.FromSeconds(1);

    /// <summary>How long an app that redraws may have no field in focus.</summary>
    private static readonly TimeSpan s_redraws = TimeSpan.FromMilliseconds(300);

    /// <summary>How long a field may take to show one more character before it counts as full.</summary>
    private static readonly TimeSpan s_full = TimeSpan.FromMilliseconds(600);

    /// <summary>Taps with less time between them go out as one gesture, some 100 ms apart. Taps on their own come no closer than this.</summary>
    private static readonly TimeSpan s_apart = TimeSpan.FromMilliseconds(200);

    /// <summary>How long an app may take to come to the front.</summary>
    private static readonly TimeSpan s_launch = TimeSpan.FromSeconds(20);

    /// <summary>How long an app may take to answer accessibility.</summary>
    private static readonly TimeSpan s_accessible = TimeSpan.FromSeconds(15);

    /// <summary>How long WebKit takes to place a page on the screen after it was first asked about.</summary>
    private static readonly TimeSpan s_webPage = TimeSpan.FromMilliseconds(150);

    /// <summary>When to look for an alert over an app that started and is not in front.</summary>
    private static readonly TimeSpan s_alertAtLaunch = TimeSpan.FromMilliseconds(800);

    /// <summary>
    /// When an alert or a sheet takes touches: some 100 ms after it stops moving. Accessibility says from its first frame that
    /// it is in place, and iOS drops a tap until then.
    /// </summary>
    private static readonly SettleParams s_comeIn = new() { QuietMs = 200, TimeoutMs = 1000 };

    /// <summary>How long an alert may take to come up after what the app did to ask for it.</summary>
    private static readonly TimeSpan s_alert = TimeSpan.FromSeconds(2);

    /// <summary>How long a small change on the screen, such as a keyboard that leaves, may take.</summary>
    private static readonly TimeSpan s_change = TimeSpan.FromMilliseconds(1500);

    /// <summary>A snapshot with nothing left out.</summary>
    private static readonly SnapshotParams s_whole = new() { InteractiveOnly = false };

    private static readonly object s_found = new();

    private readonly Client _client;
    private readonly IHost _host;

    /// <summary>Screen pixels per point.</summary>
    private readonly double _scale;

    /// <summary>The app the session opened last.</summary>
    private string? _app;

    /// <summary>The last snapshot had a web page in it.</summary>
    private bool _web;

    /// <summary>
    /// <paramref name="start"/> starts the runner again. One that starts shows the home screen, so when the session has to
    /// start its runner again, the app that was open comes back to the front before the next request, which could be a tap.
    /// </summary>
    public Session(Link link, double scale, IHost host, Func<Call, Link> start)
    {
        _host = host;
        _scale = scale;
        _client = new Client(link, (app, call) =>
        {
            var next = start(call);
            if (app is not null)
            {
                var parameters = new AppOpenParams
                {
                    Relaunch = false,
                    Arguments = [],
                    Environment = new Dictionary<string, string>(),
                };
                host.Launch(parameters, app, call);
                using var client = new Client(next, restart: null);
                WaitForFront(client, app, call);
            }

            return next;
        });
    }

    /// <summary>The runner stays, so the next session on the device starts in a millisecond; it ends itself when none comes.</summary>
    public override void Close(Call call) { }

    public override ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call)
    {
        if (parameters.BundleId is not { } bundleId)
        {
            var link = parameters.Url
                ?? throw new DriverFailureException(
                    DriverFailure.InvalidArgument($"{call.Label}: bundleId or url is needed")
                );
            Act(new JsonObject { ["op"] = "open_url", ["url"] = link }, call);
            // The app that takes the link is not known before it is in front.
            return AfterInput(() => Read<Front>(new JsonObject { ["op"] = "foreground_app" }, call)).Info();
        }

        var fresh = parameters.Relaunch || parameters.Arguments.Count != 0 || parameters.Environment.Count != 0;
        var acted = false;
        if (fresh || parameters.Url is null)
        {
            _host.Launch(parameters, bundleId, call);
            acted = true;
        }

        if (parameters.Url is { } url)
        {
            After(acted, () => Act(
                    new JsonObject
                    {
                        ["op"] = "open_url",
                        ["url"] = url,
                        ["app"] = bundleId,
                    },
                    call
                ));
        }

        _app = bundleId;
        _client.Restore = bundleId;
        var front = AfterInput(() => WaitForFront(_client, bundleId, call));
        // An app answers accessibility once its first screen is up, and loses a tap that comes before.
        AfterInput(() => CaptureScreen(null, s_whole with { MaxDepth = 1 }, call));
        return front.Info();
    }

    public override void CloseApp(string bundleId, Call call) =>
        Forget(bundleId, () => _host.Terminate(bundleId, call));

    public override InstalledAppInfo InstallApp(AppInstallParams parameters, Call call) =>
        _host.Install(parameters, call);

    public override bool UninstallApp(string bundleId, Call call)
    {
        var removed = false;
        Forget(bundleId, () => removed = _host.Uninstall(bundleId, call));
        return removed;
    }

    public override IReadOnlyList<InstalledAppInfo> ListApps(Call call) => _host.ListApps(call);

    public override void ClearAppData(string bundleId, Call call) =>
        Forget(bundleId, () => _host.ClearAppData(bundleId, call));

    public override ForegroundAppInfo? ForegroundApp(Call call)
    {
        var front = Read<Front>(new JsonObject { ["op"] = "foreground_app" }, call);
        if (front.BundleId == Tree.Springboard)
        {
            // An alert puts SpringBoard in front of the app. An app that leaves for the home screen says for a moment that
            // it is still there, so the alert decides.
            var known = _app;
            if (known is null || Tree.Alert(CaptureScreen(null, s_whole, call).Nodes) is null)
            {
                return null;
            }

            front = Read<Front>(new JsonObject { ["op"] = "foreground_app", ["app"] = known }, call);
            if (front.BundleId == Tree.Springboard)
            {
                return null;
            }
        }

        return front.Info();
    }

    public override RawSnapshot Snapshot(SnapshotParams parameters, Call call)
    {
        var screen = Look(parameters, call);
        return parameters.InteractiveOnly ? screen with { Nodes = Tree.KeepInteractive(screen.Nodes) } : screen;
    }

    [SlopwatchSuppress("SW003", "As upstream: the failure of the capture goes up before that of the restore")]
    public override ScreenshotResult Screenshot(ScreenshotParams parameters, Call call)
    {
        var quality = Math.Clamp((int)(parameters.Quality ?? 70), 1, 100) / 100.0;
        byte[] data;
        if (parameters.NormalizeStatusBar)
        {
            var taken = false;
            try
            {
                _host.FixStatusBar(true, call);
                data = Image(parameters.Format, quality, call);
                taken = true;
            }
            finally
            {
                // A call that was cancelled may have fixed it, and still has to give the real one back.
                try
                {
                    _host.FixStatusBar(false, call.Cleanup(TimeSpan.FromSeconds(5)));
                }
                catch (DriverFailureException) when (!taken)
                {
                    // The failure of the capture goes up.
                }
            }
        }
        else
        {
            data = Image(parameters.Format, quality, call);
        }

        var (width, height) = ImageSize(data)
            ?? throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the runner sent no image"));
        return new ScreenshotResult(data, width, height, _scale, parameters.Format);
    }

    public override SettleResult Settle(SettleParams parameters, Call call) =>
        Frames.WaitUntilStill(parameters, call, () => Thumbnail.FromJpeg(Image(ImageFormat.Jpeg, MotionQuality, call)));

    public override void Tap(TapParams parameters, Call call) =>
        Touch(Aim(parameters.Point, parameters.Target, call), call);

    public override void MultiTap(MultiTapParams parameters, Call call)
    {
        var point = Aim(parameters.Point, parameters.Target, call);
        var count = Math.Max(parameters.Count, 1);
        if (
            parameters.IntervalMs is not { } milliseconds
            || TimeSpan.FromMilliseconds(milliseconds) is var interval && interval < s_apart
        )
        {
            Act(
                new JsonObject
                {
                    ["op"] = "multi_tap",
                    ["x"] = point.X,
                    ["y"] = point.Y,
                    ["count"] = count,
                },
                call
            );
            return;
        }

        for (var tap = 0; tap < count; tap++)
        {
            if (tap > 0)
            {
                AfterInput(() => call.Wait(interval));
            }

            After(tap > 0, () => Touch(point, call));
        }
    }

    public override void LongPress(LongPressParams parameters, Call call)
    {
        var point = Aim(parameters.Point, parameters.Target, call);
        Act(
            new JsonObject
            {
                ["op"] = "long_press",
                ["x"] = point.X,
                ["y"] = point.Y,
                ["holdMs"] = parameters.DurationMs,
            },
            call
        );
    }

    public override void Swipe(SwipeParams parameters, Call call) =>
        Stroke(parameters.From, parameters.To, 0, parameters.DurationMs, call);

    public override void Drag(DragParams parameters, Call call)
    {
        var from = Aim(parameters.From, parameters.Target, call);
        Stroke(from, parameters.To, parameters.HoldMs, parameters.DurationMs, call);
    }

    public override void Fill(FillParams parameters, Call call)
    {
        var point = Aim(parameters.Point, parameters.Target, call);
        var screen = Look(s_whole, call);
        if (!IsMeant(screen, point, parameters))
        {
            throw new DriverFailureException(
                NotActionable(
                        $"{call.Label}: another element took the place of the field, or it no longer hides its text"
                    )
                    .WithHint("wait until the form is ready before the fill")
            );
        }

        if (FieldAt(screen, point) is { } at && screen.Nodes[at].Focused)
        {
            ReplaceText(screen, point, parameters, call);
            return;
        }

        var focused = Focus(screen, point, parameters.Sensitive, call);
        AfterInput(() => ReplaceText(focused, point, parameters, call));
    }

    public override void TypeText(TypeParams parameters, Call call)
    {
        if (parameters.Text.Length == 0)
        {
            return;
        }

        NeedFocus(call);
        EnterText(parameters.Text, 0, parameters.Sensitive, parameters.KeyDelayMs, null, call);
    }

    public override void PressKey(PressKeyParams parameters, Call call)
    {
        if (parameters.Key is Key.Enter or Key.Backspace)
        {
            NeedFocus(call);
        }

        Act(new JsonObject { ["op"] = "press_key", ["key"] = Wire(parameters.Key) }, call);
    }

    public override void DismissKeyboard(Call call)
    {
        var screen = Look(s_whole, call);
        if (screen.Keyboard is not KeyboardInfo.Visible(var frame))
        {
            return;
        }

        static object? Gone(RawSnapshot screen) => screen.Keyboard is KeyboardInfo.Visible ? null : s_found;
        var sent = false;
        // In a web page the first press can go to a keyboard that already counts as hidden.
        for (var press = 0; press < 2; press++)
        {
            try
            {
                After(sent, () => Act(new JsonObject { ["op"] = "toggle_keyboard" }, call));
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.UnsupportedCapability)
            {
                break;
            }

            if (AfterInput(() => Watch(s_change, call, Gone)) is not null)
            {
                return;
            }

            sent = true;
        }

        bool Closes(RawNode node)
        {
#pragma warning disable CA1308 // Upstream compares in lower case.
            var label = (node.Label ?? "").ToLowerInvariant();
#pragma warning restore CA1308
            var hides = label is "hide keyboard" or "dismiss keyboard";
            // The return key can say "done" too, and submits a form.
            var done =
                label == "done"
                && node.Role == "Button"
                && !node.OnKeyboard
                && Math.Abs(node.Rect.Y + node.Rect.Height - frame.Y) < 60.0;
            return node.Enabled && !node.Rect.IsEmpty && (hides || done);
        }

        if (screen.Nodes.FirstOrDefault(Closes) is { } button)
        {
            After(sent, () => Touch(button.Rect.Center(), call));
            sent = true;
            if (AfterInput(() => Watch(s_change, call, Gone)) is not null)
            {
                return;
            }
        }

        if (DragStart(screen, frame) is { } from)
        {
            var to = new Point(from.X, screen.Viewport.Height - 8.0);
            After(sent, () => Stroke(from, to, 0, 300, call));
            sent = true;
            if (AfterInput(() => Watch(s_change, call, Gone)) is not null)
            {
                return;
            }
        }

        var failed = NotActionable($"{call.Label}: this screen has no way to hide the keyboard")
            .WithHint("press Enter, or tap an empty part of the screen");
        After(sent, () => throw new DriverFailureException(failed));
    }

    /// <summary>Presses the navigation bar's back button, or swipes from the left edge where there is none.</summary>
    public override void Back(Call call)
    {
        var screen = Look(s_whole, call);
        var nodes = screen.Nodes;
        var named = nodes.FirstOrDefault(node => node.Identifier == "BackButton" && node.Hittable);
        RawNode? Leading()
        {
            var bar = -1;
            for (var at = 0; at < nodes.Count; at++)
            {
                if (nodes[at].Role == "NavigationBar" && !nodes[at].Rect.IsEmpty)
                {
                    bar = at;
                }
            }

            return bar < 0
                ? null
                : nodes
                    .Take(IosTree.SubtreeEnds(nodes)[bar])
                    .Skip(bar)
                    .FirstOrDefault(node =>
                        node.Role == "Button" && node.Hittable && node.Rect.Center().X < screen.Viewport.Width / 4.0
                    );
        }

        if ((named ?? Leading()) is { } button)
        {
            Touch(button.Rect.Center(), call);
            return;
        }

        var y = screen.Viewport.Height / 2.0;
        Stroke(new Point(1.0, y), new Point(screen.Viewport.Width * 0.8, y), 0, 250, call);
    }

    public override void Home(Call call)
    {
        Act(new JsonObject { ["op"] = "home" }, call);
        // The app stays in front until it has shrunk into its icon. iOS takes no home press under a system alert, which
        // puts SpringBoard in front as the home screen does.
        var left = AfterInput(() =>
            call.Until(s_change, CoreSettle.BoundsGap, () => ForegroundApp(call) is null ? s_found : null)
        );
        if (left is not null)
        {
            _client.Restore = null;
            return;
        }

        throw new DriverFailureException(
            DriverFailure
                .Engine($"{call.Label}: the app stayed in front")
                .WithHint("answer the system alert first, if one is up")
                .AsDelivered()
        );
    }

    public override void PressButton(HardwareButton button, Call call) =>
        Act(new JsonObject { ["op"] = "press_button", ["button"] = Wire(button) }, call);

    public override void Alert(AlertAction action, Call call)
    {
        var up = Watch(s_alert, call, screen =>
            Tree.Alert(screen.Nodes) is { } found ? Tuple.Create(found, screen) : null
        );
        if (up is null)
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotFound,
                    $"{call.Label}: no alert is on the screen"
                ).AsRetryable()
            );
        }

        var (at, screen) = up;
        var buttons = screen
            .Nodes.Take(IosTree.SubtreeEnds(screen.Nodes)[at])
            .Skip(at)
            .Where(node => node.Role == "Button" && node.Enabled && !node.Rect.IsEmpty)
            .ToList();
        var labels = buttons.Select(button => button.Label ?? "").ToList();
        var chosen = Answer(labels, action)
            ?? throw new DriverFailureException(NotActionable($"{call.Label}: the alert has no button"));
        var target = new NodeTarget
        {
            Role = buttons[chosen].Role,
            Identifier = buttons[chosen].Identifier,
            Label = buttons[chosen].Label,
            Rect = buttons[chosen].Rect,
        };
        var shown = AlertText(screen);
        // An alert grows as it appears, and a tap on its first frame misses the button.
        var point = Place(target, call);
        // Another alert may offer the same button for something else.
        if (!AlertText(Look(s_whole, call)).SequenceEqual(shown))
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotFound,
                    $"{call.Label}: the alert went away before \"{target.Label}\" was tapped"
                ).AsRetryable()
            );
        }

        // iOS drops a touch on a system alert that has just come up, so one that stayed as it was is tapped once more.
        for (var again = 0; again < 2; again++)
        {
            After(again > 0, () => Touch(point, call));
            object? Gone(RawSnapshot screen) => AlertText(screen).SequenceEqual(shown) ? null : s_found;
            if (AfterInput(() => Watch(s_change, call, Gone)) is not null)
            {
                return;
            }
        }

        throw new DriverFailureException(
            DriverFailure.Engine($"{call.Label}: the alert stayed after a tap on \"{target.Label}\"").AsDelivered()
        );
    }

    public override bool IsLocked(Call call) => _host.IsLocked(call);

    public override void SetPermission(PermissionParams parameters, Call call) => _host.SetPermission(parameters, call);

    public override void SetLocation(LocationParams parameters, Call call) =>
        Act(
            new JsonObject
            {
                ["op"] = "set_location",
                ["latitude"] = parameters.Latitude,
                ["longitude"] = parameters.Longitude,
            },
            call
        );

    public override void ClearLocation(Call call) => Act(new JsonObject { ["op"] = "clear_location" }, call);

    public override void SetAppearance(Appearance appearance, Call call) =>
        Act(new JsonObject { ["op"] = "set_appearance", ["dark"] = appearance == Appearance.Dark }, call);

    public override void SetOrientation(Orientation orientation, Call call)
    {
        var raw = orientation switch
        {
            Orientation.Portrait => 1,
            Orientation.PortraitUpsideDown => 2,
            Orientation.LandscapeLeft => 3,
            _ => 4,
        };
        Act(new JsonObject { ["op"] = "set_orientation", ["orientation"] = raw }, call);
    }

    public override void ClearKeychain(Call call) => _host.ClearKeychain(call);

    public override string ReadClipboard(Call call) =>
        _host.ReadClipboard(call) ?? Read<string>(new JsonObject { ["op"] = "clipboard_read" }, call);

    public override void WriteClipboard(string text, Call call) =>
        Act(new JsonObject { ["op"] = "clipboard_write", ["text"] = text }, call);

    /// <summary>
    /// Splits text into parts of <paramref name="most"/> characters or fewer, after a space when there is one, so that no
    /// accent or joined emoji is torn from its letter.
    /// </summary>
    internal static List<string> SplitText(string text, int most)
    {
        var parts = new List<string>();
        var rest = text.AsSpan();
        while (true)
        {
            var limit = 0;
            var runes = 0;
            var afterSpace = -1;
            while (limit < rest.Length && runes < most)
            {
                Rune.DecodeFromUtf16(rest[limit..], out var rune, out var used);
                limit += used;
                runes++;
                if (Rune.IsWhiteSpace(rune))
                {
                    afterSpace = limit;
                }
            }

            if (limit >= rest.Length)
            {
                break;
            }

            var at = afterSpace >= 0 ? afterSpace : limit;
            parts.Add(rest[..at].ToString());
            rest = rest[at..];
        }

        if (rest.Length != 0)
        {
            parts.Add(rest.ToString());
        }

        return parts;
    }

    /// <summary>
    /// Which button of an alert to press. The label decides, since iOS puts the button that agrees on either side; in a
    /// language it does not know, the place that iOS gives it most often does.
    /// </summary>
    internal static int? Answer(IReadOnlyList<string> labels, AlertAction action)
    {
        if (labels.Count == 0)
        {
            return null;
        }

        var last = labels.Count - 1;
        // Two buttons are side by side, the one that agrees last. More are in a column, the one that cancels last.
        var placed = action switch
        {
            AlertAction.Accept when last > 1 => 0,
            AlertAction.Dismiss when last < 2 => 0,
            _ => last,
        };
        return IosTree.AlertButton(labels, action) ?? placed;
    }

    /// <summary>The size of an image, from its header.</summary>
    internal static (uint Width, uint Height)? ImageSize(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("\u0089PNG\r\n\u001a\n"u8[1..]) && data[0] == 0x89)
        {
            return data.Length >= 24
                ? (BinaryPrimitives.ReadUInt32BigEndian(data[16..]), BinaryPrimitives.ReadUInt32BigEndian(data[20..]))
                : null;
        }

        var at = 2;
        while (true)
        {
            if (at + 4 > data.Length || data[at] != 0xFF)
            {
                return null;
            }

            if (data[at + 1] is >= 0xC0 and <= 0xC3)
            {
                return at + 9 <= data.Length
                    ? (
                        BinaryPrimitives.ReadUInt16BigEndian(data[(at + 7)..]),
                        BinaryPrimitives.ReadUInt16BigEndian(data[(at + 5)..])
                    )
                    : null;
            }

            at += 2 + BinaryPrimitives.ReadUInt16BigEndian(data[(at + 2)..]);
        }
    }

    internal static Typed Compare(string now, string old, string text)
    {
        // A line break at the end sends the text off, or leaves the field.
        var (typed, wanted) = (text, text.TrimEnd('\n'));
        if (now == wanted)
        {
            return Typed.Whole;
        }

        if (now.Length == 0)
        {
            return wanted.Length < typed.Length || wanted.Trim().Length == 0 ? Typed.Whole : Typed.Nothing;
        }

        if (
            now.StartsWith(wanted, StringComparison.Ordinal)
            && old.EndsWith(now[wanted.Length..], StringComparison.Ordinal)
        )
        {
            return Typed.KeptOld;
        }

        return Typing.Kept(now, old, wanted).Kind switch
        {
            KeptKind.Whole => Typed.Whole,
            KeptKind.Unsure => Typed.Unsure(now),
            KeptKind.Old => Typed.KeptOld,
            KeptKind.Start => Typed.Start(now),
            _ => Typed.LostKeys,
        };
    }

    private static DriverFailure NotActionable(string message) => new(DriverErrorCode.ElementNotActionable, message);

    /// <summary>.NET-only: an enum as it crosses, by its converter.</summary>
    private static JsonNode? Wire<T>(T value) => JsonSerializer.SerializeToNode(value);

    /// <summary>What an action does until the input goes out can be done again; what fails later cannot.</summary>
    private static T AfterInput<T>(Func<T> step)
    {
        try
        {
            return step();
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    private static void AfterInput(Action step) =>
        AfterInput(() =>
        {
            step();
            return s_found;
        });

    /// <summary><see cref="AfterInput(Action)"/> when some of it already went out.</summary>
    private static void After(bool sent, Action step)
    {
        if (sent)
        {
            AfterInput(step);
        }
        else
        {
            step();
        }
    }

    private static T After<T>(bool sent, Func<T> step) => sent ? AfterInput(step) : step();

    /// <summary>The text field at a point: the innermost, or the one with the focus around it.</summary>
    private static int? FieldAt(RawSnapshot screen, Point point)
    {
        var nodes = screen.Nodes;
        var at = -1;
        for (var index = nodes.Count - 1; index >= 0; index--)
        {
            if (Tree.TakesText(nodes[index].Role) && nodes[index].Rect.Contains(point))
            {
                at = index;
                break;
            }
        }

        if (at < 0)
        {
            return null;
        }

        var ends = IosTree.SubtreeEnds(nodes);
        // Safari's address field has another inside it, which never gets the focus.
        for (var outer = at - 1; outer >= 0; outer--)
        {
            if (nodes[outer].Focused && Tree.TakesText(nodes[outer].Role) && at < ends[outer])
            {
                return outer;
            }
        }

        return at;
    }

    /// <summary>What has the focus, other than a key of the keyboard.</summary>
    private static int? InFocus(RawSnapshot screen)
    {
        for (var at = screen.Nodes.Count - 1; at >= 0; at--)
        {
            if (screen.Nodes[at].Focused && !screen.Nodes[at].OnKeyboard)
            {
                return at;
            }
        }

        return null;
    }

    private static Naming? HolderOf(RawSnapshot screen) =>
        InFocus(screen) is { } at ? Naming.Of(screen.Nodes, at) : null;

    private static DriverFailure TakesNone(Call call) =>
        NotActionable($"{call.Label}: the field took none of the text")
            .WithHint("check what the field accepts, and fill it with that");

    /// <summary>Whether the field at a point is the one a text is for. A secret goes to that alone, and only while it still hides it.</summary>
    private static bool IsMeant(RawSnapshot screen, Point point, FillParams parameters)
    {
        if (parameters.Target is not { } target)
        {
            return true;
        }

        var nodes = screen.Nodes;
        if (target.Find(nodes) is not { } found || !found.Rect.Contains(point))
        {
            return false;
        }

        if (!parameters.Sensitive)
        {
            return true;
        }

        if (FieldAt(screen, point) is not { } field)
        {
            return !Tree.TakesText(target.Role);
        }

        var ends = IosTree.SubtreeEnds(nodes);
        bool Holds(int outer, int inner) => inner >= outer && inner < ends[outer];
        var isSame = false;
        for (var at = 0; at < nodes.Count; at++)
        {
            if (ReferenceEquals(nodes[at], found))
            {
                isSame = Holds(at, field) || Holds(field, at);
                break;
            }
        }

        return (isSame || !Tree.TakesText(target.Role)) && (nodes[field].Secure || target.Role != "SecureTextField");
    }

    private static DriverFailureException LostFocus(Call call) =>
        new(NotActionable($"{call.Label}: the field lost the focus while its text was replaced"));

    /// <summary>The field that has the focus. A field may move as the keyboard comes up, so the point it was tapped at comes second.</summary>
    private static RawNode? ActiveField(RawSnapshot screen, Point point) =>
        screen.Nodes.LastOrDefault(node => node.Focused && Tree.TakesText(node.Role))
        ?? (FieldAt(screen, point) is { } at ? screen.Nodes[at] : null);

    /// <summary>What a field holds; a placeholder is nothing.</summary>
    private static string ShownText(RawNode field) => field.HintShowing ? "" : field.Value ?? "";

    /// <summary>The middle of the part of a field that is on the screen and above the keyboard.</summary>
    private static Point OverlapCenter(Rect field, RawSnapshot screen)
    {
        var bottom =
            screen.Keyboard is KeyboardInfo.Visible(var frame) && frame.Y > field.Y ? frame.Y : screen.Viewport.Height;
        var (top, end) = (Math.Max(field.Y, 0.0), Math.Min(field.Y + field.Height, bottom));
        return new Point(field.Center().X, (top + end) / 2.0);
    }

    /// <summary>Everything the alert on the screen says, since the next one may have the same title. Empty when none is up.</summary>
    private static List<(string Role, string? Label)> AlertText(RawSnapshot screen)
    {
        var nodes = screen.Nodes;
        return Tree.Alert(nodes) is { } at
            ? nodes.Take(IosTree.SubtreeEnds(nodes)[at]).Skip(at).Select(node => (node.Role, node.Label)).ToList()
            : [];
    }

    private static object? HasFocus(RawSnapshot screen) =>
        screen.Keyboard is KeyboardInfo.Visible || InFocus(screen) is not null ? s_found : null;

    /// <summary>Waits until the app is in front, or behind nothing but a system alert.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a screen that does not answer is no alert")]
    private static Front WaitForFront(Client client, string bundleId, Call call)
    {
        var started = Call.Now;
        Front Foreground(string? app)
        {
            var request = new JsonObject { ["op"] = "foreground_app" };
            if (app is not null)
            {
                request["app"] = app;
            }

            return client.Send(Effect.Read, request, call).Read<Front>();
        }

        return call.Until(s_launch, TimeSpan.FromMilliseconds(15), () =>
        {
            var front = Foreground(null);
            if (front.BundleId == bundleId)
            {
                return front;
            }

            // SpringBoard is in front while the app opens too, when the app already says it is in the foreground.
            if (front.BundleId != Tree.Springboard || Call.Now - started <= s_alertAtLaunch)
            {
                return null;
            }

            // Neither may answer while the two change places, which is no alert.
            Capture? screen = null;
            try
            {
                screen = client.Send(Effect.Read, new JsonObject { ["op"] = "snapshot" }, call).Read<Capture>();
            }
            catch (DriverFailureException)
            {
                // No alert.
            }

            var covered = Foreground(bundleId);
            var alert = screen is not null && Tree.Alert(screen.IntoSnapshot(0.0).Nodes) is not null;
            return alert && covered.BundleId == bundleId ? covered : null;
        }) ?? throw new DriverFailureException(new DriverFailure(DriverErrorCode.AppNotOpen, $"{call.Label}: {bundleId} started and did not come to the front").WithHint("the app may have crashed as it started"));
    }

    /// <summary>A free point to start a drag from that pushes the keyboard down: in a scroller, above the keyboard, on no control.</summary>
    private static Point? DragStart(RawSnapshot screen, Rect keyboard)
    {
        var scrollers = screen
            .Nodes.Where(node => node.Scrollable && !node.OnKeyboard)
            .Select(node => node.Rect)
            .ToList();
        var controls = screen
            .Nodes.Where(node =>
                !node.OnKeyboard
                && (Tree.TakesText(node.Role) || node.Role is "Button" or "Switch" or "Slider" or "Link")
            )
            .Select(node => node.Rect)
            .ToList();
        for (var step = 1; step < 12; step++)
        {
            var y = keyboard.Y - (16.0 * step);
            if (y <= screen.Viewport.Height * 0.15)
            {
                break;
            }

            foreach (var x in (double[])[0.5, 0.25, 0.75, 0.1, 0.9])
            {
                var point = new Point(screen.Viewport.Width * x, y);
                if (scrollers.Exists(rect => rect.Contains(point)) && !controls.Exists(rect => rect.Contains(point)))
                {
                    return point;
                }
            }
        }

        return null;
    }

    /// <summary>Forgets an app that was ended or removed, which a failure may have done all the same.</summary>
    private void Forget(string bundleId, Action step)
    {
        var kept = false;
        try
        {
            step();
        }
        catch (DriverFailureException failure) when (!failure.Failure.Delivered)
        {
            kept = true;
            throw;
        }
        finally
        {
            if (!kept && _app == bundleId)
            {
                _app = null;
                _client.Restore = null;
            }
        }
    }

    private T Read<T>(JsonObject request, Call call)
        where T : notnull => _client.Send(Effect.Read, request, call).Read<T>();

    private Reply Act(JsonObject request, Call call) => _client.Send(Effect.Act, request, call);

    private RawSnapshot CaptureScreen(string? app, SnapshotParams parameters, Call call)
    {
        var started = Call.Now;
        var request = new JsonObject { ["op"] = "snapshot", ["maxChildren"] = parameters.MaxChildren ?? 0 };
        if (parameters.MaxDepth is { } depth)
        {
            request["levels"] = depth == uint.MaxValue ? depth : depth + 1;
        }

        if (app is not null)
        {
            request["app"] = app;
        }

        while (true)
        {
            try
            {
                return Read<Capture>(request, call).IntoSnapshot((Call.Now - started).TotalMilliseconds);
            }
            // An app that just started, or is busy, does not answer accessibility yet.
            catch (DriverFailureException failure)
                when (failure.Failure.Message.Contains("kAXError", StringComparison.Ordinal)
                    && Call.Now - started < s_accessible
                )
            {
                call.Wait(CoreSettle.BoundsGap);
            }
        }
    }

    /// <summary>The screen as the user sees it. While a system alert is up, SpringBoard is the app in front, and its tree holds
    /// the home screen instead of the app that the alert covers.</summary>
    private RawSnapshot Look(SnapshotParams parameters, Call call)
    {
        var started = Call.Now;
        var front = CaptureScreen(null, parameters, call);
        var web = Tree.HasWebContent(front.Nodes);
        if (web && !_web)
        {
            _web = true;
            // The first read of a web page makes WebKit prepare it, and gives frames that start at the page and not the screen.
            call.Wait(s_webPage);
            front = CaptureScreen(null, parameters, call);
        }

        _web = web;
        if (front.AppBundleId != Tree.Springboard)
        {
            return front;
        }

        if (front.Truncated && Tree.Alert(front.Nodes) is null)
        {
            var whole = CaptureScreen(null, s_whole, call);
            if (whole.AppBundleId == Tree.Springboard && Tree.Alert(whole.Nodes) is not null)
            {
                front = whole;
            }
        }

        if (Tree.Alert(front.Nodes) is not { } alert)
        {
            return front;
        }

        var known = _app;
        var covered = Read<Front>(new JsonObject { ["op"] = "foreground_app", ["app"] = known }, call);
        var under = known is not null && known == covered.BundleId ? CaptureScreen(known, parameters, call) : null;
        var shown = Tree.Over(under, front, alert);
        if (under is null)
        {
            shown = shown with
            {
                Truncated = true,
                Warnings = [.. shown.Warnings, "a system alert covers the app, whose own elements were not read"],
            };
        }

        return shown with
        {
            CaptureMs = (Call.Now - started).TotalMilliseconds,
        };
    }

    /// <summary>Where to act: the center the element has once it holds still, or the point as given.</summary>
    private Point Aim(Point point, NodeTarget? target, Call call) => target is null ? point : Place(target, call);

    /// <summary>The center of an element that holds still and that a tap reaches.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a picture that cannot be read is no reason not to tap")]
    private Point Place(NodeTarget target, Call call)
    {
        var screen = Look(s_whole, call);
        var read = true;
        var rect = CoreSettle.WaitUntilInPlace(new BoundsTracker(screen.Viewport), call, () =>
        {
            if (!read)
            {
                screen = Look(s_whole, call);
            }

            read = false;
            return target.Find(screen.Nodes) is { } found ? Seen.From(found) : null;
        });
        if (Tree.IsPresented(screen.Nodes, rect))
        {
            // The picture only says when, so one that cannot be read is no reason not to tap.
            try
            {
                Settle(s_comeIn, call);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.EngineFailure) { }
        }

        return rect.Center();
    }

    /// <summary>Reads the screen until <paramref name="found"/> answers, for <paramref name="limit"/> at most.</summary>
    private T? Watch<T>(TimeSpan limit, Call call, Func<RawSnapshot, T?> found)
        where T : class => call.Until(limit, CoreSettle.BoundsGap, () => found(Look(s_whole, call)));

    private void Touch(Point point, Call call) =>
        Act(
            new JsonObject
            {
                ["op"] = "tap",
                ["x"] = point.X,
                ["y"] = point.Y,
            },
            call
        );

    private void NeedFocus(Call call)
    {
        if (Watch(s_redraws, call, HasFocus) is null)
        {
            throw new DriverFailureException(
                NotActionable($"{call.Label}: no field has the focus").WithHint("tap the field first, or fill it")
            );
        }
    }

    /// <summary>Presses backspace <paramref name="erase"/> times, then types. The keys go to whatever has the focus, so a text that
    /// is for one <paramref name="field"/> goes on only while that has it.</summary>
    private void EnterText(string text, int erase, bool sensitive, uint? keyDelayMs, Filled? field, Call call)
    {
        var rate = keyDelayMs is { } delay ? Math.Max(1000 / Math.Max(delay, 1), 1) : TypingRate;
        // A cancel stops the text between two requests, so a slow one is cut into shorter parts.
        var chunk = (int)Math.Min(TypingChunk, rate);
        var backspaces = new string('\b', erase);
        var parts = new List<(string Text, uint Rate)>();
        if (keyDelayMs is null && erase <= FewBackspaces)
        {
            // One request ends sooner than two, even at the slower rate.
            parts.AddRange(SplitText(backspaces + text, chunk).Select(part => (part, rate)));
        }
        else
        {
            parts.Add((backspaces, ErasingRate));
            parts.AddRange(SplitText(text, chunk).Select(part => (part, rate)));
        }

        var position = 0;
        foreach (var (part, at) in parts.Where(part => part.Text.Length != 0))
        {
            if (position > 0 && field is not null)
            {
                AfterInput(() => NeedField(field, call));
            }

            After(position > 0, () => Act(
                    new JsonObject
                    {
                        ["op"] = "type_text",
                        ["text"] = part,
                        ["rate"] = at,
                        ["sensitive"] = sensitive,
                    },
                    call
                ));
            position++;
        }
    }

    private void NeedField(Filled field, Call call)
    {
        StrongBox<bool>? Holds(RawSnapshot screen)
        {
            var holds = field.Find(screen) is not null;
            return holds || InFocus(screen) is not null ? new StrongBox<bool>(holds) : null;
        }

        if (Watch(s_redraws, call, Holds)?.Value != true)
        {
            throw LostFocus(call);
        }
    }

    /// <summary>Taps a field until it has the focus, and answers the screen then. An app that still loads loses the first tap, and
    /// a second one on a field only moves its caret. A secret goes to the field at the point and to no other.</summary>
    private RawSnapshot Focus(RawSnapshot before, Point point, bool sensitive, Call call)
    {
        var had = HolderOf(before);
        var wanted = FieldAt(before, point) is { } at ? Naming.Of(before.Nodes, at) : null;
        // The app may hand the focus to another field than the one at the point, as a search bar does. A field that had it
        // all along got it from no tap.
        Tuple<bool, RawSnapshot>? Focused(RawSnapshot screen)
        {
            if (HolderOf(screen) is not { } has)
            {
                return null;
            }

            var right = wanted == has;
            return had != has || right ? Tuple.Create(right, screen) : null;
        }

        Touch(point, call);
        var found = AfterInput(() => Watch(s_focus, call, Focused));
        if (found is null)
        {
            AfterInput(() => Touch(point, call));
            found = AfterInput(() => Watch(s_focus, call, Focused));
        }

        if (found is var (isWanted, screen))
        {
            if (sensitive && !isWanted)
            {
                throw new DriverFailureException(
                    NotActionable(
                            $"{call.Label}: a tap on the element gave another field the focus, and a secret goes to no other field"
                        )
                        .WithHint("fill the field that takes the focus")
                        .AsDelivered()
                );
            }

            return screen;
        }

        throw new DriverFailureException(
            NotActionable($"{call.Label}: a tap on the element gave no field the focus")
                .WithHint("fill a text field")
                .AsDelivered()
        );
    }

    /// <summary>
    /// Empties the field that has the focus. Four taps select a paragraph, which is all that a field of one line has.
    ///
    /// Command-A would select everything at once, but iOS takes it for a hardware keyboard's, hides its own keyboard for
    /// more than a second, and loses what is typed until then.
    /// </summary>
    private void ClearField(Filled field, Call call)
    {
        for (var left = MostParagraphs; left >= 0; left--)
        {
            var erased = left < MostParagraphs;
            var screen = After(erased, () => Look(s_whole, call));
            var found = field.Find(screen)
                ?? throw (erased ? new DriverFailureException(LostFocus(call).Failure.AsDelivered()) : LostFocus(call));
            var before = ShownText(found);
            if (before.Length == 0)
            {
                return;
            }

            if (left == 0)
            {
                break;
            }

            After(erased, () => EraseParagraph(OverlapCenter(found.Rect, screen), call));
            object? Changed(RawSnapshot screen) =>
                field.Find(screen) is { } now && ShownText(now) == before ? null : s_found;
            if (AfterInput(() => Watch(s_change, call, Changed)) is null)
            {
                break;
            }
        }

        throw new DriverFailureException(NotActionable($"{call.Label}: the field kept the text it had").AsDelivered());
    }

    private void EraseParagraph(Point at, Call call)
    {
        Act(
            new JsonObject
            {
                ["op"] = "multi_tap",
                ["x"] = at.X,
                ["y"] = at.Y,
                ["count"] = 4,
            },
            call
        );
        AfterInput(() =>
            Act(
                new JsonObject
                {
                    ["op"] = "type_text",
                    ["text"] = "\b",
                    ["rate"] = TypingRate,
                    ["sensitive"] = false,
                },
                call
            )
        );
    }

    /// <summary>How many characters the password field holds, and null once it has no focus.</summary>
    private int? SecretLength(Filled field, Call call)
    {
        var capture = Read<Capture>(new JsonObject { ["op"] = "snapshot", ["maxChildren"] = 0 }, call);
        var length = capture.SecretLength(field.Point);
        return field.Find(capture.IntoSnapshot(0.0)) is null ? null : length;
    }

    /// <summary>Whether the password field empties while the app catches up with the keys.</summary>
    private bool SecretIsGone(Filled field, Call call) => call.Until(s_change, CoreSettle.BoundsGap, () =>
        {
            var length = SecretLength(field, call) ?? throw LostFocus(call);
            return length == 0 ? s_found : null;
        }) is not null;

    /// <summary>
    /// Empties the password field that has the focus, and makes sure of it before anything is typed. Backspaces do for a
    /// caret at the end; one inside the text leaves what is after it, which only a selection takes along.
    ///
    /// <paramref name="sensitive"/> is about the text to come: a runner that cannot type it says so before the old one is gone.
    /// </summary>
    private void ClearSecret(Filled field, bool sensitive, Call call)
    {
        var length = SecretLength(field, call) ?? throw LostFocus(call);
        length = length == 0 ? LongestSecret : Math.Min(length, MostBackspaces);
        Act(
            new JsonObject
            {
                ["op"] = "type_text",
                ["text"] = new string('\b', length),
                ["rate"] = ErasingRate,
                ["sensitive"] = sensitive,
            },
            call
        );
        AfterInput(() =>
        {
            for (var selection = 0; selection < MostSelections; selection++)
            {
                if (SecretIsGone(field, call))
                {
                    return;
                }

                var screen = Look(s_whole, call);
                var found = field.Find(screen) is { Secure: true } secure ? secure : throw LostFocus(call);
                EraseParagraph(OverlapCenter(found.Rect, screen), call);
            }

            if (!SecretIsGone(field, call))
            {
                throw new DriverFailureException(
                    NotActionable($"{call.Label}: the password field could not be emptied")
                );
            }
        });
    }

    /// <summary>Replaces what the field that has the focus holds. An app may give the focus to the next field once this one has
    /// its text, and nothing is checked, erased, or typed again from then on.</summary>
    private void ReplaceText(RawSnapshot screen, Point point, FillParams parameters, Call call)
    {
        var (text, sensitive, keyDelayMs) = (parameters.Text, parameters.Sensitive, parameters.KeyDelayMs);
        uint? slowly = Math.Max(keyDelayMs ?? 0, SlowDelayMs);
        var field = Filled.Of(screen, point);
        var found = field.Find(screen);
        if (found is { Secure: true })
        {
            // Dots may be the placeholder or a password.
            var showsDots = found.Placeholder is { } placeholder && placeholder.All(letter => letter == '\u2022');
            ReplaceSecret(field, !found.HintShowing || showsDots, parameters, slowly, call);
            return;
        }

        // A field that shows the words of its placeholder may hold them. No key erases them unasked, since an app may leave
        // a field on a backspace that finds it empty. Text that is typed next to them shows that they were there.
        if (found is { HintShowing: true } && text.Length == 0)
        {
            // Avoid placeholder-length backspace bursts (and single-digit OTP boxes) when clearing a hint-showing field;
            // one paragraph select+delete still clears a field whose real text equals a multi-character placeholder.
            if ((found.Value ?? "").EnumerateRunes().Count() > 1)
            {
                EraseParagraph(OverlapCenter(found.Rect, screen), call);
            }

            return;
        }

        var old = found?.Value ?? "";
        var mayBeEmpty = found is { HintShowing: true };
        var erase = mayBeEmpty ? 0 : old.EnumerateRunes().Count();
        var delay = keyDelayMs;
        string? unsure = null;
        if (erase <= MostBackspaces)
        {
            EnterText(text, erase, sensitive, delay, field, call);
            var typed = AfterInput(() => TypedText(text, old, field, call));
            switch (typed.Kind)
            {
                case TypedKind.Whole:
                    return;
                case TypedKind.Start:
                    AfterInput(() => Complete(text, typed.Held!, field, parameters, call));
                    return;
                case TypedKind.Nothing:
                    throw new DriverFailureException(TakesNone(call).AsDelivered());
                case TypedKind.LostKeys:
                    delay = slowly;
                    break;
                case TypedKind.Unsure:
                    (unsure, delay) = (typed.Held, slowly);
                    break;
                case TypedKind.KeptOld:
                default:
                    break;
            }
        }

        After(erase <= MostBackspaces, () => ClearField(field, call));
        AfterInput(() =>
        {
            while (true)
            {
                EnterText(text, 0, sensitive, delay, field, call);
                var typed = TypedText(text, "", field, call);
                switch (typed.Kind)
                {
                    case TypedKind.Whole:
                        return;
                    case TypedKind.Start:
                        Complete(text, typed.Held!, field, parameters, call);
                        return;
                    // The app shows the same again, so that is the form it gives the text.
                    case TypedKind.Unsure when unsure == typed.Held:
                        return;
                    case TypedKind.Unsure when unsure is null:
                        (unsure, delay) = (typed.Held, slowly);
                        break;
                    case TypedKind.Nothing:
                        throw new DriverFailureException(TakesNone(call));
                    case TypedKind.KeptOld or TypedKind.LostKeys when delay != slowly:
                        delay = slowly;
                        break;
                    default:
                        throw new DriverFailureException(Typing.Incomplete(call.Label));
                }

                ClearField(field, call);
            }
        });
    }

    private void ReplaceSecret(Filled field, bool filled, FillParams parameters, uint? slowly, Call call)
    {
        var (text, sensitive) = (parameters.Text, parameters.Sensitive);
        if (filled)
        {
            ClearSecret(field, sensitive, call);
        }

        After(filled, () => EnterText(text, 0, sensitive, parameters.KeyDelayMs, field, call));
        AfterInput(() =>
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (SecretTooShort(text, field, call) is not { } held)
                {
                    return;
                }

                var next = string.Concat(text.EnumerateRunes().Skip(held).Take(1));
                EnterText(next, 0, sensitive, slowly, field, call);
                var changed = call.Until(s_full, CoreSettle.BoundsGap, () =>
                {
                    var now = SecretLength(field, call);
                    return now != held ? new StrongBox<int?>(now) : null;
                });
                // A field that is full takes no more, nor does one that lost the focus. Any other lost a key, and a
                // password does not tell which.
                if (changed?.Value is null)
                {
                    return;
                }

                if (attempt == 0)
                {
                    ClearSecret(field, sensitive, call);
                    EnterText(text, 0, sensitive, slowly, field, call);
                }
            }

            throw new DriverFailureException(Typing.Incomplete(call.Label));
        });
    }

    /// <summary>Goes on with a text whose start alone the field shows. A field that is full takes not one character more, and then
    /// has all it is going to.</summary>
    private void Complete(string text, string held, Filled field, FillParams parameters, Call call)
    {
        var kept = Typing.Kept(held, "", text);
        if (kept.Kind != KeptKind.Start)
        {
            return;
        }

        var missing = kept.Rest!;
        var first = missing.Length == 0 ? 0 : Rune.GetRuneAt(missing, 0).Utf16SequenceLength;
        var (next, rest) = (missing[..first], missing[first..]);
        var (sensitive, keyDelayMs) = (parameters.Sensitive, parameters.KeyDelayMs);
        EnterText(next, 0, sensitive, keyDelayMs, field, call);
        StrongBox<bool>? Changed(RawSnapshot screen) =>
            field.Find(screen) is { } now && ShownText(now) == held
                ? null
                : new StrongBox<bool>(field.Find(screen) is not null);
        if (Watch(s_full, call, Changed)?.Value != true)
        {
            return;
        }

        EnterText(rest, 0, sensitive, keyDelayMs, field, call);
        var typed = TypedText(text, "", field, call);
        if (typed.Kind == TypedKind.Whole)
        {
            return;
        }

        if (typed.Kind != TypedKind.Unsure)
        {
            throw new DriverFailureException(Typing.Incomplete(call.Label));
        }

        // A key that was lost, or one of a kind that the field drops. All of the text typed anew tells.
        ClearField(field, call);
        uint? slowly = Math.Max(keyDelayMs ?? 0, SlowDelayMs);
        EnterText(text, 0, sensitive, slowly, field, call);
        var again = TypedText(text, "", field, call);
        if (again.Kind != TypedKind.Whole && again != typed)
        {
            throw new DriverFailureException(Typing.Incomplete(call.Label));
        }
    }

    /// <summary>What became of the text once the app caught up with the keys. An app may well show the new text in a form of its
    /// own, which is no reason to type it again. Upstream's <c>typed</c>.</summary>
    private Typed TypedText(string text, string old, Filled field, Call call)
    {
        (string Value, TimeSpan Since)? last = null;
        Typed? Settled(RawSnapshot screen)
        {
            if (field.Find(screen) is not { Secure: false } found)
            {
                return Typed.Whole;
            }

            var now = ShownText(found);
            // The text may be the words of the placeholder.
            if ((found.Value ?? "") == text)
            {
                return Typed.Whole;
            }

            if (last is { } seen && seen.Value == now)
            {
                var typed = Compare(now, old, text);
                var limit = typed.Kind == TypedKind.Nothing ? s_takesNone : s_caughtUp;
                return Call.Now - seen.Since >= limit ? typed : null;
            }

            last = (now, Call.Now);
            return null;
        }

        return Watch(s_focus + s_takesNone, call, Settled) ?? Typed.Whole;
    }

    /// <summary>How many characters a password field holds when they are fewer than were typed. An empty one was sent off, or
    /// does not say.</summary>
    private int? SecretTooShort(string text, Filled field, Call call)
    {
        var all = text.TrimEnd('\n').EnumerateRunes().Count();
        (int Length, TimeSpan Since)? last = null;
        var settled = call.Until(s_focus, CoreSettle.BoundsGap, () =>
        {
            if (SecretLength(field, call) is not { } held || held >= all)
            {
                return new StrongBox<int?>(null);
            }

            if (last is { } seen && seen.Length == held)
            {
                return Call.Now - seen.Since >= s_caughtUp ? new StrongBox<int?>(held > 0 ? held : null) : null;
            }

            last = (held, Call.Now);
            return null;
        });
        return settled?.Value;
    }

    /// <summary>Swipes over the screen without a target.</summary>
    private void Stroke(Point from, Point to, uint holdMs, uint durationMs, Call call) =>
        Act(
            new JsonObject
            {
                ["op"] = "drag",
                ["x"] = from.X,
                ["y"] = from.Y,
                ["toX"] = to.X,
                ["toY"] = to.Y,
                ["holdMs"] = holdMs,
                ["durationMs"] = Math.Max(durationMs, 1),
            },
            call
        );

    private byte[] Image(ImageFormat format, double quality, Call call)
    {
        var request = new JsonObject
        {
            ["op"] = "screenshot",
            ["format"] = format == ImageFormat.Png ? "png" : "jpeg",
            ["quality"] = quality,
        };
        return _client.Send(Effect.Read, request, call).Blob;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _client.Dispose();
        }
    }

    /// <summary>The app in front, as the runner says it.</summary>
    private sealed record Front
    {
        public required string BundleId { get; init; }

        public required long Pid { get; init; }

        // The runner has no process id to give when it uses public XCTest alone.
        public ForegroundAppInfo Info() =>
            new() { BundleId = BundleId, Pid = Pid is > 0 and <= uint.MaxValue ? (uint)Pid : null };
    }

    /// <summary>What an element is called, which it keeps while it moves and its text changes.</summary>
    /// <param name="Role">Its role.</param>
    /// <param name="Identifier">Its identifier.</param>
    /// <param name="Label">Its label.</param>
    /// <param name="Placeholder">Its placeholder.</param>
    /// <param name="Position">Its place among the elements that are called the same.</param>
    private sealed record Naming(string Role, string? Identifier, string? Label, string? Placeholder, int Position)
    {
        public static Naming Of(IReadOnlyList<RawNode> nodes, int at)
        {
            var node = nodes[at];
            var position = nodes
                .Take(at)
                .Count(other =>
                    other.Role == node.Role
                    && other.Identifier == node.Identifier
                    && other.Label == node.Label
                    && other.Placeholder == node.Placeholder
                );
            return new Naming(node.Role, node.Identifier, node.Label, node.Placeholder, position);
        }
    }

    /// <summary>The field that a text goes into, told from every other one for as long as it keeps the focus.</summary>
    /// <param name="Holder">What had the focus when the text was typed: the field, or something around it.</param>
    /// <param name="Point">Where the field was tapped.</param>
    private sealed record Filled(Naming? Holder, Point Point)
    {
        public static Filled Of(RawSnapshot screen, Point point) => new(HolderOf(screen), point);

        /// <summary>The field on a later screen, and null once something else has the focus, or nothing.</summary>
        public RawNode? Find(RawSnapshot screen) => HolderOf(screen) == Holder ? ActiveField(screen, Point) : null;
    }
}

internal enum TypedKind
{
    /// <summary>All of the text, or what the app made of it.</summary>
    Whole,

    /// <summary>The start of the text, which <see cref="Typed.Held"/> is.</summary>
    Start,

    /// <summary>The end of the old text after it, or the old text alone.</summary>
    KeptOld,

    /// <summary>Only some of the text, or all of it in another order.</summary>
    LostKeys,
    Nothing,

    /// <summary><see cref="Typed.Held"/>, which is either the form the app gives the text or what is left of it.</summary>
    Unsure,
}

/// <summary>What a field that should hold the text alone has in it. Upstream's <c>Typed</c>.</summary>
internal sealed record Typed(TypedKind Kind, string? Held = null)
{
    public static Typed Whole { get; } = new(TypedKind.Whole);

    public static Typed KeptOld { get; } = new(TypedKind.KeptOld);

    public static Typed LostKeys { get; } = new(TypedKind.LostKeys);

    public static Typed Nothing { get; } = new(TypedKind.Nothing);

    public static Typed Start(string held) => new(TypedKind.Start, held);

    public static Typed Unsure(string held) => new(TypedKind.Unsure, held);
}
