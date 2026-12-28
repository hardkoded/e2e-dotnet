// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// One open instance. It opens with no app in it, and each engine runs one app, so an app that starts replaces the last one.
// Upstream's `android/apksim/session.rs`.

[UnsupportedOSPlatform("windows")]
internal sealed partial class ApksimSession : MobileSession, IScreen
{
    /// <summary>The screen of an instance before an app runs in it.</summary>
    private static readonly Display s_display = new(1080, 2400, 420, 0);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(8);

    /// <summary>How long an app may take to follow a turn of the display, which starts its activity anew.</summary>
    private static readonly TimeSpan Turns = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan Turned = TimeSpan.FromSeconds(5);

    /// <summary>A caret draws a frame each time it comes or goes, which is every 500 ms.</summary>
    private static readonly TimeSpan Blink = TimeSpan.FromMilliseconds(400);

    /// <summary>A screen that still draws after this long is compared by its pictures, of which a caret or a spinner changes little.</summary>
    private static readonly TimeSpan DrawsOn = TimeSpan.FromMilliseconds(600);

    private readonly Instance _instance;
    private readonly Control _control;
    private readonly AndroidCoordinates _coordinates;
    private Dictionary<string, string?> _appNames = new(StringComparer.Ordinal);

    /// <summary>The crash report there was before the app of this session started.</summary>
    private Report _lastReport;

    /// <summary>When this session last changed something, by whatever way.</summary>
    private TimeSpan _changedAt = Call.Now;

    /// <summary>The frames drawn so far, and since when there are no more.</summary>
    private (LayerFrames Frames, TimeSpan Since)? _frames;

    // Settings of the device, which an engine forgets when it ends.
    private Appearance? _appearance;
    private LocationParams? _location;
    private Orientation? _orientation;

    private ApksimSession(Instance instance, AndroidCoordinates coordinates)
    {
        _lastReport = instance.LastReport();
        _instance = instance;
        _control = instance.Control();
        _coordinates = coordinates;
        Geometry = new Geometry(s_display, coordinates);
    }

    /// <summary>The app this session started. Another one can run without it.</summary>
    internal Cli.Engine? Engine { get; set; }

    internal Secrets Secrets { get; private set; } = new();

    public Geometry Geometry { get; private set; }

    public ref TimeSpan ChangedAt => ref _changedAt;

    public static ApksimSession Open(Instance instance, AndroidCoordinates coordinates, Call call)
    {
        var session = new ApksimSession(instance, coordinates);
        if (session._control.Answers(call))
        {
            session.Look(default, call);
        }

        return session;
    }

    public (CoordinateUnit Unit, double Scale) Measures() => (Geometry.Unit(), Geometry.Scale());

    /// <summary>Reads the screen as it is. What comes back still has the text of every password in it.</summary>
    private Views Look(Limits limits, Call call)
    {
        var started = Call.Now;
        Views views;
        while (true)
        {
            Watch(call);
            views = ViewTree.Read(_control.Read("dump-views", call), limits, call);
            // Between two activities there is no window, and in a turn the views are where they were before it.
            var isBetween = views.Turning || views.Tree.Windows.Count == 0;
            if (!isBetween || Call.Now - started >= Turns)
            {
                break;
            }

            call.Wait(Poll);
        }

        if (views.Tree.Windows.Count > 1)
        {
            views.Tree = ViewTree.Cover(views.Tree, ViewTree.Listed(_control.Read("windows", call), call));
        }

        Geometry = new Geometry(views.Tree.Display, _coordinates);
        var whole = limits.Depth is null && limits.Children is null;
        if (views.Fields.Count > 0)
        {
            var ime = ReadIme(call);
            Secrets.Look(views, ime, whole, Call.Now);
        }
        else if (whole)
        {
            // Every field is gone, and the next one of the same name can be another.
            Secrets = new Secrets();
        }

        return views;
    }

    private Ime ReadIme(Call call) => Ime.Read(_control.Read("input ime", call), call);

    /// <summary>The frames drawn so far, and since when there are no more.</summary>
    private (LayerFrames Frames, TimeSpan Since) Watch(Call call)
    {
        var frames = LayerFrames.Read(_control.Read("layers", call), call);
        var now = Call.Now;
        var since = _frames is { } seen && seen.Frames.Equals(frames) && !frames.Pending ? seen.Since : now;
        _frames = (frames, since);
        return (frames, since);
    }

    private byte[] Picture(Call call)
    {
        var image = _control.Read("screenshot", call);
        return image.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10])
            ? image
            : throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the apksim engine sent no picture")
            );
    }

    /// <summary>Gives a new engine what the last one was told.</summary>
    private void RestoreSettings(Call call)
    {
        if (_appearance is { } appearance)
        {
            SendAppearance(appearance, call);
        }

        if (_location is { } location)
        {
            SendLocation(location, call);
        }

        if (_orientation is { } orientation && orientation != new Geometry(s_display, _coordinates).Orientation())
        {
            SendOrientation(orientation, call);
        }
    }

    private void SendAppearance(Appearance appearance, Call call) =>
        _control.Act(appearance == Appearance.Dark ? "night yes" : "night no", call);

    private void SendLocation(LocationParams location, Call call)
    {
        _control.Act("location enable", call);
        // As Rust writes a float: with no exponent.
        static string Plain(double value)
        {
            var shortest = value.ToString(CultureInfo.InvariantCulture);
            return shortest.Contains('E', StringComparison.Ordinal)
                ? value.ToString("F20", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.')
                : shortest;
        }

        try
        {
            _control.Act($"location set {Plain(location.Latitude)} {Plain(location.Longitude)}", call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    private void SendOrientation(Orientation orientation, Call call)
    {
        var rotation = new Geometry(s_display, _coordinates).RotationFor(orientation);
        _control.Act(string.Create(CultureInfo.InvariantCulture, $"rotate {rotation * 90}"), call);
    }

    private void Turn(Orientation orientation, Call call)
    {
        _orientation = orientation;
        if (!_control.Listens())
        {
            return;
        }

        SendOrientation(orientation, call);
        var missing = DriverFailure.Engine($"{call.Label}: the app did not follow the display");
        AndroidBackend.Confirm(call, Turned, Poll, missing, () =>
            !Look(default, call).Turning && Geometry.Orientation() == orientation
        );
    }

    private SettleResult Settled(SettleParams parameters, Call call)
    {
        var started = Call.Now;
        var quiet = TimeSpan.FromMilliseconds(parameters.QuietMs);
        var limit = TimeSpan.FromMilliseconds(parameters.TimeoutMs);
        var (seen, calm) = Watch(call);
        uint frames = 0;
        TimeSpan? drawnAt = null;
        Tree? views = null;
        var pictures = new FrameTracker(quiet);
        SettleResult Done(bool settled) =>
            new()
            {
                Settled = settled,
                WaitedMs = (Call.Now - started).TotalMilliseconds,
                Frames = frames,
            };

        while (true)
        {
            var now = Call.Now;
            if (!seen.Pending && now - (calm > _changedAt ? calm : _changedAt) >= quiet)
            {
                return Done(true);
            }

            if (Call.Now - started >= limit)
            {
                return Done(false);
            }

            if (Call.Now - started >= DrawsOn && drawnAt is { } last && now - last < Blink)
            {
                var picture = Picture(call);
                var taken = Call.Now;
                if (pictures.Observe(Thumb(picture, call), now, taken))
                {
                    return Done(true);
                }
            }

            var left = limit - (Call.Now - started);
            call.Wait(left < Poll ? left : Poll);
            var (latest, _) = Watch(call);
            if (latest.Equals(seen))
            {
                continue;
            }

            now = Call.Now;
            var drawn = latest.Since(seen);
            frames += (uint)(drawn ?? 1);
            seen = latest;
            // Only a wait longer than a blink has to tell a caret from a change.
            var shows = quiet >= Blink ? ReadTree(call) : null;
            var blinks =
                drawn == 1
                && drawnAt is { } before
                && now - before >= Blink
                && shows is not null
                && SameTree(shows, views);
            if (!blinks)
            {
                calm = now;
            }

            (drawnAt, views) = (now, shows);
        }
    }

    /// <summary>.NET-only: a record compares its lists by reference.</summary>
    private static bool SameTree(Tree tree, Tree? other) =>
        other is not null
        && (tree with { Windows = [] }) == (other with { Windows = [] })
        && tree.Windows.Count == other.Windows.Count
        && tree.Windows.Zip(other.Windows)
            .All(pair =>
                (pair.First with { Nodes = [] }) == (pair.Second with { Nodes = [] })
                && pair.First.Nodes.SequenceEqual(pair.Second.Nodes)
            );

    private ScreenshotResult Capture(ScreenshotParams parameters, Call call)
    {
        var image = Picture(call);
        uint Size(int at) =>
            image.Length >= at + 4
                ? BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(at))
                : throw new DriverFailureException(Strange(call));
        var (width, height) = (Size(16), Size(20));
        var data =
            parameters.Format == ImageFormat.Png
                ? image
                : Jpeg(image, Math.Clamp(parameters.Quality ?? AndroidBackend.JpegQuality, (byte)1, (byte)100), call);
        return new ScreenshotResult(data, width, height, Geometry.Scale(), parameters.Format);
    }

    private static DriverFailure Strange(Call call) =>
        DriverFailure.Engine($"{call.Label}: the apksim engine sent a picture that cannot be read");

    /// <summary>The pixels of a PNG as RGBA.</summary>
    private static SKBitmap DecodePicture(byte[] image, Call call)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data) ?? throw new DriverFailureException(Strange(call));
        if (codec.Info.ColorType == SKColorType.Gray8)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the apksim engine sent a picture with no colors")
            );
        }

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var bitmap = new SKBitmap(info);
        if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            bitmap.Dispose();
            throw new DriverFailureException(Strange(call));
        }

        return bitmap;
    }

    private static Thumbnail Thumb(byte[] image, Call call)
    {
        using var bitmap = DecodePicture(image, call);
        var data = bitmap.GetPixelSpan().ToArray();
        return Thumbnail.FromPixels(new Pixels(data, bitmap.Width, bitmap.Height, bitmap.RowBytes, PixelOrder.Rgba));
    }

    private static byte[] Jpeg(byte[] image, byte quality, Call call)
    {
        using var bitmap = DecodePicture(image, call);
        DriverFailureException Failed(string reason) =>
            new(DriverFailure.Engine($"{call.Label}: the screenshot could not be written as JPEG: {reason}"));
        if (bitmap.Width > ushort.MaxValue || bitmap.Height > ushort.MaxValue)
        {
            throw Failed("it is too large");
        }

        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, quality) ?? throw Failed("it was not encoded");
        return encoded.ToArray();
    }

    public Tree ReadTree(Call call)
    {
        var views = Look(default, call);
        Secrets.Hide(views);
        return views.Tree;
    }

    public bool IsQuiet(Tree tree) =>
        _frames is { } frames && Call.Now - (frames.Since > _changedAt ? frames.Since : _changedAt) >= Input.Still;

    public SettleResult WaitStill(SettleParams @params, Call call) => Settled(@params, call);

    /// <summary>Says where to read on when the app is gone because it crashed.</summary>
    public DriverFailure Explained(DriverFailure failure)
    {
        var crashed =
            failure.Code == DriverErrorCode.AppNotOpen
            && Engine is { } engine
            && engine.HasEnded()
            && _instance.LastReport() != _lastReport;
        return crashed
            ? failure
                .WithMessage($"{failure.Message}; it crashed")
                .WithHint($"the report is {_instance.CrashReport()}, and can have what was typed in it")
            : failure;
    }

    /// <summary>.NET-only: upstream writes <c>map_err(|failure| self.explained(failure))</c>.</summary>
    private T Explaining<T>(Func<T> act)
    {
        try
        {
            return act();
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(Explained(failure.Failure));
        }
    }

    /// <summary>Ends an app this session started, which nobody else would. One it found running stays.</summary>
    public override void Close(Call call)
    {
        if (Engine is { } engine)
        {
            Engine = null;
            engine.Stop(_instance, call);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Close(new Call("closeSession", AndroidBackend.Cleanup, new CancelToken()));
        }

        base.Dispose(disposing);
    }

    public override ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call) =>
        this.Changing(session => session.LaunchApp(parameters, call));

    public override void CloseApp(string bundleId, Call call) =>
        this.Changing(session => session.StopApp(bundleId, call));

    public override InstalledAppInfo InstallApp(AppInstallParams parameters, Call call) =>
        this.Changing(session => session.Install(parameters, call));

    public override bool UninstallApp(string bundleId, Call call)
    {
        var removed = false;
        this.Changing(session =>
        {
            removed = session.RemoveApp(bundleId, call);
        });
        return removed;
    }

    public override IReadOnlyList<InstalledAppInfo> ListApps(Call call) => InstalledApps(call);

    public override void ClearAppData(string bundleId, Call call) =>
        this.Changing(session => session.ClearData(bundleId, call));

    public override ForegroundAppInfo? ForegroundApp(Call call) => Front(call);

    public override RawSnapshot Snapshot(SnapshotParams parameters, Call call)
    {
        var started = Call.Now;
        var limits = new Limits(parameters.MaxDepth, parameters.MaxChildren);
        var views = Explaining(() => Look(limits, call));
        Secrets.Hide(views);
        var captureMs = (Call.Now - started).TotalMilliseconds;
        var answer = Tree.Snapshot(views.Tree, Geometry, parameters, _appNames, captureMs);
        return answer with { Warnings = [.. answer.Warnings, .. views.Warnings] };
    }

    /// <summary>Nothing is drawn for a status bar, so none has to be made the same.</summary>
    public override ScreenshotResult Screenshot(ScreenshotParams parameters, Call call) =>
        Explaining(() => Capture(parameters, call));

    public override SettleResult Settle(SettleParams parameters, Call call) =>
        Explaining(() => Settled(parameters, call));

    public override void Tap(TapParams parameters, Call call) =>
        this.Changing(session => session.TapAt(parameters, call));

    public override void MultiTap(MultiTapParams parameters, Call call) =>
        this.Changing(session => session.TapTimes(parameters, call));

    public override void LongPress(LongPressParams parameters, Call call) =>
        this.Changing(session => session.PressAt(parameters, call));

    public override void Swipe(SwipeParams parameters, Call call) =>
        this.Changing(session => session.SwipeBetween(parameters, call));

    public override void Drag(DragParams parameters, Call call) =>
        this.Changing(session => session.DragBetween(parameters, call));

    public override void Fill(FillParams parameters, Call call) =>
        this.Changing(session => session.FillField(parameters, call));

    public override void TypeText(TypeParams parameters, Call call) =>
        this.Changing(session => session.TypeIntoFocus(parameters, call));

    public override void PressKey(PressKeyParams parameters, Call call) =>
        this.Changing(session => session.Press(parameters.Key, call));

    public override void DismissKeyboard(Call call) => this.Changing(session => session.CloseKeyboard(call));

    public override void Back(Call call) => this.Changing(session => session.GoBack(call));

    /// <summary>The engine takes the key and stays where it is: it has no launcher to go to.</summary>
    public override void Home(Call call) =>
        throw new DriverFailureException(
            DriverFailure
                .Unsupported($"{call.Label}: apksim has no home screen")
                .WithHint("close the app, or use an emulator")
        );

    public override void PressButton(HardwareButton button, Call call) =>
        this.Changing(session => session.PressHardware(button, call));

    public override void Alert(AlertAction action, Call call) =>
        this.Changing(session => session.AnswerAlert(action, call));

    /// <summary>An app has every permission it asks for from its start.</summary>
    public override void SetPermission(PermissionParams parameters, Call call)
    {
        _instance.RequireApp(parameters.BundleId, call);
        if (parameters.State != PermissionState.Grant)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported($"{call.Label}: apksim grants every permission, and takes none back")
                    .WithHint("use an emulator")
            );
        }
    }

    public override void SetLocation(LocationParams parameters, Call call)
    {
        _location = parameters;
        if (_control.Listens())
        {
            this.Changing(session => session.SendLocation(parameters, call));
        }
    }

    public override void ClearLocation(Call call)
    {
        _location = null;
        if (_control.Listens())
        {
            this.Changing(session =>
            {
                session._control.Act("location disable", call);
            });
        }
    }

    public override void SetAppearance(Appearance appearance, Call call)
    {
        _appearance = appearance;
        if (_control.Listens())
        {
            this.Changing(session => session.SendAppearance(appearance, call));
        }
    }

    public override void SetOrientation(Orientation orientation, Call call) =>
        this.Changing(session => session.Turn(orientation, call));
}
