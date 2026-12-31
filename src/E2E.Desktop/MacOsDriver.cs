// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Makomatic;

namespace E2E.Desktop;

/// <summary>
/// The macOS accessibility driver of the desktop engine: accessibility, input, launch, and capture, called in process
/// through the Makomatic package, which is another C# port of the <c>e2e-desktop-napi</c> crate. Every call that talks to
/// another process runs on a thread of its own and answers an <see cref="Envelope{T}"/> (<c>{ ok, data }</c> or
/// <c>{ ok, error }</c>), never an exception, so the engine maps each failure onto its error contract. Constructing it
/// on any other operating system throws <see cref="PlatformNotSupportedException"/>.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacOsDriver : IDesktopDriver
{
    /// <summary>The Makomatic driver the calls go to.</summary>
    private readonly MacDriver _driver;

    /// <summary>Creates the driver. <paramref name="version"/> is the version of the package it ships in.</summary>
    /// <exception cref="PlatformNotSupportedException">This is not macOS: the driver drives macOS apps only.</exception>
    public MacOsDriver(string? version = null)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException(
                $"the macOS desktop driver drives macOS apps only; this host is {RuntimeInformation.OSDescription}"
            );
        }

        _driver = new MacDriver(version);
    }

    /// <inheritdoc />
    public string Version => _driver.Version;

    /// <inheritdoc />
    public DriverStatus Status() => ToDriverStatus(_driver.Status());

    /// <inheritdoc />
    public bool? ScreenLocked() => _driver.ScreenLocked();

    /// <inheritdoc />
    public long? ProcessStarted(int pid) => _driver.ProcessStarted(pid);

    /// <inheritdoc />
    public Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token) => _driver.ProcessesCarryingAsync(token);

    /// <inheritdoc />
    public void ForgetProcess(int pid) => _driver.ForgetProcess(pid);

    public async Task<Envelope<Launched>> LaunchAsync(LaunchRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Launched>();
        }

        var envelope = await _driver.LaunchAsync(ToLaunchRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Launched>(envelope.Error!);
        }

        return Envelope<Launched>.Success(ToLaunched(envelope.Data!));
    }

    public async Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId)
    {
        var envelope = await _driver.RunningCopiesAsync(path, bundleId).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<IReadOnlyList<RunningCopy>>(envelope.Error!);
        }

        return Envelope<IReadOnlyList<RunningCopy>>.Success(ToRunningCopies(envelope.Data!));
    }

    public async Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs)
    {
        var envelope = await _driver.ReopenAsync(pid, started, inputId, timeoutMs).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Reopened>(envelope.Error!);
        }

        return Envelope<Reopened>.Success(ToReopened(envelope.Data!));
    }

    public async Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid)
    {
        var envelope = await _driver.ListWindowsAsync(pid).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<IReadOnlyList<RawWindow>>(envelope.Error!);
        }

        return Envelope<IReadOnlyList<RawWindow>>.Success(ToRawWindows(envelope.Data!));
    }

    public async Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request)
    {
        if (request is null)
        {
            return MissingRequest<RawSnapshot>();
        }

        var envelope = await _driver.SnapshotAsync(ToSnapshotRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<RawSnapshot>(envelope.Error!);
        }

        return Envelope<RawSnapshot>.Success(ToRawSnapshot(envelope.Data!));
    }

    public async Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request)
    {
        if (request is null)
        {
            return MissingRequest<RawSnapshot?>();
        }

        var envelope = await _driver.StatusItemsAsync(ToStatusItemsRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<RawSnapshot?>(envelope.Error!);
        }

        return Envelope<RawSnapshot?>.Success(envelope.Data is null ? null : ToRawSnapshot(envelope.Data));
    }

    /// <inheritdoc />
    public bool? InDock(int pid) => _driver.InDock(pid);

    public async Task<Envelope<Nothing>> ActAsync(ActRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Nothing>();
        }

        var envelope = await _driver.ActAsync(ToActRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    /// <inheritdoc />
    public uint InputId() => _driver.InputId();

    /// <inheritdoc />
    public void CancelInput(uint inputId) => _driver.CancelInput(inputId);

    public async Task<Envelope<Pressed>> PressAsync(PressRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Pressed>();
        }

        var envelope = await _driver.PressAsync(ToPressRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Pressed>(envelope.Error!);
        }

        return Envelope<Pressed>.Success(ToPressed(envelope.Data!));
    }

    public async Task<Envelope<ReleasedClipboard>> ReleaseClipboardAsync(uint holder)
    {
        var envelope = await _driver.ReleaseClipboardAsync(holder).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<ReleasedClipboard>(envelope.Error!);
        }

        return Envelope<ReleasedClipboard>.Success(ToReleasedClipboard(envelope.Data!));
    }

    public async Task<Envelope<Nothing>> CheckComboAsync(string combo)
    {
        var envelope = await _driver.CheckComboAsync(combo).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> FocusWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    )
    {
        var envelope = await _driver.FocusWindowAsync(pid, windowId, inputId, timeoutMs).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> CloseWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    )
    {
        var envelope = await _driver.CloseWindowAsync(pid, windowId, inputId, timeoutMs).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> PointerAsync(
        double x,
        double y,
        string kind,
        uint? inputId = null,
        int? timeoutMs = null,
        PointerTarget? target = null
    )
    {
        var targetValue = target is null ? null : ToPointerTarget(target);
        var envelope = await _driver.PointerAsync(x, y, kind, inputId, timeoutMs, targetValue).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> MouseMoveAsync(MouseMoveRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Nothing>();
        }

        var envelope = await _driver.MouseMoveAsync(ToMouseMoveRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> MouseDownAsync(MouseDownRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Nothing>();
        }

        var envelope = await _driver.MouseDownAsync(ToMouseDownRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<Nothing>> MouseUpAsync(MouseUpRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Nothing>();
        }

        var envelope = await _driver.MouseUpAsync(ToMouseUpRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    public async Task<Envelope<ReleasedPointer>> ReleasePointerAsync(uint holder)
    {
        var envelope = await _driver.ReleasePointerAsync(holder).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<ReleasedPointer>(envelope.Error!);
        }

        return Envelope<ReleasedPointer>.Success(ToReleasedPointer(envelope.Data!));
    }

    public async Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request)
    {
        if (request is null)
        {
            return MissingRequest<ScreenshotResult>();
        }

        var envelope = await _driver.ScreenshotAsync(ToScreenshotRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<ScreenshotResult>(envelope.Error!);
        }

        return Envelope<ScreenshotResult>.Success(ToScreenshotResult(envelope.Data!));
    }

    public async Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs)
    {
        var envelope = await _driver.MenuBarAsync(pid, timeoutMs).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<IReadOnlyList<RawMenuItem>>(envelope.Error!);
        }

        return Envelope<IReadOnlyList<RawMenuItem>>.Success(ToRawMenuItems(envelope.Data!));
    }

    public async Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request)
    {
        if (request is null)
        {
            return MissingRequest<IReadOnlyList<RawMenuLevelItem>>();
        }

        var envelope = await _driver.MenuLevelAsync(ToMenuLevelRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<IReadOnlyList<RawMenuLevelItem>>(envelope.Error!);
        }

        return Envelope<IReadOnlyList<RawMenuLevelItem>>.Success(ToRawMenuLevelItems(envelope.Data!));
    }

    public async Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request)
    {
        if (request is null)
        {
            return MissingRequest<Nothing>();
        }

        var envelope = await _driver.MenuClickAsync(ToMenuClickRequest(request)).ConfigureAwait(false);
        if (!envelope.Ok)
        {
            return ToError<Nothing>(envelope.Error!);
        }

        return Envelope<Nothing>.Success(Nothing.Value);
    }

    // The request mappers: the engine's requests to the Makomatic requests.

    private static Makomatic.LaunchRequest ToLaunchRequest(LaunchRequest request) =>
        new()
        {
            Path = request.Path,
            BundleId = request.BundleId,
            Arguments = request.Arguments,
            Environment = request.Environment,
            Token = request.Token,
            Activate = request.Activate,
            TimeoutMs = request.TimeoutMs,
            ClaimMs = request.ClaimMs,
            InputId = request.InputId,
        };

    private static Makomatic.SnapshotRequest ToSnapshotRequest(SnapshotRequest request) =>
        new(
            request.Pid,
            request.WindowId,
            request.MaxDepth,
            request.Interactive,
            request.OffscreenItems,
            request.TimeoutMs
        );

    private static Makomatic.StatusItemsRequest ToStatusItemsRequest(StatusItemsRequest request) =>
        new(request.Pid, request.MaxDepth, request.Interactive, request.OffscreenItems, request.TimeoutMs);

    private static Makomatic.ActRequest ToActRequest(ActRequest request) =>
        new()
        {
            Ref = request.Ref,
            Action = request.Action,
            Value = request.Value,
            Direction = request.Direction,
            Pages = request.Pages,
            Physical = request.Physical,
            InputId = request.InputId,
            TimeoutMs = request.TimeoutMs,
        };

    private static Makomatic.PressRequest ToPressRequest(PressRequest request) =>
        new()
        {
            Pid = request.Pid,
            WindowId = request.WindowId,
            Combo = request.Combo,
            Physical = request.Physical,
            InputId = request.InputId,
            BackgroundEdits = request.BackgroundEdits,
            Paste = request.Paste,
            ClipboardHolder = request.ClipboardHolder,
            TimeoutMs = request.TimeoutMs,
            FocusedRef = request.FocusedRef,
        };

    private static Makomatic.ScreenshotRequest ToScreenshotRequest(ScreenshotRequest request) =>
        new(request.WindowId, request.Path, request.TimeoutMs);

    private static Makomatic.MenuLevelRequest ToMenuLevelRequest(MenuLevelRequest request) =>
        new(request.Pid, request.Path, request.TimeoutMs);

    private static Makomatic.MenuClickRequest ToMenuClickRequest(MenuClickRequest request) =>
        new(request.Pid, request.Path, request.Titles, request.InputId, request.TimeoutMs);

    private static Makomatic.MouseMoveRequest ToMouseMoveRequest(MouseMoveRequest request) =>
        new()
        {
            X = request.X,
            Y = request.Y,
            Steps = request.Steps,
            PointerHolder = request.PointerHolder,
            InputId = request.InputId,
            TimeoutMs = request.TimeoutMs,
            Target = request.Target is null ? null : ToPointerTarget(request.Target),
        };

    private static Makomatic.MouseDownRequest ToMouseDownRequest(MouseDownRequest request) =>
        new()
        {
            X = request.X,
            Y = request.Y,
            Button = request.Button,
            PointerHolder = request.PointerHolder,
            InputId = request.InputId,
            TimeoutMs = request.TimeoutMs,
            Target = request.Target is null ? null : ToPointerTarget(request.Target),
        };

    private static Makomatic.MouseUpRequest ToMouseUpRequest(MouseUpRequest request) =>
        new()
        {
            Button = request.Button,
            PointerHolder = request.PointerHolder,
            InputId = request.InputId,
            TimeoutMs = request.TimeoutMs,
        };

    private static Makomatic.PointerTarget? ToPointerTarget(PointerTarget target) =>
        new(target.Pid, target.WindowId, target.Sheet, target.SheetId, target.Content);

    // The answer mappers: the Makomatic records to the engine's records.

    private static Launched ToLaunched(Makomatic.Launched launched) =>
        new(launched.Pid, launched.App, launched.BundleId, launched.Started, launched.RunningBefore);

    private static RunningCopy ToRunningCopy(Makomatic.RunningCopy copy) =>
        new(copy.Pid, copy.App, copy.BundleId, copy.Started, copy.Active);

    private static IReadOnlyList<RunningCopy> ToRunningCopies(IReadOnlyList<Makomatic.RunningCopy> copies) =>
        [.. copies.Select(ToRunningCopy)];

    private static Reopened ToReopened(Makomatic.Reopened reopened) => new(reopened.Sent, reopened.Window);

    private static RawWindow ToRawWindow(Makomatic.RawWindow window)
    {
        Rect? bounds = null;
        var windowBounds = window.Bounds;
        if (windowBounds is { } windowRect)
        {
            bounds = ToRect(windowRect);
        }

        return new()
        {
            Id = window.Id,
            Title = window.Title,
            IsFocused = window.IsFocused,
            SheetFocused = window.SheetFocused,
            SheetId = window.SheetId,
            IsMain = window.IsMain,
            Visible = window.Visible,
            Accessible = window.Accessible,
            Minimized = window.Minimized,
            Pid = window.Pid,
            Bounds = bounds,
            System = window.System,
        };
    }

    private static Rect ToRect(Makomatic.Rect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    private static IReadOnlyList<RawWindow> ToRawWindows(IReadOnlyList<Makomatic.RawWindow> windows) =>
        [.. windows.Select(ToRawWindow)];

    private static RawSnapshot ToRawSnapshot(Makomatic.RawSnapshot snapshot) =>
        new()
        {
            App = null,
            SnapshotId = snapshot.SnapshotId,
            Complete = snapshot.Complete,
            TimedOut = snapshot.TimedOut,
            RootUnread = snapshot.RootUnread,
            Truncated = snapshot.Truncated,
            Tree = ToRawNode(snapshot.Tree),
            Window = snapshot.Window is null ? null : new SnapshotWindow(snapshot.Window.Id, snapshot.Window.Title),
        };

    private static RawNode ToRawNode(Makomatic.RawNode node)
    {
        Rect? bounds = null;
        var nodeBounds = node.Bounds;
        if (nodeBounds is { } nodeRect)
        {
            bounds = ToRect(nodeRect);
        }

        return new()
        {
            RefId = node.RefId,
            Role = node.Role,
            Name = node.Name,
            Value = node.Value,
            Description = node.Description,
            Hint = node.Hint,
            Level = node.Level,
            Placeholder = node.Placeholder,
            NativeId = node.NativeId is null ? null : new NativeId(node.NativeId.Kind, node.NativeId.Value),
            States = node.States,
            AvailableActions = node.AvailableActions,
            ScrollAxes = node.ScrollAxes,
            Bounds = bounds,
            SubtreeTruncated = node.SubtreeTruncated,
            ChildrenCount = node.ChildrenCount,
            Elided = node.Elided,
            Children = ToRawNodes(node.Children),
        };
    }

    private static IReadOnlyList<RawNode>? ToRawNodes(IReadOnlyList<Makomatic.RawNode>? nodes)
    {
        if (nodes is null)
        {
            return null;
        }

        return [.. nodes.Select(ToRawNode)];
    }

    private static RawMenuItem ToRawMenuItem(Makomatic.RawMenuItem item)
    {
        IReadOnlyList<RawMenuItem>? submenu = null;
        if (item.Submenu is not null)
        {
            submenu = ToRawMenuItems(item.Submenu);
        }

        return new(item.Title, item.Enabled, item.Checked, item.Shortcut, submenu);
    }

    private static RawMenuLevelItem ToRawMenuLevelItem(Makomatic.RawMenuLevelItem item) =>
        new(item.Title, item.Enabled, item.HasSubmenu);

    private static IReadOnlyList<RawMenuItem> ToRawMenuItems(IReadOnlyList<Makomatic.RawMenuItem> items) =>
        [.. items.Select(ToRawMenuItem)];

    private static IReadOnlyList<RawMenuLevelItem> ToRawMenuLevelItems(
        IReadOnlyList<Makomatic.RawMenuLevelItem> items
    ) => [.. items.Select(ToRawMenuLevelItem)];

    private static Pressed ToPressed(Makomatic.Pressed pressed) => new(pressed.Copied);

    private static ReleasedClipboard ToReleasedClipboard(Makomatic.ReleasedClipboard clipboard) =>
        new(clipboard.Restored);

    private static ReleasedPointer ToReleasedPointer(Makomatic.ReleasedPointer pointer) => new(pointer.Released);

    private static ScreenshotResult ToScreenshotResult(Makomatic.ScreenshotResult result) => new(result.ScaleFactor);

    private static DriverStatus ToDriverStatus(Makomatic.DriverStatus status) =>
        new(status.Accessibility, status.ScreenRecording);

    // The error mappers.

    private static DriverError ToDriverError(Makomatic.DriverError error) =>
        new(
            error.Code,
            error.Message,
            error.Disposition is null ? null : new Disposition(error.Disposition.Delivery),
            error.Details
        );

    private static Envelope<T> ToError<T>(Makomatic.DriverError error) => Envelope<T>.Failure(ToDriverError(error));

    private static Envelope<T> MissingRequest<T>() =>
        Envelope<T>.Failure(
            Failure.Refused(Codes.InvalidArgs, "an argument of the call is missing or of the wrong type").ToError()
        );
}
