// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static E2E.Desktop.NativeCalls;

namespace E2E.Desktop.Win;

/// <summary>
/// The Windows driver of the desktop engine: UI Automation, input, launch, and capture, called in process through P/Invoke and
/// COM. Port of the Windows half of the <c>e2e-desktop-napi</c> crate (<c>lib.rs</c> and <c>win</c>), which upstream loads into
/// Node through NAPI-RS. Every call that talks to another process runs on a thread of its own, in COM's multithreaded apartment,
/// and answers an <see cref="Envelope{T}"/> (<c>{ ok, data }</c> or <c>{ ok, error }</c>), never an exception, so the engine maps
/// each failure onto its error contract. Constructing it on any other operating system throws
/// <see cref="PlatformNotSupportedException"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDriver : IDesktopDriver
{
    /// <summary>Creates the driver. <paramref name="version"/> is the version of the package it ships in, which the loader reads; the assembly's version by default.</summary>
    /// <exception cref="PlatformNotSupportedException">This is not Windows on x64: the driver is built for nothing else.</exception>
    public WindowsDriver(string? version = null)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            throw new PlatformNotSupportedException(
                $"the Windows desktop driver drives Windows apps on x64 only; this host is {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})"
            );
        }

        Version = version
            ?? typeof(WindowsDriver)
                .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion
            ?? "unknown";
    }

    /// <inheritdoc />
    public string Version { get; }

    /// <summary>Runs <paramref name="work"/> on a thread of its own, which joins COM's multithreaded apartment first, and answers its envelope.</summary>
    private static Task<Envelope<T>> Blocking<T>(Func<T> work) =>
        NativeCalls.Blocking(() =>
        {
            Mod.PrepareThread();
            return work();
        });

    private static Task<Envelope<T>> NoMenuBar<T>() =>
        Task.FromResult(
            Envelope<T>.Failure(
                Failure.Refused(Codes.ActionNotSupported, "the menu bar is read and clicked on macOS only").ToError()
            )
        );

    /// <inheritdoc />
    /// <remarks>UI Automation and window capture need no permission on Windows.</remarks>
    public DriverStatus Status() => new(true, true);

    /// <inheritdoc />
    public bool? ScreenLocked() => SystemInfo.ScreenLocked();

    /// <inheritdoc />
    public long? ProcessStarted(int pid) => ProcessInfo.Started(pid);

    /// <inheritdoc />
    /// <remarks>It reads every process, which takes tens of milliseconds, so it runs on a pool thread.</remarks>
    public async Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token)
    {
        try
        {
            return await Task.Run(() => ProcessInfo.Carrying(token)).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void ForgetProcess(int pid) => E2E.Desktop.Refs.ForgetProcess(pid);

    /// <inheritdoc />
    public Task<Envelope<Launched>> LaunchAsync(LaunchRequest request)
    {
        // The budget counts from the call, not from when the thread picks the work up.
        var asked = Instant.Now;
        return Blocking(() =>
        {
            var environment = request
                .Environment.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ThenBy(pair => pair.Value, StringComparer.Ordinal)
                .ToList();
            return Launch.Start(
                new Launch.Request
                {
                    Path = request.Path,
                    BundleId = request.BundleId,
                    Arguments = request.Arguments,
                    Environment = environment,
                    Token = request.Token,
                    Activate = request.Activate,
                    Timeout = TimeSpan.FromMilliseconds(Math.Max(request.TimeoutMs, 0)),
                    Claim = TimeSpan.FromMilliseconds(Math.Max(request.ClaimMs, 0)),
                    Asked = asked,
                    InputId = request.InputId,
                }
            );
        });
    }

    /// <inheritdoc />
    /// <remarks>Refused on Windows: no session attaches to a running copy there.</remarks>
    public Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId) =>
        Blocking(() => Launch.Running(path, bundleId));

    /// <inheritdoc />
    /// <remarks>Refused on Windows.</remarks>
    public Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs)
    {
        var deadline = Deadline(timeoutMs);
        return Blocking(() => Launch.Reopen(pid, started, inputId, deadline));
    }

    /// <inheritdoc />
    public Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid) =>
        Blocking<IReadOnlyList<RawWindow>>(() => WindowList.List(pid));

    /// <inheritdoc />
    /// <remarks>Every item of a long list the read reaches is read in order, whatever <c>OffscreenItems</c> asks.</remarks>
    public Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
            Snapshot.Take(
                new Snapshot.Request(
                    request.Pid,
                    WindowId(request.WindowId),
                    Math.Max(request.MaxDepth, 0),
                    request.Interactive,
                    deadline
                )
            )
        );
    }

    /// <inheritdoc />
    /// <remarks>Always null on Windows: the notification area's icons are not read.</remarks>
    public Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request) =>
        Task.FromResult(Envelope<RawSnapshot?>.Success(null));

    /// <inheritdoc />
    /// <remarks>Windows has no Dock, and no app there is read by anything but its windows: true while the process runs.</remarks>
    public bool? InDock(int pid) => ProcessInfo.Started(pid) is null ? null : true;

    /// <inheritdoc />
    public Task<Envelope<Nothing>> ActAsync(ActRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
        {
            string Text() =>
                request.Value ?? throw Failure.Refused(Codes.InvalidArgs, $"{request.Action} needs a value");
            DriverAction action = request.Action switch
            {
                "click" => new DriverAction.Click(),
                "doubleClick" => new DriverAction.DoubleClick(),
                "rightClick" => new DriverAction.RightClick(),
                "focus" => new DriverAction.Focus(),
                "clear" => new DriverAction.Clear(),
                "check" => new DriverAction.Check(true),
                "uncheck" => new DriverAction.Check(false),
                "scrollTo" => new DriverAction.ScrollTo(),
                "hover" => new DriverAction.Hover(),
                "setValue" => new DriverAction.SetValue(Text()),
                "selectAll" => new DriverAction.SelectAll(),
                "select" => new DriverAction.Select(Text()),
                "scroll" => new DriverAction.Scroll(request.Direction ?? "down", request.Pages ?? 0.5),
                "type" => new DriverAction.Type(Text(), request.Physical ?? false),
                var other => throw Failure.Refused(Codes.InvalidArgs, $"no action \"{other}\""),
            };
            Actions.Act(request.Ref, action, request.InputId, deadline);
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    /// <remarks>Unique across every worker of the process, which share the driver's cancel marks.</remarks>
    public uint InputId() => Runs.NextInputId();

    /// <inheritdoc />
    public void CancelInput(uint inputId) => Runs.CancelInput(inputId);

    /// <inheritdoc />
    /// <remarks>Nothing is saved on Windows, so nothing goes back.</remarks>
    public Task<Envelope<ReleasedClipboard>> ReleaseClipboardAsync(uint holder) =>
        Blocking(() => new ReleasedClipboard(false));

    /// <inheritdoc />
    public Task<Envelope<Nothing>> CheckComboAsync(string combo) =>
        Blocking(() =>
        {
            Input.CheckCombo(combo);
            return Nothing.Value;
        });

    /// <inheritdoc />
    public Task<Envelope<Pressed>> PressAsync(PressRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
        {
            Actions.Press(
                request.Pid,
                WindowId(request.WindowId),
                request.Combo,
                request.Physical,
                request.FocusedRef,
                request.InputId,
                deadline
            );
            // A Copy here goes through the keyboard, so no text comes back; `Paste` is for macOS.
            return new Pressed();
        });
    }

    /// <inheritdoc />
    /// <remarks>Brings a window and its app forward. <paramref name="inputId"/> names it, so <see cref="CancelInput"/> stops it before it changes the focus.</remarks>
    public Task<Envelope<Nothing>> FocusWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    )
    {
        var deadline = Deadline(timeoutMs ?? 60_000);
        return Blocking(() =>
        {
            Actions.FocusWindow(pid, WindowId(windowId), inputId, deadline);
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    /// <remarks>Closes a window as its close button does. <paramref name="inputId"/> names it, so <see cref="CancelInput"/> stops it before the button is pressed.</remarks>
    public Task<Envelope<Nothing>> CloseWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    )
    {
        var deadline = Deadline(timeoutMs ?? 60_000);
        return Blocking(() =>
        {
            Actions.CloseWindow(pid, WindowId(windowId), inputId, deadline);
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    /// <remarks>
    /// Physical pointer input at a point on screen: <c>tap</c>, <c>doubleTap</c>, <c>secondaryTap</c>, or <c>hover</c>. With a
    /// target, no click goes once another window covers the point.
    /// </remarks>
    public Task<Envelope<Nothing>> PointerAsync(
        double x,
        double y,
        string kind,
        uint? inputId = null,
        int? timeoutMs = null,
        PointerTarget? target = null
    )
    {
        // No budget given: the call sends at once, as before `timeoutMs` was passed.
        var deadline = Deadline(timeoutMs ?? 60_000);
        return Blocking(() =>
        {
            Actions.PointerAt(x, y, kind, inputId, deadline, ParsePointerTarget(target));
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    public Task<Envelope<Nothing>> MouseMoveAsync(MouseMoveRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
        {
            Actions.MouseMove(
                request.X,
                request.Y,
                request.Steps,
                request.PointerHolder,
                request.InputId,
                deadline,
                ParsePointerTarget(request.Target)
            );
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    public Task<Envelope<Nothing>> MouseDownAsync(MouseDownRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
        {
            Actions.MouseDown(
                request.X,
                request.Y,
                request.Button,
                request.PointerHolder,
                request.InputId,
                deadline,
                ParsePointerTarget(request.Target)
            );
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    public Task<Envelope<Nothing>> MouseUpAsync(MouseUpRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
        {
            Actions.MouseUp(request.Button, request.PointerHolder, request.InputId, deadline);
            return Nothing.Value;
        });
    }

    /// <inheritdoc />
    public Task<Envelope<ReleasedPointer>> ReleasePointerAsync(uint holder) =>
        Blocking(() => new ReleasedPointer(Actions.ReleasePointer(holder)));

    /// <summary>The driver's own form of a <see cref="PointerTarget"/>. Rust's <c>parse_pointer_target</c>.</summary>
    private static PointTarget? ParsePointerTarget(PointerTarget? target) =>
        target is null
            ? null
            : new PointTarget(
                target.Pid,
                WindowId(target.WindowId),
                target.Sheet ? Sheet.Any : Sheet.None,
                target.Content ?? false
            );

    /// <inheritdoc />
    /// <remarks>Refused on Windows: a Windows app has no menu bar of the system's, and each window draws its own menu, if any.</remarks>
    public Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs) =>
        NoMenuBar<IReadOnlyList<RawMenuItem>>();

    /// <inheritdoc />
    /// <remarks>Refused on Windows.</remarks>
    public Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request) =>
        NoMenuBar<IReadOnlyList<RawMenuLevelItem>>();

    /// <inheritdoc />
    /// <remarks>Refused on Windows.</remarks>
    public Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request) => NoMenuBar<Nothing>();

    /// <inheritdoc />
    public Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request)
    {
        var deadline = Deadline(request.TimeoutMs);
        return Blocking(() =>
            new ScreenshotResult(SystemInfo.Screenshot(WindowId(request.WindowId), request.Path, deadline))
        );
    }
}
