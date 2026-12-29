// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using AxApp = E2E.MobileExperimental.Core.IosSim.Accessibility.App;
using AxElements = E2E.MobileExperimental.Core.IosSim.Accessibility.Elements;
using CoreSeen = E2E.MobileExperimental.Core.Seen;
using SettleCore = E2E.MobileExperimental.Core.Settle;
using SimAccessibility = E2E.MobileExperimental.Core.IosSim.Accessibility;
using SimDevice = E2E.MobileExperimental.Core.IosSim.Device;
using SimFirstKeyboards = E2E.MobileExperimental.Core.IosSim.Session.FirstKeyboards;
using SimHid = E2E.MobileExperimental.Core.IosSim.Hid;
using SimPasteboard = E2E.MobileExperimental.Core.IosSim.Pasteboard;
using SimPulse = E2E.MobileExperimental.Core.IosSim.Pulse;
using SimScreen = E2E.MobileExperimental.Core.IosSim.Screen;
using SimStatusBar = E2E.MobileExperimental.Core.IosSim.Session.StatusBar;

namespace E2E.MobileExperimental.Core.IosSim;

// One open simulator: every operation of the driver, made of the parts beside this file. Upstream's `ios_sim/session.rs`.

internal sealed class Session : MobileSession
{
    private const string LockState = "com.apple.springboard.lockstate";
    private const string ScreenOff = "com.apple.springboard.hasBlankedScreen";

    /// <summary>A screen nothing was drawn on for this long has nothing in motion.</summary>
    private static readonly TimeSpan s_atRest = TimeSpan.FromMilliseconds(100);

    /// <summary>How long an aimed touch waits for motion on the screen to end, when the element itself holds still.</summary>
    private static readonly TimeSpan s_motionLimit = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// How long an aimed touch waits for a view controller to come or go. UIKit's own take about half a second, and one that
    /// never ends must not hold up a test.
    /// </summary>
    private static readonly TimeSpan s_transition = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long a list may coast on after a fling. A touch meanwhile only stops it, and WebKit reports where its elements are
    /// too seldom to tell from that whether they move.
    /// </summary>
    private static readonly TimeSpan s_coast = TimeSpan.FromMilliseconds(3000);

    /// <summary>
    /// The same after a slow swipe, which sets a list in motion only when it dragged it past its end. It springs back for about
    /// 650 ms.
    /// </summary>
    private static readonly TimeSpan s_springsBack = TimeSpan.FromMilliseconds(1000);

    /// <summary>
    /// How long after the last action a focused field may still bring the keyboard. On a screen that is pushed, one that takes
    /// the focus by itself has it about 400 ms before the keyboard, which is there 1.2 s after the tap.
    /// </summary>
    private static readonly TimeSpan s_callsKeyboard = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// How long a status bar that was set has to draw nothing to be done. It moves its icons in for up to 820 ms, with pauses
    /// of up to 96 ms.
    /// </summary>
    private static readonly TimeSpan s_statusBarQuiet = TimeSpan.FromMilliseconds(200);

    /// <summary>How long a screenshot waits for that. A spinner in the app never lets the screen go quiet.</summary>
    private static readonly TimeSpan s_statusBarLimit = TimeSpan.FromMilliseconds(1500);

    /// <summary>How long an app may take to answer when nothing holds it up.</summary>
    private static readonly TimeSpan s_atOnce = TimeSpan.FromMilliseconds(50);

    /// <summary>The same for <c>Pulse</c>, which has no work of its own to finish first.</summary>
    private static readonly TimeSpan s_pulseAtOnce = TimeSpan.FromMilliseconds(8);

    /// <summary>How long one that is held up is waited for.</summary>
    private static readonly TimeSpan s_heldUp = TimeSpan.FromSeconds(3);

    /// <summary>How old a snapshot may be for a touch to rely on it. An element can go without anything being drawn.</summary>
    private static readonly TimeSpan s_fresh = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How old the last read may be for a snapshot to be made of it, when nothing was drawn since. A caller that finds an
    /// element and then acts on it takes two in a row.
    /// </summary>
    private static readonly TimeSpan s_sameMoment = TimeSpan.FromMilliseconds(60);

    /// <summary>How long after an input an app may show what it did without a frame that tells.</summary>
    private static readonly TimeSpan s_reaction = TimeSpan.FromMilliseconds(100);

    /// <summary>How long an element may be missing before it counts as gone. A screen that comes in can drop its elements for a moment.</summary>
    private static readonly TimeSpan s_gone = TimeSpan.FromSeconds(1);

    /// <summary>How long a field gets to take the focus after a tap.</summary>
    private static readonly TimeSpan s_takesFocus = TimeSpan.FromSeconds(2);

    /// <summary>The same for a field of a web page, before it is tapped again. A page that still loads can ignore the first tap.</summary>
    private static readonly TimeSpan s_pageTakesFocus = TimeSpan.FromSeconds(1);

    /// <summary>How long an app that just started may leave its first tree unanswered.</summary>
    private static readonly TimeSpan s_firstAnswer = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long after a hardware keyboard left iOS brings the software one back for a field with the focus, also when it was
    /// dismissed or called back before that. A key that dismisses it just then does nothing.
    /// </summary>
    private static readonly TimeSpan s_restoresKeyboard = TimeSpan.FromMilliseconds(1500);

    /// <summary>How long after a change of its permission iOS may take to end an app. It takes about 120 ms, and for some it never does.</summary>
    private static readonly TimeSpan s_permissionEnd = TimeSpan.FromMilliseconds(500);

    /// <summary>How long putting a setting back may take once the call it belongs to has no time left.</summary>
    private static readonly TimeSpan s_restoreLimit = TimeSpan.FromSeconds(5);

    private const byte DefaultQuality = 80;

    private readonly Worker<State> _worker;

    private Session(Worker<State> worker) => _worker = worker;

    public static DeviceInfo Boot(string udid, Call call)
    {
        var device = Simulators.Connect().Find(udid);
        device.Boot(call);
        return device.Info();
    }

    public static OpenedSession Open(string udid, Claim claim, Call call)
    {
        var touched = new AtomicBool();
        var worker = Worker<State>.Start($"ios-sim-{udid}", touched, claim, call, buildCall =>
        {
            var device = Simulators.Connect().Find(udid);
            if (!device.IsBooted())
            {
                throw new DriverFailureException(
                    DriverFailure
                        .InvalidConfig($"{device.Name()} is not booted")
                        .WithHint($"boot it with `xcrun simctl boot {udid}`")
                );
            }

            return State.Connect(device, touched, buildCall);
        });
        var (info, scale) = worker.Read(call, (state, _) => (state.Device.Info(), state.Scale));
        return new OpenedSession
        {
            Device = info,
            Unit = CoordinateUnit.Pt,
            Scale = scale,
            Session = new Session(worker),
        };
    }

    private T Read<T>(Call call, Func<State, Call, T> work) => _worker.Read(call, (state, budget) =>
        {
            state.Ready(budget);
            return work(state, budget);
        });

    private T Act<T>(Call call, Func<State, Call, T> work) => _worker.Act(call, (state, budget) =>
        {
            state.Ready(budget);
            return state.Acting(budget, () => work(state, budget));
        });

    private void Set(Call call, Action<State> work) => _ = Act(call, (state, budget) =>
        {
            Worker.Change(state.Touched, budget, () => work(state));
            return true;
        });

    public override void Close(Call call)
    {
        DriverFailure? closed = null;
        try
        {
            _ = _worker.Read(call, (state, budget) =>
            {
                var failures = new List<DriverFailure>(3);
                if (state.Video is not null)
                {
                    try
                    {
                        state.StopVideo(budget);
                    }
                    catch (DriverFailureException failure)
                    {
                        failures.Add(failure.Failure);
                    }
                }

                try
                {
                    state.FirstKeyboards.Restore(budget.Cleanup(s_restoreLimit));
                }
                catch (DriverFailureException failure)
                {
                    failures.Add(failure.Failure);
                }

                try
                {
                    state.StatusBar.Free();
                }
                catch (DriverFailureException failure)
                {
                    failures.Add(failure.Failure);
                }

                if (failures.Count != 0)
                {
                    var first = failures[0];
                    foreach (var next in failures.Skip(1))
                    {
                        first = Also(first, next);
                    }

                    throw new DriverFailureException(first);
                }

                return true;
            });
        }
        catch (DriverFailureException failure)
        {
            closed = failure.Failure;
        }
        finally
        {
            var left = call.Remaining;
            _worker.Stop(left > TimeSpan.FromMilliseconds(500) ? left : TimeSpan.FromMilliseconds(500));
        }

        if (closed is not null)
        {
            throw new DriverFailureException(closed);
        }
    }

    public override ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call) =>
        Act(call, (state, budget) => state.OpenApp(parameters, budget));

    public override void CloseApp(string bundleId, Call call) => _ = Act(call, (state, budget) =>
        {
            state.CloseApp(bundleId, budget);
            return true;
        });

    public override InstalledAppInfo InstallApp(AppInstallParams parameters, Call call) =>
        Act(call, (state, budget) => state.InstallApp(parameters, budget));

    public override bool UninstallApp(string bundleId, Call call) =>
        Act(call, (state, budget) => state.UninstallApp(bundleId, budget));

    public override IReadOnlyList<InstalledAppInfo> ListApps(Call call) =>
        Read(call, (state, _) => state.Device.Apps().Select(app => app.Info).ToList());

    public override void ClearAppData(string bundleId, Call call) => _ = Act(call, (state, budget) =>
        {
            state.ClearAppData(bundleId, budget);
            return true;
        });

    public override ForegroundAppInfo? ForegroundApp(Call call) =>
        Read(call, (state, budget) => state.ForegroundApp(budget));

    public override RawSnapshot Snapshot(SnapshotParams parameters, Call call) =>
        Read(call, (state, budget) => state.Snapshot(parameters, budget));

    public override ScreenshotResult Screenshot(ScreenshotParams parameters, Call call) =>
        Read(call, (state, budget) => state.Screenshot(parameters, budget));

    public override SettleResult Settle(SettleParams parameters, Call call) =>
        Read(call, (state, budget) => state.Settle(parameters, budget));

    public override void Tap(TapParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            var aim = state.Aim(parameters.Point, parameters.Target, budget);
            state.Hid.Press(aim.Upright, s_tap, budget);
            return true;
        });

    public override void MultiTap(MultiTapParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            const uint DoubleTap = 60;
            var aim = state.Aim(parameters.Point, parameters.Target, budget);
            for (var tap = 0u; tap < parameters.Count; tap++)
            {
                if (tap > 0)
                {
                    budget.Wait(TimeSpan.FromMilliseconds(parameters.IntervalMs ?? DoubleTap));
                }

                state.Hid.Press(aim.Upright, s_tap, budget);
            }

            return true;
        });

    public override void LongPress(LongPressParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            var aim = state.Aim(parameters.Point, parameters.Target, budget);
            state.Hid.Press(aim.Upright, TimeSpan.FromMilliseconds(parameters.DurationMs), budget);
            return true;
        });

    public override void Hover(Point point, Call call) =>
        throw new DriverFailureException(DriverFailure.Unsupported("an iOS simulator has no pointer to hover with"));

    public override void Swipe(SwipeParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.Swipe(parameters, budget);
            return true;
        });

    public override void Drag(DragParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.Drag(parameters, budget);
            return true;
        });

    public override void Fill(FillParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.Fill(parameters, budget);
            return true;
        });

    public override void TypeText(TypeParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.TypeText(parameters, budget);
            return true;
        });

    public override void PressKey(PressKeyParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.PressKey(parameters.Key, budget);
            return true;
        });

    public override void DismissKeyboard(Call call) => _ = Act(call, (state, budget) =>
        {
            state.DismissKeyboard(budget);
            return true;
        });

    public override void Back(Call call) => _ = Act(call, (state, budget) =>
        {
            state.Back(budget);
            return true;
        });

    public override void Home(Call call) => _ = Act(call, (state, budget) =>
        {
            state.Home(budget);
            return true;
        });

    /// <summary>Nothing on the screen answers a volume button, so a test could not tell that one worked.</summary>
    public override void PressButton(HardwareButton button, Call call)
    {
        var refused = DriverFailure.Unsupported("an iOS simulator has no hardware buttons to press");
        throw new DriverFailureException(
            button == HardwareButton.Power ? refused.WithHint("lock it with context.lock()") : refused
        );
    }

    public override void PressRemote(RemoteKey key, Call call) => _ = Act(call, (state, budget) =>
        {
            state.PressRemote(key, budget);
            return true;
        });

    public override void Alert(AlertAction action, Call call) => _ = Act(call, (state, budget) =>
        {
            state.Alert(action, budget);
            return true;
        });

    public override void Shake(Call call) => Set(call, state => state.Device.Post("com.apple.UIKit.SimulatorShake"));

    public override void Lock(Call call) => _ = Act(call, (state, budget) =>
        {
            state.Lock(budget);
            return true;
        });

    public override void Unlock(Call call) => _ = Act(call, (state, budget) =>
        {
            state.Unlock(budget);
            return true;
        });

    public override bool IsLocked(Call call) => Read(call, (state, _) => state.IsLocked());

    public override void SetPermission(PermissionParams parameters, Call call) => _ = Act(call, (state, budget) =>
        {
            state.SetPermission(parameters, budget);
            return true;
        });

    public override void SetLocation(LocationParams parameters, Call call) =>
        Set(call, state => state.Device.SetLocation(parameters));

    public override void ClearLocation(Call call) => _ = Act(call, (state, budget) =>
        {
            Worker.Change(state.Touched, budget, () => state.Device.ClearLocation(budget));
            return true;
        });

    public override void SetAppearance(Appearance appearance, Call call) =>
        Set(call, state => state.Device.SetAppearance(appearance));

    public override LocaleChange SetLocale(string? locale, Call call) =>
        Act(call, (state, budget) => state.SetLocale(locale, budget));

    public override void SetOrientation(Orientation orientation, Call call) => _ = Act(call, (state, budget) =>
        {
            state.SetOrientation(orientation, budget);
            return true;
        });

    public override void SetWifi(bool enabled, Call call)
    {
        if (!enabled)
        {
            throw new DriverFailureException(SharesNetwork());
        }
    }

    public override void SetAirplaneMode(bool enabled, Call call)
    {
        if (enabled)
        {
            throw new DriverFailureException(SharesNetwork());
        }
    }

    public override void Fold(FoldPose pose, Call call) =>
        _ = Read<int>(call, (state, _) =>
            throw new DriverFailureException(DriverFailure.Unsupported($"{state.Device.Name()} does not fold"))
        );

    public override void Biometric(BiometricParams parameters, Call call) => Set(call, state =>
        {
            var verdict = parameters.Result == BiometricMatch.Match ? "match" : "nomatch";
            var channel = state.CheckSensor(parameters.Sensor);
            state.Device.Post($"com.apple.BiometricKit_Sim.{channel}.{verdict}");
        });

    public override void EnrollBiometric(EnrollBiometricParams parameters, Call call) => Set(call, state =>
        {
            _ = state.CheckSensor(parameters.Sensor);
            state.Device.EnrollBiometrics(parameters.Enrolled);
        });

    public override void ClearKeychain(Call call) => Set(call, state => state.Device.ResetKeychain());

    public override string ReadClipboard(Call call) =>
        Read(call, (state, budget) => state.Pasteboard().Read(budget) ?? string.Empty);

    public override void WriteClipboard(string text, Call call) => _ = Act(call, (state, budget) =>
        {
            state.WriteClipboard(text, budget);
            return true;
        });

    public override void StartVideo(VideoStartParams parameters, Call call) => _ = Read(call, (state, budget) =>
        {
            state.StartVideo(parameters, budget);
            return true;
        });

    public override VideoStopResult StopVideo(Call call) =>
        _worker.Read(call, (state, budget) => state.StopVideo(budget));

    private static DriverFailure SharesNetwork() =>
        DriverFailure.Unsupported("an iOS simulator shares this Mac's network, which it cannot turn off");

    /// <summary>The finger of a tap rests for this long.</summary>
    private static readonly TimeSpan s_tap = TimeSpan.FromMilliseconds(30);

    /// <summary>Between two keys that nothing checks afterwards. Slow enough for an app that handles each on another thread.</summary>
    private static readonly TimeSpan s_blindPace = TimeSpan.FromMilliseconds(16);

    /// <summary>
    /// From this long on a swipe is a step through a list, not a fling. A list that coasts goes further than the step, and a
    /// row can go past between two of them.
    /// </summary>
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(800);

    /// <summary>
    /// What a swipe of just that length takes, which is a step of <c>scrollUntilVisible</c> unless its caller chose another.
    /// The finger goes as far and stops as softly, so the list rests where it would after the full time. From about 250 ms down
    /// it coasts.
    /// </summary>
    private static readonly TimeSpan s_stepPace = TimeSpan.FromMilliseconds(400);

    internal static DriverFailure NotPutBack(string what, DriverFailure failure) =>
        failure.WithMessage($"the {what} the device had could not be put back: {failure.Message}");

    /// <summary>The first failure, which also tells of one that came while cleaning up after it.</summary>
    internal static DriverFailure Also(DriverFailure failure, DriverFailure? cleanup) =>
        cleanup is null ? failure : failure.WithMessage($"{failure.Message}; {cleanup.Message}");

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static DriverFailure? TimedOut(DriverFailure failure, Call call)
    {
        call.Check();
        return failure.Code == DriverErrorCode.Timeout ? null : failure;
    }

    /// <summary>
    /// On iOS 26, a key pressed with Shift arrives without it unless a hardware keyboard is attached: <c>A</c> types <c>a</c>,
    /// and a selection only moves the caret. Command arrives either way. iOS 27 needs no keyboard, and older systems count as
    /// iOS 26, since attaching one does no harm.
    /// </summary>
    internal static bool DropsShift(string osVersion) =>
        osVersion.Split('.')[0] is var major
        && uint.TryParse(major, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
        && version < 27;

    /// <summary>Whether the process is the one that draws the home screen.</summary>
    internal static bool IsHome(int pid) => Device.ProcessName(pid) is "SpringBoard" or "PineBoard" or "HeadBoard";

    /// <summary>
    /// Runs <paramref name="read"/> until the interface faces the same way before and after it, since frames that were read
    /// while the device turned belong to neither way.
    /// </summary>
    internal static (Orientation Facing, T Answer) FacingOneWay<T>(
        Call call,
        Func<Orientation> facing,
        Func<Orientation, (bool Found, T Answer)> read
    )
    {
        while (true)
        {
            var before = facing();
            var (found, answer) = read(before);
            if (found && facing() == before)
            {
                return (before, answer);
            }

            call.Wait(Field.Poll);
        }
    }

    /// <summary>
    /// Whether a status bar is on the screen as it was set, <paramref name="frames"/> after that and when nothing was drawn for
    /// <paramref name="quiet"/>.
    /// </summary>
    internal static bool ShowsStatusBar(ulong frames, TimeSpan quiet) => frames > 0 && quiet >= s_statusBarQuiet;

    /// <summary>Sets the keyboards of a device.</summary>
    internal sealed class FirstKeyboards(Action<Keyboards, Call> putBack) : IDisposable
    {
        public Keyboards? Saved { get; set; }

        internal Action<Keyboards, Call> PutBack { get; } = putBack;

        public static FirstKeyboards Of(Device device) =>
            new(
                (keyboards, call) =>
                {
                    if (device.IsBooted())
                    {
                        device.SetKeyboards(keyboards, call);
                    }
                }
            );

        public void Restore(Call call)
        {
            if (Saved is not { } first)
            {
                return;
            }

            try
            {
                PutBack(first, call);
            }
            catch (DriverFailureException failure)
            {
                throw new DriverFailureException(NotPutBack("keyboards", failure.Failure));
            }

            Saved = null;
        }

        [SlopwatchSuppress("SW003", "As upstream: a keyboard that cannot be put back is kept for the next try")]
        public void Dispose()
        {
            try
            {
                Restore(new Call("close", s_restoreLimit, new CancelToken()));
            }
            catch (DriverFailureException)
            {
                // Nothing more can be done with it.
            }
        }
    }

    /// <summary>
    /// The fixed status bar of screenshots that are compared. It takes most of a second to be drawn, so it stays for the next
    /// one, until something acts on the device or this goes away.
    /// </summary>
    internal sealed class StatusBar(Action<bool> set) : IDisposable
    {
        public bool Fixed { get; set; }

        internal Action<bool> Set { get; } = set;

        public static StatusBar Of(Device device) =>
            new(fixedBar =>
            {
                if (fixedBar)
                {
                    device.SetStatusBar();
                }
                else if (device.IsBooted())
                {
                    device.ClearStatusBar();
                }
            });

        /// <summary>Answers whether it was not fixed yet, and so still has to be drawn.</summary>
        public bool Fix()
        {
            if (Fixed)
            {
                return false;
            }

            Fixed = true;
            Set(true);
            return true;
        }

        /// <summary>Answers whether it was fixed until now, and so still has to be drawn. One that could not be freed is freed the next time.</summary>
        public bool Free()
        {
            if (!Fixed)
            {
                return false;
            }

            Set(false);
            Fixed = false;
            return true;
        }

        [SlopwatchSuppress("SW003", "As upstream: a status bar that cannot be freed is freed the next time")]
        public void Dispose()
        {
            try
            {
                Free();
            }
            catch (DriverFailureException)
            {
                // Nothing more can be done with it.
            }
        }
    }

    /// <summary>What the last snapshot read, when it began, and how many frames had been drawn before it.</summary>
    private sealed record LastLook(Look Look, TimeSpan At, ulong Frames);

    /// <summary>One read of the app in front. Its frames are where the user sees them, in the viewport and orientation beside them.</summary>
    private sealed record Look(
        AxApp App,
        IReadOnlyList<Element> List,
        bool Truncated,
        bool KeyboardTruncated,
        Orientation Orientation,
        ViewportSize Viewport
    )
    {
        public bool ShowsKeyboard() => Tree.ShowsKeyboard(List, Viewport);
    }

    /// <summary>Where a touch goes: as the user sees the screen, and on the screen held upright.</summary>
    private sealed record Aim(Point Seen, Orientation Orientation, Point Upright, Look? Look);

    /// <summary>
    /// One simulator's session state. .NET-only and nested: the operations of <see cref="Session"/> and what it holds on the
    /// simulator, on the thread that owns it.
    /// </summary>
    private sealed class State : Keyboard, IDisposable
    {
        private State(
            Device device,
            long? boot,
            ViewportSize size,
            double scale,
            bool tv,
            AtomicBool touched,
            Hid hid,
            Accessibility accessibility,
            Pulse pulse,
            Screen screen,
            FirstKeyboards firstKeyboards,
            StatusBar statusBar,
            bool dropsShiftOs
        )
        {
            Device = device;
            Boot = boot;
            Size = size;
            Scale = scale;
            Tv = tv;
            Touched = touched;
            Hid = hid;
            Accessibility = accessibility;
            Pulse = pulse;
            Screen = screen;
            FirstKeyboards = firstKeyboards;
            StatusBar = statusBar;
            DropsShiftOs = dropsShiftOs;
            Types = tv;
            Acted = Call.Now;
        }

        public Device Device { get; set; }

        public long? Boot { get; set; }

        /// <summary>The screen held upright, in points.</summary>
        public ViewportSize Size { get; set; }

        public double Scale { get; set; }

        public bool Tv { get; set; }

        public AtomicBool Touched { get; }

        public Hid Hid { get; set; }

        public Accessibility Accessibility { get; set; }

        public Pulse Pulse { get; set; }

        public Screen Screen { get; set; }

        public Pasteboard? Clipboard { get; set; }

        public Recording? Video { get; set; }

        /// <summary>Whether the keyboard is set up for typing, which changes settings that outlive the session.</summary>
        public bool Types { get; set; }

        /// <summary>Whether the system ignores Shift while no hardware keyboard is attached.</summary>
        public bool DropsShiftOs { get; set; }

        /// <summary>Whether a hardware keyboard is attached right now, which hides the software one.</summary>
        public bool Attached { get; set; }

        /// <summary>When the hardware keyboard left, unless iOS was seen to bring the software one back by itself since.</summary>
        public TimeSpan? Detached { get; set; }

        /// <summary>The locale the device had before the first change, and the tag that change answered for it.</summary>
        public (string? Tag, LocaleSetting Setting)? FirstLocale { get; set; }

        public FirstKeyboards FirstKeyboards { get; set; }

        public StatusBar StatusBar { get; set; }

        /// <summary>The app that was last seen in front.</summary>
        public (int Pid, ForegroundAppInfo Info)? App { get; set; }

        public IReadOnlyList<LinkPrompt>? LinkPromptCache { get; set; }

        /// <summary>When the last operation that acts on the device ended. What it set off may not have been drawn yet.</summary>
        public TimeSpan Acted { get; set; }

        public LastLook? Seen { get; set; }

        /// <summary>The screen as it last came to rest, and when that was seen, until the next operation that acts on the device.</summary>
        public (Thumbnail Frame, TimeSpan At)? Rested { get; set; }

        /// <summary>When the simulator last answered after it was held up.</summary>
        public TimeSpan? Resumed { get; set; }

        /// <summary>Until when what the last swipe set in motion may go on, until a touch waited for that.</summary>
        public TimeSpan? InMotion { get; set; }

        public static State Connect(Device device, AtomicBool touched, Call call)
        {
            // A boot that still runs, started by someone else.
            device.Boot(call);
            var (size, scale) = device.Screen();
            var tv = device.Family() == Family.Tv;
            Screen? screen = null;
            Pulse? pulse = null;
            try
            {
                var hid = SimHid.Connect(device, touched, call);
                screen = SimScreen.Connect(device, call);
                var accessibility = SimAccessibility.Connect(device);
                pulse = SimPulse.Connect(device, call);
                var boot = device.BootId();
                var dropsShiftOs = !tv && device.OsVersion() is { } version && Session.DropsShift(version);
                var firstKeyboards = SimFirstKeyboards.Of(device);
                var statusBar = SimStatusBar.Of(device);
                var state = new State(
                    device,
                    boot,
                    size,
                    scale,
                    tv,
                    touched,
                    hid,
                    accessibility,
                    pulse,
                    screen,
                    firstKeyboards,
                    statusBar,
                    dropsShiftOs
                );
                // The state owns these now.
                screen = null;
                pulse = null;
                try
                {
                    state.TestInput(call);
                }
                catch
                {
                    state.Dispose();
                    throw;
                }

                return state;
            }
            catch
            {
                pulse?.Dispose();
                screen?.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Pulse.Dispose();
            Screen.Dispose();
            Clipboard?.Dispose();
            Video?.Dispose();
            FirstKeyboards.Dispose();
            StatusBar.Dispose();
        }

        /// <summary>Before each operation: the simulator is still up, and what is connected to it belongs to this boot.</summary>
        public void Ready(Call call)
        {
            if (!Device.IsBooted())
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{Device.Name()} shut down").WithHint("boot it, and open the session again")
                );
            }

            if (Device.BootId() == Boot)
            {
                return;
            }

            var next = Connect(Device, Touched, call);
            next.FirstLocale = FirstLocale;
            FirstLocale = null;
            next.Video = Video;
            Video = null;
            (next.FirstKeyboards, FirstKeyboards) = (FirstKeyboards, next.FirstKeyboards);
            // As Rust's `*self = next`: the old state goes, with what it still holds.
            Pulse.Dispose();
            Screen.Dispose();
            Clipboard?.Dispose();
            Clipboard = null;
            FirstKeyboards.Dispose();
            StatusBar.Dispose();
            Device = next.Device;
            Boot = next.Boot;
            Size = next.Size;
            Scale = next.Scale;
            Tv = next.Tv;
            Hid = next.Hid;
            Accessibility = next.Accessibility;
            Pulse = next.Pulse;
            Screen = next.Screen;
            Clipboard = next.Clipboard;
            Video = next.Video;
            Types = next.Types;
            DropsShiftOs = next.DropsShiftOs;
            Attached = next.Attached;
            Detached = next.Detached;
            FirstLocale = next.FirstLocale;
            FirstKeyboards = next.FirstKeyboards;
            StatusBar = next.StatusBar;
            App = next.App;
            LinkPromptCache = next.LinkPromptCache;
            Acted = next.Acted;
            Seen = next.Seen;
            Rested = next.Rested;
            Resumed = next.Resumed;
            InMotion = next.InMotion;
        }

        /// <summary>
        /// When input may be dead, moves a finger where it does no harm and turns the volume down and up again, and looks for
        /// the screen to react to each. Touches and buttons can die apart from one another.
        /// </summary>
        private void TestInput(Call call)
        {
            if (!Hid.IsSuspect() || Tv)
            {
                return;
            }

            var middle = Size.Width / 2.0;
            var (from, to) = (new Point(middle, Size.Height - 1.0), new Point(middle, Size.Height - 40.0));
            bool Reacts(Action act)
            {
                var before = Screen.Frames;
                act();
                // Two frames, since a clock or a caret draws one now and then.
                return Until(TimeSpan.FromSeconds(1), call, () => Screen.Frames > before + 1);
            }

            var touches = Reacts(() =>
                Hid.Drag(
                    from,
                    to,
                    TimeSpan.Zero,
                    TimeSpan.FromMilliseconds(200),
                    Ending.Rested(TimeSpan.FromMilliseconds(200)),
                    call
                )
            );
            var buttons =
                touches
                && Reacts(() =>
                {
                    Hid.Click(Hid.VolumeDown, call);
                    Hid.Click(Hid.VolumeUp, call);
                });
            if (!buttons)
            {
                throw new DriverFailureException(SimHid.TakenOver(Device));
            }

            Hid.Confirm();
        }

        /// <summary>
        /// Runs an operation that acts on the device, after which nothing that was read before holds. Before the first one the
        /// device keeps its own settings, since a session may open only to see whether the device is free.
        /// </summary>
        [SlopwatchSuppress("SW003", "As upstream: a status bar that could not be freed is freed the next time")]
        public T Acting<T>(Call call, Func<T> work)
        {
            // A clock that stands still is in no action's way.
            try
            {
                _ = StatusBar.Free();
            }
            catch (DriverFailureException)
            {
                // A status bar that could not be freed is freed the next time.
            }

            if (!Types)
            {
                Device.SetHardwareKeyboard(false);
                Device.SetLiteralTyping(call);
                SetUsKeys(call);
                Types = true;
            }

            try
            {
                return work();
            }
            finally
            {
                Acted = Call.Now;
                Seen = null;
                Rested = null;
            }
        }

        /// <summary>Text is typed by the keys of a US keyboard, which mean other characters under another language's layout.</summary>
        private void SetUsKeys(Call call)
        {
            FirstKeyboards.Saved ??= Device.Keyboards(call);
            Device.SetUsKeys(FirstKeyboards.Saved?.List, call);
        }

        public SettleResult Settle(SettleParams parameters, Call call)
        {
            var result = ComeToRest(parameters, Min(QuietFor(), Call.Now - Acted), call);
            var rests = result.Settled && TimeSpan.FromMilliseconds(parameters.QuietMs) >= s_atRest;
            // What is too small to count as motion here, such as a row of cards that coasts on, still draws frames.
            if (rests && QuietFor() >= s_atRest)
            {
                InMotion = null;
            }

            Rested = rests ? (Screen.CaptureThumbnail(), Call.Now) : null;
            return result;
        }

        /// <summary>Waits as <see cref="Screen.Settle"/> does, but for the time in which the app was held up.</summary>
        private SettleResult ComeToRest(SettleParams parameters, TimeSpan still, Call call)
        {
            var started = Call.Now;
            var (held, frames) = (TimeSpan.Zero, 0u);
            while (true)
            {
                var left = (TimeSpan.FromMilliseconds(parameters.TimeoutMs) + held) - (Call.Now - started);
                if (left < TimeSpan.Zero)
                {
                    left = TimeSpan.Zero;
                }

                var slice = new SettleParams { QuietMs = parameters.QuietMs, TimeoutMs = (uint)left.TotalMilliseconds };
                var result = Screen.SettleUnless(slice, still, () => Stalls(call), call);
                frames += result.Frames;
                var asked = Call.Now;
                var sure = !result.Settled || slice.QuietMs == 0 || KeepsUp(call);
                held += Call.Now - asked;
                if (sure || held > s_heldUp)
                {
                    return new SettleResult
                    {
                        Settled = sure && result.Settled,
                        WaitedMs = (Call.Now - started).TotalMilliseconds,
                        Frames = frames,
                    };
                }

                still = TimeSpan.Zero;
            }
        }

        /// <summary>
        /// Whether the app in front and what draws it answer at once. When one is held up, as on a busy Mac, nothing is drawn,
        /// and what was in motion goes on afterwards, so the screen was not at rest until then.
        /// </summary>
        private bool KeepsUp(Call call)
        {
            AxApp? front;
            try
            {
                front = Accessibility.Frontmost(call.Capped(s_heldUp));
            }
            catch (DriverFailureException failure)
            {
                call.Check();
                if (failure.Failure.Code != DriverErrorCode.Timeout)
                {
                    throw;
                }

                front = null;
            }

            var app = front is { } found ? AnswersAtOnce(found, call) : true;
            // Last, so that a finger that lifts next does so while touches are passed on.
            return Stalls(call) == TimeSpan.Zero && app;
        }

        private bool AnswersAtOnce(AxApp app, Call call) =>
            HeldUp(s_atOnce, call, patience => Accessibility.Answers(app, patience)) == TimeSpan.Zero;

        /// <summary>How long what draws the screen kept this waiting, if at all.</summary>
        private TimeSpan Stalls(Call call) => HeldUp(s_pulseAtOnce, call, patience =>
            {
                Pulse.Wait(patience);
                return true;
            });

        /// <summary>Waits for an answer, and tells how long it took when that was longer than <paramref name="limit"/>.</summary>
        private TimeSpan HeldUp<T>(TimeSpan limit, Call call, Func<Call, T> ask)
        {
            var asked = Call.Now;
            try
            {
                _ = ask(call.Capped(s_heldUp));
            }
            catch (DriverFailureException failure)
            {
                call.Check();
                if (failure.Failure.Code != DriverErrorCode.Timeout)
                {
                    throw;
                }
            }

            var took = Call.Now - asked;
            if (took <= limit)
            {
                return TimeSpan.Zero;
            }

            Resumed = Call.Now;
            return took;
        }

        /// <summary>How long nothing was drawn, by an app that could.</summary>
        private TimeSpan QuietFor()
        {
            var resumed = Resumed is { } at ? Call.Now - at : TimeSpan.MaxValue;
            var screen = Screen.QuietFor();
            return resumed < screen ? resumed : screen;
        }

        /// <summary>Whether nothing on the screen moves. What is too small to count as motion, such as a caret, still draws frames.</summary>
        private bool IsAtRest()
        {
            if (QuietFor() >= s_atRest)
            {
                return true;
            }

            return Rested is { } rested
                && Call.Now - rested.At < s_fresh
                && (Resumed is not { } resumed || resumed <= rested.At)
                && rested.Frame.Difference(Screen.CaptureThumbnail()).IsStill();
        }

        private void TouchScreenOnly(string what)
        {
            if (Tv)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Unsupported($"an Apple TV has no {what}")
                        .WithHint("move the focus with context.pressRemote")
                );
            }
        }

        private ViewportSize Viewport(Orientation orientation) =>
            orientation is Orientation.LandscapeLeft or Orientation.LandscapeRight
                ? new ViewportSize(Size.Height, Size.Width)
                : Size;

        /// <summary>The app in front and all its elements, with the way the interface faced while they were read.</summary>
        private Look Look(uint? maxChildren, Call call)
        {
            var (orientation, found) = FacingOneWay<(AxApp App, AxElements Elements)>(
                call,
                () => Screen.InterfaceOrientation(),
                _ => (true, Elements(maxChildren, call))
            );
            var (app, elements) = found;
            if (IsHome(app.Pid))
            {
                Tree.FaceUser(elements.List, orientation, Size);
            }

            return new Look(
                app,
                elements.List,
                elements.Truncated,
                elements.KeyboardTruncated,
                orientation,
                Viewport(orientation)
            );
        }

        /// <summary>The same, once the app takes touches.</summary>
        private Look LookToTouch(Call call)
        {
            var started = Call.Now;
            while (true)
            {
                var look = Look(null, call);
                if (!Tree.DropsTouches(look.List) || Call.Now - started >= s_transition)
                {
                    return look;
                }

                call.Wait(Field.Poll);
            }
        }

        /// <summary>An app that is busy gets until the end of the call.</summary>
        private (AxApp App, AxElements Elements) Elements(uint? maxChildren, Call call)
        {
            while (true)
            {
                var app = Accessibility.Front(call);
                AxElements? elements;
                try
                {
                    _ = AnswersAtOnce(app, call);
                    elements = Accessibility.ElementsOf(app, maxChildren, call);
                    if (elements is null)
                    {
                        call.Wait(Field.Poll);
                    }
                }
                catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
                {
                    throw new DriverFailureException(
                        failure
                            .Failure.WithMessage($"{failure.Failure.Message}: the app in front does not answer")
                            .WithHint("its main thread may be blocked; relaunch the app")
                    );
                }

                if (elements is not null && IsHome(app.Pid) && Tree.OnlyAuthenticates(elements.List))
                {
                    if (App is { } previous && SimDevice.IsRunning(previous.Pid))
                    {
                        if (
                            Accessibility.Application(previous.Pid, call) is { } answered
                            && Accessibility.ElementsOf(answered, maxChildren, call) is { } replacement
                        )
                        {
                            return (answered, replacement);
                        }

                        call.Wait(Field.Poll);
                        continue;
                    }

                    return (app, elements);
                }

                if (elements is not null)
                {
                    return (app, elements);
                }
            }
        }

        /// <summary>What an app is called, by its process.</summary>
        private ForegroundAppInfo? Describe(int pid)
        {
            if (App is { } known && known.Pid == pid)
            {
                return known.Info;
            }

            if (SimDevice.BundleOfProcess(pid) is not { } bundle || SimDevice.BundleInfoOf(bundle) is not { } info)
            {
                return null;
            }

            var described = new ForegroundAppInfo
            {
                BundleId = info.BundleId,
                Name = info.Name,
                Pid = pid >= 0 ? (uint)pid : null,
            };
            if (!IsHome(pid))
            {
                App = (pid, described);
            }

            return described;
        }

        // Reading.

        public RawSnapshot Snapshot(SnapshotParams parameters, Call call)
        {
            var started = Call.Now;
            var frames = Screen.Frames;
            bool Holds(LastLook seen) =>
                seen.Frames == frames
                && Call.Now - seen.At < s_sameMoment
                && seen.At >= Acted
                && seen.At - Acted >= s_reaction;
            var seen = Seen;
            Seen = null;
            var known = seen is not null && Holds(seen) ? seen : null;
            var (look, at) = known is not null ? (known.Look, known.At) : (Look(parameters.MaxChildren, call), started);
            var (orientation, viewport) = (look.Orientation, look.Viewport);
            var tree = Tree.Read(look.List, viewport, parameters);
            var info = Describe(look.App.Pid);
            var truncated = look.Truncated || tree.Truncated;
            var keyboard =
                look.KeyboardTruncated && tree.Keyboard is KeyboardInfo.Absent
                    ? new KeyboardInfo.Unknown()
                    : tree.Keyboard;
            Seen = new LastLook(look, at, frames);
            return new RawSnapshot
            {
                Nodes = tree.Nodes,
                Viewport = viewport,
                Scale = Scale,
                Unit = CoordinateUnit.Pt,
                Orientation = orientation,
                AppName = info?.Name,
                AppBundleId = info?.BundleId,
                Keyboard = keyboard,
                Truncated = truncated,
                Warnings = [],
                CaptureMs = (Call.Now - started).TotalMilliseconds,
            };
        }

        public ScreenshotResult Screenshot(ScreenshotParams parameters, Call call)
        {
            var fixedBar = parameters.NormalizeStatusBar && !Tv;
            try
            {
                ShowStatusBar(fixedBar, call);
                return Capture(parameters, call);
            }
            catch (DriverFailureException failure)
            {
                DriverFailure? cleanup = null;
                try
                {
                    _ = StatusBar.Free();
                }
                catch (DriverFailureException freeFailure)
                {
                    cleanup = freeFailure.Failure;
                }

                throw new DriverFailureException(Also(failure.Failure, cleanup));
            }
        }

        /// <summary>Fixes the status bar or frees it, and waits until it is drawn that way.</summary>
        private void ShowStatusBar(bool fixedBar, Call call)
        {
            var before = Screen.Frames;
            bool changed;
            if (fixedBar)
            {
                changed = StatusBar.Fix();
            }
            else
            {
                try
                {
                    changed = StatusBar.Free();
                }
                catch (DriverFailureException)
                {
                    changed = false;
                }
            }

            if (changed)
            {
                _ = Until(s_statusBarLimit, call, () => ShowsStatusBar(Screen.Frames - before, Screen.QuietFor()));
            }
        }

        private ScreenshotResult Capture(ScreenshotParams parameters, Call call)
        {
            var frame = Screen.CaptureFrame();
            call.Check();
            frame = frame.Turned(Screen.InterfaceOrientation());
            var data =
                parameters.Format == ImageFormat.Png ? frame.Png() : frame.Jpeg(parameters.Quality ?? DefaultQuality);
            return new ScreenshotResult(data, (uint)frame.Width, (uint)frame.Height, Scale, parameters.Format);
        }

        // Touching.

        /// <summary>
        /// Finds where a touch goes. With a target it waits until the element is there and holds still; UIKit reports where a
        /// moving element will end up, so the screen has to be still too.
        /// </summary>
        public Aim Aim(Point point, NodeTarget? target, Call call)
        {
            TouchScreenOnly("touch screen");
            var (orientation, found) = FacingOneWay<(Point Seen, Look? Look)>(
                call,
                () => Screen.InterfaceOrientation(),
                orientation =>
                {
                    var viewport = Viewport(orientation);
                    if (target is not null)
                    {
                        var located = Locate(target, orientation, call);
                        return (located is not null, located is { } value ? (value.Point, value.Look) : default);
                    }

                    if (viewport.Contains(point))
                    {
                        return (true, (point, (Look?)null));
                    }

                    throw new DriverFailureException(
                        DriverFailure.InvalidArgument(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"({point.X}, {point.Y}) is outside the screen of {viewport.Width}x{viewport.Height} points"
                            )
                        )
                    );
                }
            );
            var (seen, look) = found;
            return new Aim(seen, orientation, SimHid.Upright(seen, orientation, Size), look);
        }

        /// <summary>Where a tap reaches the target, and the look that found it there. Null once the interface no longer faces <paramref name="orientation"/>.</summary>
        private (Point Point, Look Look)? Locate(NodeTarget target, Orientation orientation, Call call)
        {
            var all = new SnapshotParams { InteractiveOnly = false };
            var viewport = Viewport(orientation);
            var started = Call.Now;
            Look? last = null;
            Point? tap = null;
            var turned = false;
            TimeSpan? missing = null;
            var inMotion = InMotion;
            InMotion = null;
            // Nobody watched whether the screen could be drawn on since a swipe, so it has to be still from here on.
            var rests = inMotion is null && IsAtRest() && KeepsUp(call);
            // Nothing was drawn since the last snapshot, so the element is where that one found it.
            bool Fresh(LastLook seen) => rests && Call.Now - seen.At < s_fresh && seen.Frames == Screen.Frames;
            var previous = Seen;
            Seen = null;
            var known = previous is not null && Fresh(previous) ? previous.Look : null;
            Seen? Read()
            {
                var look = known ?? Look(null, call);
                known = null;
                turned = look.Orientation != orientation;
                if (turned)
                {
                    throw new DriverFailureException(DriverFailure.Engine("the device turned"));
                }

                var dropped = Tree.DropsTouches(look.List) && Call.Now - started < s_transition;
                var tree = Tree.Read(look.List, viewport, all);
                var found = target.Find(tree.Nodes);
                tap = found is { } node ? tree.Taps[(int)node.Index] : null;
                var seen = found is { } foundNode ? CoreSeen.From(foundNode) : (Seen?)null;
                last = look;
                if (dropped)
                {
                    return seen is { } s ? new Seen(s.Rect, Reach.Dropped) : null;
                }

                if (seen is not null)
                {
                    missing = null;
                }
                else
                {
                    missing ??= Call.Now;
                    if (Call.Now - missing.Value >= s_gone)
                    {
                        throw new DriverFailureException(
                            new DriverFailure(
                                DriverErrorCode.ElementNotFound,
                                $"{call.Label}: the element is gone from the screen"
                            )
                        );
                    }
                }

                return seen;
            }

            var still = rests;
            if (!still)
            {
                var moves = inMotion is { } end ? (Call.Now > end ? Call.Now - end : TimeSpan.Zero) : TimeSpan.Zero;
                var quiet = moves == TimeSpan.Zero ? s_atRest / 2 : s_atRest;
                var parameters = new SettleParams
                {
                    QuietMs = (uint)quiet.TotalMilliseconds,
                    TimeoutMs = (uint)((moves > s_motionLimit ? moves : s_motionLimit)).TotalMilliseconds,
                };
                var already = moves > TimeSpan.Zero ? Min(QuietFor(), Call.Now - Acted) : TimeSpan.Zero;
                still = ComeToRest(parameters, already, call).Settled;
            }

            // What still slides can be too small a part of the screen for that to show, such as a row of cards on an iPad.
            var coastsUntil = inMotion is { } coast && QuietFor() < s_atRest ? coast : (TimeSpan?)null;
            var tracker = coastsUntil is { } until
                ? BoundsTracker.AfterFling(viewport, until)
                : new BoundsTracker(viewport);
            var began = Call.Now;
            Seen? first = null;
            DriverFailureException? firstFailure = null;
            if (still)
            {
                try
                {
                    first = Read();
                }
                catch (DriverFailureException failure)
                {
                    firstFailure = failure;
                }
            }

            DriverFailureException? rectFailure = firstFailure;
            if (firstFailure is null)
            {
                try
                {
                    var placement = tracker.Observe(first, began, Call.Now, coastsUntil is null);
                    if (placement.Kind != PlacementKind.Still)
                    {
                        _ = SettleCore.WaitUntilInPlace(tracker, call, () => Read());
                    }
                }
                catch (DriverFailureException failure)
                {
                    rectFailure = failure;
                }
            }

            if (turned)
            {
                return null;
            }

            if (rectFailure is not null)
            {
                throw rectFailure;
            }

            return tap is { } point && last is { } lastLook ? (point, lastLook) : null;
        }

        public void Swipe(SwipeParams parameters, Call call)
        {
            var from = Aim(parameters.From, null, call);
            var to = AimWithin(parameters.To, from.Orientation);
            var over = TimeSpan.FromMilliseconds(parameters.DurationMs);
            bool stays;
            if (over < s_step)
            {
                Hid.Drag(from.Upright, to, TimeSpan.Zero, over, Ending.Flung, call);
                stays = false;
            }
            else
            {
                var pace = over == s_step ? s_stepPace : over;
                stays = Hid.Step(from.Upright, to, pace, () => Screen.QuietFor(), () => KeepsUp(call), call);
            }

            InMotion = Call.Now + (stays ? s_springsBack : s_coast);
        }

        public void Drag(DragParams parameters, Call call)
        {
            var rest = TimeSpan.FromMilliseconds(100);
            var from = Aim(parameters.From, parameters.Target, call);
            var to = AimWithin(parameters.To, from.Orientation);
            Hid.Drag(
                from.Upright,
                to,
                TimeSpan.FromMilliseconds(parameters.HoldMs),
                TimeSpan.FromMilliseconds(parameters.DurationMs),
                Ending.Rested(rest),
                call
            );
        }

        /// <summary>Where a finger that is down ends up. It may go no further than the edge of the screen.</summary>
        private Point AimWithin(Point point, Orientation orientation)
        {
            if (!(double.IsFinite(point.X) && double.IsFinite(point.Y)))
            {
                throw new DriverFailureException(DriverFailure.InvalidArgument("a gesture cannot end nowhere"));
            }

            var viewport = Viewport(orientation);
            var within = new Point(
                Math.Clamp(point.X, 0.0, viewport.Width - 1.0),
                Math.Clamp(point.Y, 0.0, viewport.Height - 1.0)
            );
            return SimHid.Upright(within, orientation, Size);
        }

        // Typing.

        public void Fill(FillParams parameters, Call call)
        {
            var text = parameters.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Field.CheckTypeable(text, parameters.Sensitive);
            var field = AimAtField(parameters, call);
            var inPage = Tree.IsFieldOfPage(field.Look.List, field.Seen);
            var focused = Focus(field, parameters.Sensitive, inPage ? s_pageTakesFocus : s_takesFocus, call);
            if (focused is null && inPage)
            {
                var again = AimAtField(parameters, call);
                focused = Focus(again, parameters.Sensitive, s_takesFocus, call);
            }

            if (focused is null)
            {
                throw new DriverFailureException(
                    new DriverFailure(
                        DriverErrorCode.ElementNotActionable,
                        "a tap on the element did not focus a text field"
                    ).WithHint("check that the element is an enabled text field")
                );
            }

            FillField(text, parameters, focused, call);
        }

        private (Look Look, Point Seen, Point Upright) AimAtField(FillParams parameters, Call call)
        {
            var aim = Aim(parameters.Point, parameters.Target, call);
            var look = aim.Look ?? Look(null, call);
            return (look, aim.Seen, aim.Upright);
        }

        /// <summary>Gives the focus to the field at a point, which <see cref="AimAtField"/> found there.</summary>
        private Focused? Focus((Look Look, Point Seen, Point Upright) field, bool sensitive, TimeSpan limit, Call call)
        {
            var touch = new Touch(field.Look.List, field.Seen, sensitive);
            return TakeFocus(touch, limit, call, () => Hid.Press(field.Upright, s_tap, call));
        }

        public void TypeText(TypeParams parameters, Call call)
        {
            var text = parameters.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Field.CheckTypeable(text, parameters.Sensitive);
            if (text.Length == 0)
            {
                return;
            }

            if (!Tv)
            {
                NeedFocus(call);
            }

            if (Field.NeedsPaste(text, parameters.Sensitive, parameters.KeyDelayMs))
            {
                Paste(text, null, call);
            }
            else
            {
                var delay = TimeSpan.FromMilliseconds(parameters.KeyDelayMs ?? 0);
                var pace = delay > s_blindPace ? delay : s_blindPace;
                _ = WithShift(Field.NeedsShift(text), null, call, () =>
                {
                    Hid.TypeKeys(text.EnumerateRunes(), pace, call);
                    return true;
                });
            }
        }

        public void PressKey(Key key, Call call)
        {
            if (!Tv && key is Key.Enter or Key.Backspace)
            {
                NeedFocus(call);
            }

            Hid.PressKey(key, call);
        }

        public Pasteboard Pasteboard() => Clipboard ??= SimPasteboard.Connect(Device);

        public void WriteClipboard(string text, Call call) => Pasteboard().Write(text, Touched, call);

        /// <summary>
        /// Brings the software keyboard back while a hardware one is attached, if a field is there to type into, and answers
        /// whether it did.
        /// </summary>
        private bool CallKeyboard(Call call)
        {
            var look = Look(null, call);
            var calls = Field.Focused(look.List) is not null && !look.ShowsKeyboard();
            if (calls)
            {
                Hid.Click(SimHid.ToggleKeyboard, call);
            }

            return calls;
        }

        public void DismissKeyboard(Call call)
        {
            if (Detached is { } detached)
            {
                var wait = s_restoresKeyboard - (Call.Now - detached);
                call.Wait(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
            }

            if (Tv)
            {
                return;
            }

            var look = Look(null, call);
            if (!look.ShowsKeyboard())
            {
                var onItsWay = s_callsKeyboard - (Call.Now - Acted);
                if (
                    Field.Focused(look.List) is null
                    || !Until(onItsWay > TimeSpan.Zero ? onItsWay : TimeSpan.Zero, call, () =>
                        Look(null, call).ShowsKeyboard()
                    )
                )
                {
                    return;
                }
            }

            if (Device.Family() == Family.Pad && PressToHideKeyboard(call))
            {
                return;
            }

            // The key toggles, and in a web page the first press can go to a keyboard that counts as hidden.
            for (var tries = 0; tries < 3; tries++)
            {
                Hid.Click(SimHid.ToggleKeyboard, call);
                if (Until(TimeSpan.FromMilliseconds(800), call, () => !Look(null, call).ShowsKeyboard()))
                {
                    return;
                }
            }

            throw new DriverFailureException(DriverFailure.Engine("the keyboard did not go away"));
        }

        /// <summary>
        /// Dismisses the keyboard of an iPad the way a person does, and answers whether it went. The button that toggles
        /// the keyboard leaves the focus and a bar of shortcuts there, so the app does not learn that the keyboard is gone, and
        /// the next touch is spent on it.
        /// </summary>
        private bool PressToHideKeyboard(Call call)
        {
            // A key that still slides in is not where its frame says.
            Screen.Settle(new SettleParams { QuietMs = 50, TimeoutMs = 600 }, TimeSpan.Zero, call);
            var look = LookToTouch(call);
            // The popover for numbers would leave the focus when it goes. A press on the field turns it into the keyboard.
            if (Field.Focused(look.List) is { } field && Tree.ShowsNumberPopover(look.List, look.Viewport))
            {
                Hid.Press(SimHid.Upright(field.Frame.Center(), look.Orientation, Size), s_tap, call);
                _ = Until(TimeSpan.FromMilliseconds(1000), call, () =>
                {
                    var nextLook = Look(null, call);
                    return Tree.HidesKeyboard(nextLook.List, nextLook.Viewport) is not null;
                });
                Screen.Settle(new SettleParams { QuietMs = 50, TimeoutMs = 600 }, TimeSpan.Zero, call);
                look = LookToTouch(call);
            }

            if (Tree.HidesKeyboard(look.List, look.Viewport) is not { } point)
            {
                return !look.ShowsKeyboard();
            }

            Hid.Press(SimHid.Upright(point, look.Orientation, Size), s_tap, call);
            return Until(TimeSpan.FromMilliseconds(1500), call, () => !Look(null, call).ShowsKeyboard());
        }

        // Going places.

        public void Back(Call call)
        {
            if (Tv)
            {
                PressRemote(RemoteKey.Menu, call);
                return;
            }

            var look = Look(null, call);
            var button = look.List.LastOrDefault(element =>
                element.Kind == Kinds.Button && element.Identifier == "BackButton" && !element.Frame.IsEmpty
            );
            if (button is not null)
            {
                Hid.Press(SimHid.Upright(button.Frame.Center(), look.Orientation, Size), s_tap, call);
                return;
            }

            Point At(double x) => SimHid.Upright(new Point(x, look.Viewport.Height / 2.0), look.Orientation, Size);
            Hid.Drag(
                At(1.0),
                At(look.Viewport.Width * 0.8),
                TimeSpan.Zero,
                TimeSpan.FromMilliseconds(200),
                Ending.Flung,
                call
            );
        }

        public void Home(Call call)
        {
            Hid.Click(SimHid.Home, call);
            // iOS takes no home press under a system alert, which puts SpringBoard in front as the home screen does.
            var home = Until(TimeSpan.FromSeconds(3), call, () =>
                Accessibility.Frontmost(call) is { } app && IsHome(app.Pid) && ForegroundApp(call) is null
            );
            if (!home)
            {
                throw new DriverFailureException(
                    DriverFailure
                        .Engine("the home screen did not show")
                        .WithHint("answer the system alert first, if one is up")
                );
            }
        }

        public void PressRemote(RemoteKey key, Call call)
        {
            if (!Tv)
            {
                throw new DriverFailureException(DriverFailure.Unsupported($"{Device.Name()} has no remote"));
            }

            var usage = SimHid.RemoteUsage(key)
                ?? throw new DriverFailureException(
                    DriverFailure.Unsupported("the Siri Remote has no such button").WithHint("use play-pause")
                );
            Hid.Click(usage, call);
        }

        public void Alert(AlertAction action, Call call)
        {
            Element? button = null;
            IReadOnlyList<Element>? asked = null;
            _ = Until(TimeSpan.FromSeconds(2), call, () =>
            {
                var list = Look(null, call).List;
                var found = Tree.AlertButton(list, action);
                if (found is not null)
                {
                    button = found;
                    asked = list;
                    return true;
                }

                return false;
            });
            if (button is null || asked is null)
            {
                throw new DriverFailureException(
                    new DriverFailure(DriverErrorCode.ElementNotFound, "no alert is on the screen").AsRetryable()
                );
            }

            Answer(button, asked, call);
        }

        /// <summary>
        /// Taps a button of the alert that was in front when <paramref name="asked"/> was read, and of no other that took its
        /// place.
        /// </summary>
        private void Answer(Element button, IReadOnlyList<Element> asked, Call call)
        {
            // It takes no touch while it still grows into place.
            Screen.Settle(new SettleParams { QuietMs = 50, TimeoutMs = 600 }, TimeSpan.Zero, call);
            var look = Look(null, call);
            // The alert may have moved, or turned with the device, since it was found.
            if (Tree.SameButton(look.List, asked, button) is null)
            {
                throw new DriverFailureException(
                    new DriverFailure(
                        DriverErrorCode.ElementNotFound,
                        $"the alert went away before \"{button.Label}\" was tapped"
                    ).AsRetryable()
                );
            }

            // iOS drops a touch on a system alert that has just come up, so one that stayed as it was is tapped once more.
            var gone = false;
            foreach (var limit in (TimeSpan[])[TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)])
            {
                if (Tree.SameButton(look.List, asked, button) is not { } now)
                {
                    break;
                }

                Hid.Press(SimHid.Upright(now.Frame.Center(), look.Orientation, Size), s_tap, call);
                gone = Until(limit, call, () =>
                {
                    look = Look(null, call);
                    // Another alert may have waited behind it.
                    return !Tree.SameAlert(look.List, asked);
                });
                if (gone)
                {
                    break;
                }
            }

            if (!gone)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"the alert stayed after a tap on \"{button.Label}\"")
                );
            }

            // The app behind a system alert takes the front again a moment later, unless that was the home screen.
            if (App is { } remembered && SimDevice.IsRunning(remembered.Pid))
            {
                _ = Until(TimeSpan.FromSeconds(1), call, () =>
                {
                    var front = Accessibility.Frontmost(call);
                    return front is not null && (!IsHome(front.Pid) || ShowsAlert(front, call));
                });
            }
        }

        // The lock.

        public bool IsLocked() => Device.NotifyState(LockState) != 0;

        public void Lock(Call call)
        {
            TouchScreenOnly("lock");
            if (IsLocked())
            {
                return;
            }

            Hid.Click(SimHid.Lock, call);
            if (!Until(TimeSpan.FromSeconds(3), call, IsLocked))
            {
                throw new DriverFailureException(DriverFailure.Engine("the device did not lock"));
            }
        }

        public void Unlock(Call call)
        {
            TouchScreenOnly("lock");
            for (var tries = 0; tries < 3; tries++)
            {
                if (Device.NotifyState(ScreenOff) != 0)
                {
                    Hid.Click(SimHid.Home, call);
                    _ = Until(TimeSpan.FromSeconds(2), call, () => Device.NotifyState(ScreenOff) == 0);
                    Screen.Settle(new SettleParams { QuietMs = 100, TimeoutMs = 1000 }, TimeSpan.Zero, call);
                }

                if (!IsLocked())
                {
                    return;
                }

                // The lock screen of an iPad turns with the device.
                var orientation = Screen.InterfaceOrientation();
                var viewport = Viewport(orientation);
                Point At(double y) => SimHid.Upright(new Point(viewport.Width / 2.0, y), orientation, Size);
                Hid.Drag(
                    At(viewport.Height - 1.0),
                    At(viewport.Height * 0.35),
                    TimeSpan.Zero,
                    TimeSpan.FromMilliseconds(150),
                    Ending.Flung,
                    call
                );
                if (Until(TimeSpan.FromSeconds(2), call, () => !IsLocked()))
                {
                    return;
                }
            }

            throw new DriverFailureException(
                DriverFailure
                    .Engine("the device did not unlock")
                    .WithHint("a passcode on the simulator has to be removed in its settings")
            );
        }

        // Apps.

        public ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call)
        {
            Device.KeepAccessible(call);
            if (parameters.BundleId is null)
            {
                var url = parameters.Url
                    ?? throw new DriverFailureException(
                        DriverFailure.InvalidArgument("openApp takes an app, a url, or both")
                    );
                var before = Accessibility.Front(call).Pid;
                OpenUrl(url, call);
                // The app that is in front may handle the link itself, so no change is an answer too.
                _ = Until(TimeSpan.FromSeconds(2), call, () =>
                    Accessibility.Frontmost(call) is { } front && front.Pid != before
                );
                return ForegroundApp(call)
                    ?? throw new DriverFailureException(
                        DriverFailure
                            .Engine("no app opened the url")
                            .AsDelivered()
                            .WithHint("install an app that handles it, or name the app to open")
                    );
            }

            var bundleId = parameters.BundleId;
            var app = Device.App(bundleId);
            // The app may be up already, and then needs no time to start.
            var warm =
                !parameters.Relaunch
                && Accessibility.Frontmost(call) is { } frontmost
                && Describe(frontmost.Pid) is { } described
                && described.BundleId == bundleId;
            int Launch() =>
                Worker.Change(Touched, call, () =>
                    Device.Launch(bundleId, parameters.Arguments, parameters.Environment, parameters.Relaunch)
                );
            var pid = Launch();
            if (!warm)
            {
                WaitForLaunch(pid, bundleId, call);
                // On a busy Mac the request that found the app up can come too early for it, and then none gets an answer.
                if (parameters.Relaunch && NeverAnswers(pid, call))
                {
                    pid = Launch();
                    WaitForLaunch(pid, bundleId, call);
                }
            }

            var info = new ForegroundAppInfo
            {
                BundleId = bundleId,
                Name = app.Info.Name,
                Pid = pid >= 0 ? (uint)pid : null,
            };
            App = (pid, info);
            if (parameters.Url is { } open)
            {
                OpenUrl(open, call);
            }

            return info;
        }

        /// <summary>Waits until the app is in front and draws. A request it gets before that may stay without an answer for good.</summary>
        private void WaitForLaunch(int pid, string bundleId, Call call)
        {
            call.Wait(TimeSpan.FromMilliseconds(300));
            var silent = Call.Now;
            while (true)
            {
                if (!SimDevice.IsRunning(pid))
                {
                    throw new DriverFailureException(
                        DriverFailure
                            .Engine($"{bundleId} quit while it started")
                            .WithHint("look for its crash report in Console")
                    );
                }

                if (Accessibility.Frontmost(call) is { } front)
                {
                    if (front.Pid == pid && Accessibility.Application(pid, call) is not null)
                    {
                        return;
                    }

                    // The app may ask for a permission before its first frame.
                    if (IsHome(front.Pid) && ShowsAlert(front, call))
                    {
                        return;
                    }

                    silent = Call.Now;
                }
                else
                {
                    Accessibility.Mend(silent, call);
                }

                try
                {
                    call.Wait(Field.Poll);
                }
                catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
                {
                    throw new DriverFailureException(
                        failure.Failure.WithMessage(
                            $"{failure.Failure.Message}: {bundleId} started and did not come to the front"
                        )
                    );
                }
            }
        }

        /// <summary>Whether the app that just started has no answer to a request for its elements, however long it gets.</summary>
        private bool NeverAnswers(int pid, Call call)
        {
            var patience = call.Capped(s_firstAnswer);
            while (true)
            {
                AxApp? front;
                try
                {
                    front = Accessibility.Frontmost(patience);
                }
                catch (DriverFailureException failure)
                {
                    if (TimedOut(failure.Failure, call) is { } other)
                    {
                        throw new DriverFailureException(other);
                    }

                    front = null;
                }

                if (front is not { } app || app.Pid != pid)
                {
                    return false;
                }

                AxElements? elements;
                try
                {
                    elements = Accessibility.ElementsOf(app, 1, patience);
                }
                catch (DriverFailureException failure)
                {
                    if (TimedOut(failure.Failure, call) is { } other)
                    {
                        throw new DriverFailureException(other);
                    }

                    elements = null;
                }

                if (elements is not null)
                {
                    return false;
                }

                try
                {
                    patience.Wait(Field.Poll);
                }
                catch (DriverFailureException)
                {
                    call.Check();
                    return SimDevice.IsRunning(pid);
                }
            }
        }

        private bool ShowsAlert(AxApp app, Call call) =>
            Accessibility.ElementsOf(app, null, call) is { } elements
            && elements.List.Any(element => element.Kind == Kinds.Alert);

        /// <summary>Opens a link, and answers the question whether to leave the app in front for the one that handles it.</summary>
        private void OpenUrl(string url, Call call)
        {
            Worker.Change(Touched, call, () => Device.OpenUrl(url));
            if (url.StartsWith("https:", StringComparison.Ordinal) || url.StartsWith("http:", StringComparison.Ordinal))
            {
                return;
            }

            Element? button = null;
            IReadOnlyList<Element>? asked = null;
            _ = Until(TimeSpan.FromMilliseconds(1200), call, () =>
            {
                var front = Accessibility.Frontmost(call);
                if (front is null || !IsHome(front.Pid))
                {
                    return false;
                }

                var list = Look(null, call).List;
                // Another prompt that came up just then is the test's to answer.
                var found = Tree.LinkButton(list, LinkPrompts());
                if (found is not null)
                {
                    button = found;
                    asked = list;
                    return true;
                }

                return false;
            });
            if (button is not null && asked is not null)
            {
                Answer(button, asked, call);
            }
        }

        private IReadOnlyList<LinkPrompt> LinkPrompts() => LinkPromptCache ??= Device.LinkPrompts();

        public ForegroundAppInfo? ForegroundApp(Call call)
        {
            var front = Accessibility.Front(call);
            if (!IsHome(front.Pid))
            {
                return Describe(front.Pid);
            }

            // A system alert and the sheet of Face ID belong to SpringBoard, and the app behind is still the one that is open.
            if (App is not { } previous || !SimDevice.IsRunning(previous.Pid))
            {
                return null;
            }

            var elements = Accessibility.ElementsOf(front, null, call);
            static bool Covers(IReadOnlyList<Element> list) =>
                list.Any(element => element.Kind == Kinds.Alert) || Tree.OnlyAuthenticates(list);
            return elements is not null && Covers(elements.List) ? previous.Info : null;
        }

        public InstalledAppInfo InstallApp(AppInstallParams parameters, Call call)
        {
            using var build = Build.Open(parameters.Path, call);
            if (parameters.Reinstall)
            {
                var old = parameters.BundleId ?? build.BundleId;
                _ = UninstallApp(old, call);
            }

            Worker.Change(Touched, call, () => Device.Install(build.Bundle));
            return Device.App(build.BundleId).Info;
        }

        public bool UninstallApp(string bundleId, Call call)
        {
            try
            {
                _ = Device.App(bundleId);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.AppNotInstalled)
            {
                return false;
            }

            Worker.Change(Touched, call, () => Device.Uninstall(bundleId));
            return true;
        }

        public void CloseApp(string bundleId, Call call)
        {
            _ = Device.App(bundleId);
            Worker.Change(Touched, call, () => Device.Terminate(bundleId));
        }

        public void ClearAppData(string bundleId, Call call)
        {
            var app = Device.App(bundleId);
            CloseApp(bundleId, call);
            call.Check();
            Device.ClearData(app, call);
        }

        // Settings.

        /// <summary>
        /// A permission can be several of the simulator's. iOS ends an app that runs while one changes, a moment later, so this
        /// waits for that: an app opened before it would be ended too.
        /// </summary>
        public void SetPermission(PermissionParams parameters, Call call)
        {
            var bundleId = parameters.BundleId;
            _ = Device.App(bundleId);
            var services = SimDevice.PrivacyServices(parameters.Permission);
            var opened =
                App is { } known && known.Info.BundleId == bundleId && SimDevice.IsRunning(known.Pid)
                    ? known.Pid
                    : (int?)null;
            var running = opened ?? Device.AppPid(bundleId, call);
            foreach (var service in services)
            {
                Worker.Change(Touched, call, () => Device.SetPrivacy(service, bundleId, parameters.State));
            }

            if (running is { } pid)
            {
                _ = SimDevice.EndsWithin(pid, s_permissionEnd, call);
            }
        }

        public LocaleChange SetLocale(string? locale, Call call)
        {
            var before = Device.Locale(call);
            var previous = before.Tag();
            // A tag cannot say all a device had set, such as a second language, so the first setting is put back as it was.
            LocaleSetting setting =
                FirstLocale is { } first && first.Tag == locale ? first.Setting
                : locale is { } tag ? LocaleSetting.FromTag(tag)
                : new LocaleSetting();
            // A write that fails halfway has still changed something, which only this can put back.
            FirstLocale ??= (previous, before);
            DriverFailure? setFailure = null;
            try
            {
                Worker.Change(Touched, call, () =>
                {
                    Device.SetLocale(setting, call);
                    // The keyboard on the screen follows the language.
                    if (!Tv)
                    {
                        SetUsKeys(call);
                    }
                });
            }
            catch (DriverFailureException failure)
            {
                setFailure = failure.Failure;
            }

            if (setFailure is not null)
            {
                DriverFailure? restoredFailure = null;
                try
                {
                    Device.SetLocale(before, call.Cleanup(s_restoreLimit));
                }
                catch (DriverFailureException failure)
                {
                    restoredFailure = failure.Failure;
                }

                throw new DriverFailureException(
                    Also(setFailure, restoredFailure is null ? null : NotPutBack("locale", restoredFailure))
                );
            }

            return new LocaleChange { Previous = previous };
        }

        public void SetOrientation(Orientation orientation, Call call)
        {
            TouchScreenOnly("orientation");
            var turns = Screen.InterfaceOrientation() != orientation;
            Worker.Change(Touched, call, () => Device.Rotate(orientation));
            // An app that allows only some orientations stays as it is, as it does on a real device.
            if (Until(TimeSpan.FromMilliseconds(1000), call, () => Screen.InterfaceOrientation() == orientation))
            {
                if (turns)
                {
                    // The system says that it turns up to a quarter of a second before it draws that, and a blinking caret
                    // draws a frame of its own.
                    var before = Screen.Frames;
                    _ = Until(TimeSpan.FromMilliseconds(500), call, () => Screen.Frames > before + 2);
                }

                Screen.Settle(new SettleParams { QuietMs = 60, TimeoutMs = 1000 }, TimeSpan.Zero, call);
            }
        }

        public string CheckSensor(BiometricSensor sensor)
        {
            var (capability, name, channel) = sensor switch
            {
                BiometricSensor.FaceId => ("pearl-id", "Face ID", "pearl"),
                BiometricSensor.TouchId => ("touch-id", "Touch ID", "fingerTouch"),
                _ => throw new DriverFailureException(
                    DriverFailure.Unsupported("an iOS device has faceid or touchid, not fingerprint")
                ),
            };
            if (Device.HasCapability(capability) == false)
            {
                throw new DriverFailureException(DriverFailure.Unsupported($"{Device.Name()} has no {name}"));
            }

            return channel;
        }

        public void StartVideo(VideoStartParams parameters, Call call)
        {
            if (Video is not null)
            {
                throw new DriverFailureException(
                    DriverFailure.InvalidArgument("a recording already runs").WithHint("stop it first")
                );
            }

            ShowStatusBar(false, call);
            var touches = parameters.ShowTouches ? new Touches(Hid.Finger, Scale) : null;
            Video = Recording.Start(parameters.Path, Screen, touches, call);
        }

        public VideoStopResult StopVideo(Call call)
        {
            var video = Video;
            try
            {
                return Recording.End(ref video, call);
            }
            finally
            {
                Video = video;
            }
        }

        // The keyboard, for typing into a field.

        public override IReadOnlyList<Element> Shown(Call call) => Look(null, call).List;

        public override bool ShowsKeyboard(IReadOnlyList<Element> shown) =>
            Tree.ShowsKeyboard(shown, Viewport(Screen.InterfaceOrientation()));

        public override void SelectAll(Call call) => Hid.SelectAll(Attached, call);

        public override void DeleteLine(Call call) => Hid.DeleteLine(call);

        public override void Backspace(Call call) => Hid.PressKey(Key.Backspace, call);

        public override void TypeKeys(IEnumerable<Rune> text, TimeSpan pace, Call call) =>
            Hid.TypeKeys(text, pace, call);

        public override bool DropsShift() => DropsShiftOs && !Attached;

        public override T WithHardwareKeyboard<T>(Call call, Func<T> work)
        {
            if (Attached)
            {
                return work();
            }

            var focus = false;
            // It may still be on its way in for a field that just got the focus.
            var shown = Until(TimeSpan.FromMilliseconds(300), call, () =>
            {
                var look = Look(null, call);
                focus = Field.Focused(look.List) is not null;
                return look.ShowsKeyboard();
            });
            Device.SetHardwareKeyboard(true);
            Attached = true;
            var left = false;
            DriverFailure? knownFailure = null;
            try
            {
                // The software keyboard leaves once the app knows about the other one, and takes its keys from then on.
                left = Until(TimeSpan.FromMilliseconds(600), call, () => !Look(null, call).ShowsKeyboard());
            }
            catch (DriverFailureException failure)
            {
                knownFailure = failure.Failure;
            }

            var done = default(T)!;
            var doneFailure = knownFailure;
            if (knownFailure is null)
            {
                try
                {
                    done = work();
                }
                catch (DriverFailureException failure)
                {
                    doneFailure = failure.Failure;
                }
            }

            // By itself the software keyboard comes back a second after the other one left, and at once when this key calls
            // it. The key sends it away when it is up, and does something else on an iPad.
            var called = false;
            DriverFailure? calledFailure = null;
            if (doneFailure is null && shown && left && focus && Device.Family() != Family.Pad)
            {
                try
                {
                    called = CallKeyboard(call);
                }
                catch (DriverFailureException failure)
                {
                    calledFailure = failure.Failure;
                }
            }

            Attached = false;
            DriverFailure? detachedFailure = null;
            try
            {
                Device.SetHardwareKeyboard(false);
            }
            catch (DriverFailureException failure)
            {
                detachedFailure = failure.Failure;
            }

            Detached = Call.Now;
            if (doneFailure is not null)
            {
                throw new DriverFailureException(doneFailure);
            }

            if (detachedFailure is not null)
            {
                throw new DriverFailureException(detachedFailure);
            }

            if (calledFailure is not null)
            {
                throw new DriverFailureException(calledFailure);
            }

            if (shown)
            {
                var back = Until(TimeSpan.FromSeconds(2), call, () =>
                {
                    var look = Look(null, call);
                    return look.ShowsKeyboard() || (focus && Field.Focused(look.List) is null);
                });
                if (back && !called)
                {
                    Detached = null;
                }
            }

            return done;
        }

        /// <summary>Command+V works only while a hardware keyboard is attached.</summary>
        public override void Paste(string text, Target? target, Call call)
        {
            var before = Look(null, call);
            var clipboard = Pasteboard().Read(call);
            DriverFailure? pastedFailure = null;
            try
            {
                WriteClipboard(text, call);
                _ = Switched(target, call, () =>
                {
                    Hid.Paste(call);
                    var readBy = Call.Now + TimeSpan.FromMilliseconds(400);
                    // The app reads the clipboard when it handles the keys, so it has to hold the text until then.
                    var landed = Until(TimeSpan.FromSeconds(2), call, () =>
                    {
                        var now = Look(null, call);
                        return Field.TookPaste(
                            Field.Focused(before.List),
                            Field.Focused(now.List),
                            text,
                            Call.Now > readBy
                        );
                    });
                    if (!landed)
                    {
                        throw new DriverFailureException(DriverFailure.Engine("the field did not take the text"));
                    }

                    return true;
                });
            }
            catch (DriverFailureException failure)
            {
                pastedFailure = failure.Failure;
            }

            // Also after a cancel, for which the call has no time left.
            var after = call.Cleanup(TimeSpan.FromSeconds(2));
            DriverFailure? restoredFailure = null;
            try
            {
                WriteClipboard(clipboard ?? string.Empty, after);
            }
            catch (DriverFailureException failure)
            {
                restoredFailure = failure.Failure;
            }

            if (pastedFailure is not null)
            {
                throw new DriverFailureException(pastedFailure);
            }

            if (restoredFailure is not null)
            {
                throw new DriverFailureException(restoredFailure);
            }
        }
    }

    // STATE_MARKER
}
