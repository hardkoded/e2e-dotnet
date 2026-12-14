// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using E2E.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Windows.SDK.BuildTools.WinApp.UIAutomation;

namespace E2E.WinApp;

/// <summary>
/// The <see cref="IWindowDriver"/> over the winapp UI Automation library: the one type that uses the library, so the rest of the
/// engine builds and tests on any platform. Element handles are the library's selector slugs (<c>btn-save-c3d4</c>, or the automation
/// id when it is unique), which stay the same across inspections of the same element; the driver keeps, per window, the elements its
/// newest inspection read, since the library acts on the element object, not the slug. Processes it launched are ended by <see cref="CloseAsync"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class UiAutomationDriver : IWindowDriver
{
    /// <summary>How deep one inspection walks. The library's own default depth is shallower than a WinUI page.</summary>
    private const int InspectDepth = 64;

    /// <summary>How many windows the driver keeps elements for; the window inspected longest ago goes first.</summary>
    private const int MaxWindows = 64;

    /// <summary>How long the foreground is given to change after it was asked to, before the request counts as refused.</summary>
    private static readonly TimeSpan ForegroundGrace = TimeSpan.FromSeconds(1);

    /// <summary>How often the foreground is read while waiting for it.</summary>
    private static readonly TimeSpan ForegroundPoll = TimeSpan.FromMilliseconds(25);

    /// <summary>How long a focus or activation call made as the app's own thread is waited for. Upstream's <c>INVOKE_WAIT</c>.</summary>
    private static readonly TimeSpan InvokeWait = TimeSpan.FromMilliseconds(1_500);

    /// <summary>How long an edit control is given to answer a message sent to it. Upstream's <c>IDLE_WAIT_MS</c>.</summary>
    private const uint IdleWaitMs = 1_000;

    /// <summary>Window classes that are never part of the app's UI: the drop shadow Windows paints under a menu or list.</summary>
    private const uint GwOwner = 4;

    private static readonly string[] IgnoredWindowClasses = ["SysShadow"];

    private readonly ServiceProvider _services;
    private readonly IUiAutomation _automation;
    private readonly IUiTargetResolver _targets;
    private readonly IKeyboardInput _keyboard;
    private readonly IMouseInput _mouse;
    private readonly ISystemUiQuery _system;
    private readonly OrderedDictionary<long, Dictionary<string, (UiElement Element, UiTarget Target)>> _elements = [];
    private readonly Dictionary<int, WindowProcess> _processes = [];
    private readonly Lock _lock = new();
    private int _anonymous;

    public UiAutomationDriver()
    {
        _services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddWinAppUiAutomation()
            .BuildServiceProvider();
        _automation = _services.GetRequiredService<IUiAutomation>();
        _targets = _services.GetRequiredService<IUiTargetResolver>();
        _keyboard = _services.GetRequiredService<IKeyboardInput>();
        _mouse = _services.GetRequiredService<IMouseInput>();
        _system = _services.GetRequiredService<ISystemUiQuery>();
    }

    public async Task<LaunchedApp> LaunchAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        Action<AppLogEntry>? log,
        CancellationToken cancellationToken
    )
    {
        var process = await WindowProcess
            .StartAsync(executable, arguments, workingDirectory, timeout, log, pid => Windows(pid), cancellationToken)
            .ConfigureAwait(false);
        lock (_lock)
        {
            _processes[process.ProcessId] = process;
        }

        return new LaunchedApp(
            process.ProcessId,
            process.MainWindow,
            Path.GetFileNameWithoutExtension(executable),
            Owned: true
        );
    }

    public async Task<LaunchedApp> AttachAsync(string app, CancellationToken cancellationToken)
    {
        UiTarget target;
        try
        {
            target = await _targets.ResolveAsync(app, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Translate(cause);
        }

        var window =
            target.WindowHandle != 0 ? target.WindowHandle : Windows(target.ProcessId).FirstOrDefault()?.Handle ?? 0;
        if (window == 0)
        {
            throw new WindowDriverException(DriverFault.AppNotFound, $"{app} has no visible window");
        }

        return new LaunchedApp(
            target.ProcessId,
            window,
            target.ProcessName is { Length: > 0 } name ? name : app,
            Owned: false
        );
    }

    public async Task CloseAsync(LaunchedApp app, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(app);
        WindowProcess? process;
        lock (_lock)
        {
            _processes.Remove(app.ProcessId, out process);
        }

        if (process is not null)
        {
            await process.KillAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
    }

    public Task<IReadOnlyList<WindowInfo>> WindowsAsync(int processId, CancellationToken cancellationToken) =>
        Run(() => Windows(processId), cancellationToken);

    public Task<RawElement> InspectAsync(long windowHandle, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var target = UiTarget.FromWindowHandle((IntPtr)windowHandle);
                var elements = await _automation.InspectAsync(target, null!, InspectDepth, token).ConfigureAwait(false);
                var (root, children) = Nest(elements, windowHandle);
                var read = new Dictionary<string, (UiElement, UiTarget)>(StringComparer.Ordinal);
                var selection = await ReadSelectionAsync(target, root, children, token).ConfigureAwait(false);
                // Windows gives no input to a disabled window, as a window is while a dialog is open over it, though the
                // controls in it still read as enabled themselves (upstream's `takes_input` in `win/window_list.rs`).
                var takesInput = IsWindowEnabled((IntPtr)windowHandle);
                // UI Automation nests a window the observed one owns (a dialog) inside it, and that window takes input of its
                // own: the other windows of the process tell it apart (upstream's per-element `host` in `win/snapshot.rs`).
                GetWindowThreadProcessId((IntPtr)windowHandle, out var processId);
                var facts = new WindowFacts(
                    [.. Windows((int)processId).Where(window => window.Handle != windowHandle)],
                    PasswordEdits(windowHandle)
                );
                var raw = ToRaw(root, children, target, read, selection, isRoot: true, takesInput, facts);
                Remember(windowHandle, read);
                return raw;
            },
            cancellationToken
        );

    public Task<string?> FocusedAsync(long windowHandle, CancellationToken cancellationToken) =>
        RunAsync<string?>(
            async token =>
            {
                try
                {
                    var focused = await _automation
                        .GetFocusedElementAsync(UiTarget.FromWindowHandle((IntPtr)windowHandle), token)
                        .ConfigureAwait(false);
                    return focused is null ? null : ObservedHandleOf(windowHandle, focused);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    // No focus is not a failure of the observation.
                    return null;
                }
            },
            cancellationToken
        );

    public Task<string> InvokeAsync(string handle, InvokeKind kind, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (element, target) = Lookup(handle);
                if (kind == InvokeKind.Auto)
                {
                    return await _automation.InvokeAsync(target, element, token).ConfigureAwait(false);
                }

                var result = await _automation
                    .InvokeAsync(target, element, ToAction(kind), token)
                    .ConfigureAwait(false);
                return result.Pattern;
            },
            cancellationToken
        );

    /// <summary>
    /// Sets a field's whole text. An edit control that is a window of its own is focused in place and takes the text as its own message
    /// (<c>WM_SETTEXT</c>), which leaves its window behind and the caret at the start, as upstream's <c>set_text</c> sets a field UI
    /// Automation's proxies serve; any other field takes it through its Value pattern.
    /// </summary>
    public Task SetValueAsync(string handle, string text, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (element, target) = Lookup(handle);
                var hwnd = NativeWindowOf(element, target);
                if (hwnd != IntPtr.Zero && IsEdit(hwnd))
                {
                    if ((GetWindowLongPtrW(hwnd, GwlStyle) & EsReadOnly) != 0)
                    {
                        throw new WindowDriverException(DriverFault.ValueRejected, "the field is read-only");
                    }

                    // A key pressed next goes to the field, as after a Value pattern's own focus.
                    InApp(hwnd, "set the value", static field => SetFocus(field));
                    if (
                        SendMessageTimeoutText(hwnd, WmSetText, 0, text, SmtoAbortIfHung, IdleWaitMs, out var taken)
                            == 0
                        || taken == 0
                    )
                    {
                        throw new WindowDriverException(DriverFault.Other, "the field did not take the text");
                    }

                    return true;
                }

                await _automation.SetValueAsync(target, element, text, token).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    /// <summary>Whether a window is an edit control: a Win32, Windows Forms, or rich edit box.</summary>
    private bool IsEdit(IntPtr hwnd) =>
        (_system.GetWindowClassName((long)hwnd) ?? "").Contains("edit", StringComparison.OrdinalIgnoreCase);

    public Task FocusAsync(string handle, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (element, target) = Lookup(handle);
                // UI Automation's focus brings the control's window to the front first, which takes the keyboard from the app the user
                // has in front: a control that is a window of its own takes its thread's focus in place instead.
                var hwnd = NativeWindowOf(element, target);
                if (
                    hwnd != IntPtr.Zero
                    && InApp(hwnd, "focus", static window => SetFocus(window))
                    && Until(() => HoldsFocus(hwnd))
                )
                {
                    return true;
                }

                await _automation.FocusAsync(target, element, token).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    public Task ScrollIntoViewAsync(string handle, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (element, target) = Lookup(handle);
                await _automation.ScrollIntoViewAsync(target, element, token).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    public Task ScrollAsync(string handle, ScrollDirection direction, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (element, target) = Lookup(handle);
                await _automation
                    .ScrollContainerAsync(target, element, direction.ToString().ToLowerInvariant(), null!, token)
                    .ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    public Task SendKeysAsync(long windowHandle, string keys, bool verbatim, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var actions = ParseKeys(keys, verbatim);
                // WinUI controls are windowless, so posted messages are dropped: input goes through SendInput, to the foreground window.
                _keyboard.Send(windowHandle, actions, KeyTransport.SendInput);
                return true;
            },
            cancellationToken
        );

    public Task PostKeysAsync(long windowHandle, string keys, bool verbatim, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var actions = ParseKeys(keys, verbatim);
                // The control that holds the focus of the window's thread takes the key, as it would from the keyboard; a focus in
                // another top-level window of the thread is not this window's.
                var focus = FocusWindowOf((IntPtr)windowHandle);
                var target =
                    focus != IntPtr.Zero && _system.GetRootWindow((long)focus) == windowHandle
                        ? (long)focus
                        : windowHandle;
                _keyboard.Send(target, actions, KeyTransport.PostMessage);
                return true;
            },
            cancellationToken
        );

    public Task SelectAllAsync(string handle, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var (element, target) = Lookup(handle);
                var hwnd = NativeWindowOf(element, target);
                if (hwnd == IntPtr.Zero || !IsEdit(hwnd))
                {
                    throw new WindowDriverException(DriverFault.NotSupported, "the control has no text to select");
                }

                if (SendMessageTimeoutW(hwnd, EmSetSel, 0, -1, SmtoAbortIfHung, IdleWaitMs, out _) == 0)
                {
                    throw new WindowDriverException(DriverFault.Other, "the field did not answer the selection");
                }

                return true;
            },
            cancellationToken
        );

    public Task RightClickAsync(string handle, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var (element, target) = Lookup(handle);
                var hwnd = NativeWindowOf(element, target);
                if (hwnd == IntPtr.Zero)
                {
                    throw new WindowDriverException(
                        DriverFault.NotSupported,
                        "the control has no window of its own to ask for its context menu"
                    );
                }

                if (element.Width <= 0 || element.Height <= 0)
                {
                    throw new WindowDriverException(DriverFault.Offscreen, "the control has no place on screen");
                }

                // A right click activates the window it lands in, and an app opens its menu from its active window (Windows Forms owns a
                // context menu by it). The window is made the active one of its app, which leaves it behind the window in front.
                var window = (IntPtr)_system.GetRootWindow((long)hwnd);
                if (window != IntPtr.Zero && ActiveWindowOf(window) != window)
                {
                    InApp(window, "right click", static active => SetActiveWindow(active));
                }

                var x = Round(element.X + (element.Width / 2));
                var y = Round(element.Y + (element.Height / 2));
                var point = (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
                if (!PostMessage(hwnd, WmContextMenu, hwnd, point))
                {
                    throw new WindowDriverException(
                        DriverFault.Other,
                        $"right click: the request could not be posted (error {Marshal.GetLastPInvokeError()})"
                    );
                }

                return true;
            },
            cancellationToken
        );

    /// <summary>A key string in the library's grammar, or literal text when <paramref name="verbatim"/>, as the library's key actions.</summary>
    private static IReadOnlyList<KeyAction> ParseKeys(string keys, bool verbatim)
    {
        try
        {
            return verbatim ? KeyStringParser.ParseVerbatim(keys) : KeyStringParser.Parse(keys);
        }
        catch (FormatException cause)
        {
            throw new WindowDriverException(DriverFault.Other, $"the key string is not valid: {cause.Message}", cause);
        }
    }

    public Task ClickAsync(Point screen, bool doubleClick, bool rightClick, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                _mouse.Click(Round(screen.X), Round(screen.Y), doubleClick, rightClick);
                return true;
            },
            cancellationToken
        );

    public Task HoverAsync(Point screen, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                _mouse.Hover(Round(screen.X), Round(screen.Y));
                return true;
            },
            cancellationToken
        );

    public Task DragAsync(Point from, Point to, TimeSpan hold, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                _mouse.Drag(
                    Round(from.X),
                    Round(from.Y),
                    Round(to.X),
                    Round(to.Y),
                    rightButton: false,
                    holdMs: (int)Math.Clamp(hold.TotalMilliseconds, 0, int.MaxValue)
                );
                return true;
            },
            cancellationToken
        );

    public Task ScrollWheelAsync(Point screen, int notches, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                _mouse.ScrollWheel(Round(screen.X), Round(screen.Y), notches * 120);
                return true;
            },
            cancellationToken
        );

    /// <summary>
    /// Brings the window forward, restoring it first when it is minimized. Windows refuses the request when another process holds the
    /// input (the user is typing elsewhere, the desktop is locked); then the input that would follow would land in that other app, so
    /// the refusal is a failure, not a success.
    /// </summary>
    public Task ForegroundAsync(long windowHandle, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var hwnd = (IntPtr)windowHandle;
                if (IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SwRestore);
                }

                if (ForegroundGuard.NoInteractiveDesktop())
                {
                    throw new WindowDriverException(
                        DriverFault.ForegroundLost,
                        "there is no interactive desktop to bring the app window forward on: the session is locked or on a secure desktop"
                    );
                }

                SetForegroundWindow(hwnd);
                if (!AwaitForeground(hwnd))
                {
                    // Windows refuses the request from a process that has not had the input lately; attached to the input of the
                    // thread that has, the request is honoured. Then it is refused for good: another app holds the input.
                    var current = GetWindowThreadProcessId(GetForegroundWindow(), out _);
                    var own = GetCurrentThreadId();
                    var attached = current != 0 && current != own && AttachThreadInput(own, current, true);
                    try
                    {
                        // SetForegroundWindow still answers false while attached; BringWindowToTop is what moves the foreground.
                        SetForegroundWindow(hwnd);
                        BringWindowToTop(hwnd);
                    }
                    finally
                    {
                        if (attached)
                        {
                            AttachThreadInput(own, current, false);
                        }
                    }

                    if (!AwaitForeground(hwnd))
                    {
                        throw new WindowDriverException(
                            DriverFault.ForegroundLost,
                            "the app window could not be brought to the foreground: another app holds the input"
                        );
                    }
                }

                return true;
            },
            cancellationToken
        );

    public Task<RawScreenshot> ScreenshotAsync(long windowHandle, CancellationToken cancellationToken) =>
        RunAsync(
            async token =>
            {
                var (pixels, width, height) = await _automation
                    .ScreenshotAsync(
                        UiTarget.FromWindowHandle((IntPtr)windowHandle),
                        null!,
                        captureScreen: false,
                        focus: false,
                        token
                    )
                    .ConfigureAwait(false);
                return new RawScreenshot(pixels, width, height);
            },
            cancellationToken
        );

    public Task ResizeAsync(long windowHandle, int width, int height, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                var hwnd = (IntPtr)windowHandle;
                var scale = ScaleOf(hwnd);
                if (
                    !SetWindowPos(
                        hwnd,
                        IntPtr.Zero,
                        0,
                        0,
                        Round(width * scale),
                        Round(height * scale),
                        SwpNoMove | SwpNoZOrder | SwpNoActivate
                    )
                )
                {
                    throw new WindowDriverException(
                        DriverFault.Other,
                        $"the window could not be resized (error {Marshal.GetLastPInvokeError()})"
                    );
                }

                return true;
            },
            cancellationToken
        );

    public Task ShowAsync(long windowHandle, WindowState state, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                ShowWindow(
                    (IntPtr)windowHandle,
                    state switch
                    {
                        WindowState.Maximized => SwMaximize,
                        WindowState.Minimized => SwMinimize,
                        _ => SwRestore,
                    }
                );
                return true;
            },
            cancellationToken
        );

    public Task CloseWindowAsync(long windowHandle, CancellationToken cancellationToken) =>
        Run(
            () =>
            {
                PostMessage((IntPtr)windowHandle, WmClose, IntPtr.Zero, IntPtr.Zero);
                return true;
            },
            cancellationToken
        );

    /// <summary>Ends every process the driver started, each within the cleanup budget, then releases the library. One failure skips nothing.</summary>
    public async ValueTask DisposeAsync()
    {
        List<WindowProcess> processes;
        lock (_lock)
        {
            processes = [.. _processes.Values];
            _processes.Clear();
            _elements.Clear();
        }

        try
        {
            foreach (var process in processes)
            {
                try
                {
                    await process.KillAsync(E2EDefaults.CleanupTimeout, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Best effort: the next process is still ended, and the library still released.
                }
            }
        }
        finally
        {
            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The visible top-level windows of a process with a non-empty box, the one the process calls main first, then the largest.</summary>
    private IReadOnlyList<WindowInfo> Windows(int processId)
    {
        var main = _system.GetProcessById(processId)?.MainWindowHandle ?? IntPtr.Zero;
        var windows = new List<WindowInfo>();
        foreach (var (hwnd, pid, title) in _automation.FindWindowsByPid(processId))
        {
            if (!IsWindowVisible(hwnd) || !_automation.TryGetWindowRect((long)hwnd, out var rect))
            {
                continue;
            }

            var bounds = new Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            if (
                bounds.Width <= 0
                || bounds.Height <= 0
                || IgnoredWindowClasses.Contains(_system.GetWindowClassName((long)hwnd), StringComparer.Ordinal)
            )
            {
                continue;
            }

            windows.Add(
                new WindowInfo((long)hwnd, pid, title ?? "", bounds, ScaleOf(hwnd), (long)GetWindow(hwnd, GwOwner))
            );
        }

        return
        [
            .. windows
                .OrderBy(window => window.Handle == (long)main ? 0 : 1)
                .ThenByDescending(window => window.Bounds.Width * window.Bounds.Height),
        ];
    }

    /// <summary>
    /// The library lists elements flat, in document order, each with its depth. This nests them: an element's parent is the nearest
    /// element before it one level up. An element without a depth is a top-level one whose <c>Children</c> the library nested itself,
    /// and those are attached as they come. One top-level element is the root; several (or none) are put under a root that stands
    /// for the window.
    /// </summary>
    private (UiElement Root, Dictionary<UiElement, List<UiElement>> Children) Nest(
        UiElement[] elements,
        long windowHandle
    )
    {
        var children = new Dictionary<UiElement, List<UiElement>>(ReferenceEqualityComparer.Instance);
        var tops = new List<UiElement>();
        var stack = new List<UiElement>();
        foreach (var element in elements)
        {
            var depth = element.Depth ?? 0;
            while (stack.Count > depth)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (stack.Count == 0)
            {
                tops.Add(element);
            }
            else
            {
                Add(children, stack[^1], element);
            }

            stack.Add(element);
            Attach(children, element);
        }

        if (tops.Count == 1)
        {
            return (tops[0], children);
        }

        var root = new UiElement
        {
            Type = "Window",
            Name = _system.GetWindowText(windowHandle),
            IsEnabled = true,
            WindowHandle = windowHandle,
        };
        if (_automation.TryGetWindowRect(windowHandle, out var rect))
        {
            root.X = rect.Left;
            root.Y = rect.Top;
            root.Width = rect.Right - rect.Left;
            root.Height = rect.Bottom - rect.Top;
        }

        children[root] = tops;
        return (root, children);
    }

    /// <summary>Adds the children the library nested under <paramref name="element"/> itself, at every level.</summary>
    private static void Attach(Dictionary<UiElement, List<UiElement>> children, UiElement element)
    {
        foreach (var nested in element.Children ?? [])
        {
            Add(children, element, nested);
            Attach(children, nested);
        }
    }

    private static void Add(Dictionary<UiElement, List<UiElement>> children, UiElement parent, UiElement child)
    {
        if (!children.TryGetValue(parent, out var list))
        {
            list = [];
            children[parent] = list;
        }

        list.Add(child);
    }

    /// <summary>The control types that are one of a set of which one is selected; the selected one is read from its selection item pattern.</summary>
    private static readonly string[] SelectionTypes = ["RadioButton", "TabItem", "ListItem", "DataItem", "TreeItem"];

    private async Task<Dictionary<UiElement, bool>> ReadSelectionAsync(
        UiTarget target,
        UiElement root,
        Dictionary<UiElement, List<UiElement>> children,
        CancellationToken cancellationToken
    )
    {
        var selection = new Dictionary<UiElement, bool>();
        var pending = new Stack<UiElement>();
        pending.Push(root);
        while (pending.TryPop(out var element))
        {
            if (SelectionTypes.Contains(element.Type, StringComparer.Ordinal))
            {
                try
                {
                    var properties = await _automation
                        .GetPropertiesAsync(target, element, "IsSelected", cancellationToken)
                        .ConfigureAwait(false);
                    if (
                        properties.TryGetValue("IsSelected", out var value)
                        && bool.TryParse(
                            Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                            out var selected
                        )
                    )
                    {
                        selection[element] = selected;
                    }
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    // An element that vanished or has no selection item pattern is not selected as far as the tree can say.
                }
            }

            if (children.TryGetValue(element, out var nested))
            {
                foreach (var child in nested)
                {
                    pending.Push(child);
                }
            }
        }

        return selection;
    }

    /// <summary>
    /// One element as the projection reads it, collected under its handle into <paramref name="read"/>. The library reads no password
    /// flag, so a Win32 or Windows Forms edit counts as one by its window's <c>ES_PASSWORD</c> style (<see cref="PasswordEdits"/>); the
    /// projection goes by the framework class for the rest.
    /// </summary>
    private RawElement ToRaw(
        UiElement element,
        Dictionary<UiElement, List<UiElement>> children,
        UiTarget target,
        Dictionary<string, (UiElement, UiTarget)> read,
        Dictionary<UiElement, bool> selection,
        bool isRoot,
        bool takesInput = true,
        WindowFacts? facts = null
    )
    {
        if (
            !isRoot
            && element.Type == "Window"
            && element.Name is { Length: > 0 }
            && HostOf(element, facts?.Others) is { } host
        )
        {
            takesInput = IsWindowEnabled((IntPtr)host);
        }

        var handle = HandleOf(element);
        read[handle] = (element, target);
        var nested = children.TryGetValue(element, out var list) ? list : [];
        return new RawElement
        {
            Handle = handle,
            Type = element.Type,
            Name = element.Name,
            AutomationId = element.AutomationId,
            ClassName = element.ClassName,
            IsEnabled = element.IsEnabled && takesInput,
            TakesInput = takesInput,
            IsOffscreen = element.IsOffscreen && !isRoot,
            Bounds =
                element.Width > 0 && element.Height > 0
                    ? new Rect(element.X, element.Y, element.Width, element.Height)
                    : null,
            Value = element.Value,
            ToggleState = element.ToggleState,
            IsSelected = selection.TryGetValue(element, out var selected) ? selected : null,
            ExpandState = element.ExpandState,
            ScrollDir = element.ScrollDir,
            IsInvokable = element.IsInvokable,
            IsPassword =
                element.Type == "Edit" && facts is not null && IsPasswordEdit(element, facts.PasswordEdits)
                    ? true
                    : null,
            HasMoreChildren = element.HasMoreChildren,
            Children =
            [
                .. nested.Select(child =>
                    ToRaw(child, children, target, read, selection, isRoot: false, takesInput, facts)
                ),
            ],
        };
    }

    /// <summary>What the walk of one window reads of the windows around it: the other windows of its process, and the boxes of its password edits.</summary>
    private sealed record WindowFacts(IReadOnlyList<WindowInfo> Others, IReadOnlyList<Rect> PasswordEdits);

    /// <summary>
    /// The screen boxes of the Win32 and Windows Forms edit controls inside <paramref name="windowHandle"/> that hide their text
    /// (<c>ES_PASSWORD</c>). UI Automation reads such a control's box from its window, so an edit element with the same box is that control.
    /// </summary>
    private List<Rect> PasswordEdits(long windowHandle)
    {
        var boxes = new List<Rect>();
        var pending = new Stack<IntPtr>();
        pending.Push(GetWindow((IntPtr)windowHandle, GwChild));
        while (pending.Count > 0)
        {
            for (var child = pending.Pop(); child != IntPtr.Zero; child = GetWindow(child, GwHwndNext))
            {
                pending.Push(GetWindow(child, GwChild));
                if (
                    (GetWindowLongPtrW(child, GwlStyle) & EsPassword) != 0
                    && (_system.GetWindowClassName((long)child) ?? "").Contains(
                        "EDIT",
                        StringComparison.OrdinalIgnoreCase
                    )
                    && GetWindowRect(child, out var rect)
                )
                {
                    boxes.Add(new Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
                }
            }
        }

        return boxes;
    }

    private static bool IsPasswordEdit(UiElement element, IReadOnlyList<Rect> boxes) =>
        boxes.Any(box =>
            Math.Abs(box.X - element.X) <= 1
            && Math.Abs(box.Y - element.Y) <= 1
            && Math.Abs(box.Width - element.Width) <= 1
            && Math.Abs(box.Height - element.Height) <= 1
        );

    /// <summary>
    /// The top-level window of the process a nested window element stands for: the one of its title, nearest its box. Null when none
    /// is, and the element keeps the input state of the window it sits in.
    /// </summary>
    private static long? HostOf(UiElement element, IReadOnlyList<WindowInfo>? others) =>
        others
            ?.Where(window => string.Equals(window.Title, element.Name, StringComparison.Ordinal))
            .OrderBy(window => Math.Abs(window.Bounds.X - element.X) + Math.Abs(window.Bounds.Y - element.Y))
            .Select(window => (long?)window.Handle)
            .FirstOrDefault();

    /// <summary>The element's selector slug, which the library computes from its runtime id or unique automation id; an element without one gets a key of this driver's.</summary>
    /// <summary>
    /// The handle the newest observation of <paramref name="windowHandle"/> gave the element the library reports as focused. The library
    /// derives a slug from the properties it read, and a focus query reads fewer of them than an inspection, so the two slugs of one
    /// element can differ; the element is matched by what identifies it instead.
    /// </summary>
    private string ObservedHandleOf(long windowHandle, UiElement focused)
    {
        lock (_lock)
        {
            if (_elements.TryGetValue(windowHandle, out var read))
            {
                // Two controls under different parents can share a type, name, and automation id: the box tells them apart, and an
                // ambiguous match names no element.
                var matches = read.Where(pair => SameElement(pair.Value.Element, focused)).ToList();
                if (matches.Count > 1)
                {
                    matches =
                    [
                        .. matches.Where(pair =>
                            pair.Value.Element.X == focused.X
                            && pair.Value.Element.Y == focused.Y
                            && pair.Value.Element.Width == focused.Width
                            && pair.Value.Element.Height == focused.Height
                        ),
                    ];
                }

                if (matches.Count == 1)
                {
                    return matches[0].Key;
                }
            }
        }

        return HandleOf(focused);
    }

    private static bool SameElement(UiElement left, UiElement right) =>
        left.Type == right.Type
        && left.Name == right.Name
        && (
            string.IsNullOrEmpty(left.AutomationId)
                ? string.IsNullOrEmpty(right.AutomationId)
                    && left.X == right.X
                    && left.Y == right.Y
                    && left.Width == right.Width
                    && left.Height == right.Height
                : left.AutomationId == right.AutomationId
        );

    private string HandleOf(UiElement element)
    {
        if (element.Selector is { Length: > 0 } selector)
        {
            return selector;
        }

        if (element.Id is { Length: > 0 } id)
        {
            return id;
        }

        return $"uia-{Interlocked.Increment(ref _anonymous)}";
    }

    /// <summary>
    /// Keeps the elements one inspection read as the window's current ones, in place of the previous inspection's. A handle from an
    /// older observation still resolves while the element is in the newest read, since the slug is stable; one that is not has
    /// vanished. The windows inspected longest ago are forgotten first.
    /// </summary>
    private void Remember(long windowHandle, Dictionary<string, (UiElement, UiTarget)> read)
    {
        lock (_lock)
        {
            _elements.Remove(windowHandle);
            _elements[windowHandle] = read;
            while (_elements.Count > MaxWindows)
            {
                _elements.RemoveAt(0);
            }
        }
    }

    private (UiElement Element, UiTarget Target) Lookup(string handle)
    {
        lock (_lock)
        {
            // The newest window first: a slug names one element, but a popup can repeat a window's automation ids.
            foreach (var window in _elements.Values.Reverse())
            {
                if (window.TryGetValue(handle, out var entry))
                {
                    return entry;
                }
            }

            throw new WindowDriverException(
                DriverFault.ElementVanished,
                $"element {handle} is not part of the newest observation"
            );
        }
    }

    private static UiInvokeAction ToAction(InvokeKind kind) =>
        kind switch
        {
            InvokeKind.Invoke => UiInvokeAction.Invoke,
            InvokeKind.Select => UiInvokeAction.Select,
            InvokeKind.Toggle => UiInvokeAction.Toggle,
            InvokeKind.ToggleOn => UiInvokeAction.ToggleOn,
            InvokeKind.ToggleOff => UiInvokeAction.ToggleOff,
            InvokeKind.Expand => UiInvokeAction.Expand,
            InvokeKind.Collapse => UiInvokeAction.Collapse,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown invoke kind."),
        };

    /// <summary>A library failure as the engine classifies it.</summary>
    private static Exception Translate(Exception cause) =>
        cause switch
        {
            OperationCanceledException or WindowDriverException => cause,
            UiElementNotFoundException => new WindowDriverException(DriverFault.ElementVanished, cause.Message, cause),
            UiAmbiguousSelectorException => new WindowDriverException(DriverFault.Ambiguous, cause.Message, cause),
            UiElementOffscreenException => new WindowDriverException(DriverFault.Offscreen, cause.Message, cause),
            AppNotFoundException => new WindowDriverException(DriverFault.AppNotFound, cause.Message, cause),
            ForegroundLostException => new WindowDriverException(DriverFault.ForegroundLost, cause.Message, cause),
            UiValueSetException => new WindowDriverException(DriverFault.ValueRejected, cause.Message, cause),
            COMException com when (uint)com.HResult is 0x80040201 or 0x80131509 => new WindowDriverException(
                DriverFault.ElementVanished,
                cause.Message,
                cause
            ),
            _ => new WindowDriverException(DriverFault.Other, cause.Message, cause),
        };

    /// <summary>
    /// One library call under the caller's token: it runs on a worker thread, since the library makes blocking COM calls and
    /// input injection must not sit on the harness's thread, and its failure comes back classified.
    /// </summary>
    private static async Task<T> Run<T>(Func<T> work, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await Task.Run(work, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Translate(cause);
        }
    }

    private static async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Translate(cause);
        }
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>Physical pixels per device-independent pixel of the monitor the window is on.</summary>
    private static double ScaleOf(IntPtr hwnd)
    {
        var dpi = GetDpiForWindow(hwnd);
        return dpi > 0 ? dpi / 96.0 : 1;
    }

    /// <summary>
    /// The window a control is, when it is one of its own (a Win32 or Windows Forms control), else zero: a WinUI or WPF control draws inside
    /// its top-level window. Upstream's <c>Element::native_window</c> (<c>win/uia.rs</c>) reads UI Automation's native window handle, which the
    /// library does not expose; UI Automation reads such a control's box from its window, so the visible child window of the same box is
    /// that control, the innermost when a container shares it.
    /// </summary>
    private static IntPtr NativeWindowOf(UiElement element, UiTarget target)
    {
        var top = (IntPtr)(long)target.WindowHandle;
        if (top == IntPtr.Zero || element.Width <= 0 || element.Height <= 0)
        {
            return IntPtr.Zero;
        }

        var found = IntPtr.Zero;
        var pending = new Stack<IntPtr>();
        pending.Push(GetWindow(top, GwChild));
        while (pending.Count > 0)
        {
            for (var child = pending.Pop(); child != IntPtr.Zero; child = GetWindow(child, GwHwndNext))
            {
                if (!IsWindowVisible(child))
                {
                    continue;
                }

                if (
                    GetWindowRect(child, out var rect)
                    && Math.Abs(rect.Left - element.X) <= 1
                    && Math.Abs(rect.Top - element.Y) <= 1
                    && Math.Abs(rect.Right - rect.Left - element.Width) <= 1
                    && Math.Abs(rect.Bottom - rect.Top - element.Height) <= 1
                )
                {
                    // A child of a match with the same box is the control; a container around it is not.
                    found = child;
                }

                pending.Push(GetWindow(child, GwChild));
            }
        }

        return found;
    }

    /// <summary>
    /// Runs a focus or activation call (<c>SetFocus</c>, <c>SetActiveWindow</c>) on a window of another app as that app's own thread would,
    /// without making its window the foreground one: a thread of its own shares the app's input state for the call (<c>AttachThreadInput</c>),
    /// so the window becomes the active one of its app, and the foreground window and the keyboard stay where they were. A window its app
    /// never activated is the exception: Windows raises it and can make it the foreground one (#3403). The call waits
    /// for the app, so it is not made for an app Windows reads as hung, and is waited for no longer than <see cref="InvokeWait"/>. False when
    /// the app's input state cannot be shared (an app that runs as administrator refuses it), and nothing was sent. Upstream's <c>in_app</c>.
    /// </summary>
    private static bool InApp(IntPtr hwnd, string what, Action<IntPtr> call)
    {
        var theirs = GetWindowThreadProcessId(hwnd, out _);
        if (theirs == 0)
        {
            return false;
        }

        if (IsHungAppWindow(hwnd))
        {
            throw new WindowDriverException(DriverFault.Other, $"{what}: the app is not responding");
        }

        var attached = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                // A thread needs a message queue to share input state; peeking at it makes one.
                PeekMessageW(out _, IntPtr.Zero, 0, 0, PmNoRemove);
                var ours = GetCurrentThreadId();
                if (!AttachThreadInput(ours, theirs, true))
                {
                    attached.TrySetResult(false);
                    return;
                }

                try
                {
                    call(hwnd);
                }
                finally
                {
                    AttachThreadInput(ours, theirs, false);
                }

                attached.TrySetResult(true);
            }
            catch (Exception cause)
            {
                attached.TrySetException(cause);
            }
        })
        {
            IsBackground = true,
            Name = "E2E.WinApp in-app focus",
        };
        thread.Start();
        if (!attached.Task.Wait(InvokeWait))
        {
            // The call may yet reach the app: the helper thread stays attached until the app answers.
            throw new WindowDriverException(
                DriverFault.Other,
                $"{what}: the app did not answer the focus change in time"
            );
        }

        return attached.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Whether a control that is a window of its own holds its app's keyboard focus: its thread's focus is that window or one inside it (an
    /// editable combo box's field), which Windows keeps while the app is in the background. Upstream's <c>holds_focus</c>.
    /// </summary>
    private static bool HoldsFocus(IntPtr hwnd)
    {
        var focus = FocusWindowOf(hwnd);
        return focus != IntPtr.Zero && (focus == hwnd || IsChild(hwnd, focus));
    }

    /// <summary>The active window of the thread that owns <paramref name="window"/>: the one its app opens a menu from. Upstream's <c>window_list::active_window</c>.</summary>
    private static IntPtr ActiveWindowOf(IntPtr window) => ThreadInfoOf(window) is { } info ? info.Active : IntPtr.Zero;

    /// <summary>
    /// The control of the thread that owns <paramref name="window"/> that holds its keyboard focus, which Windows keeps while its app is in the
    /// background. Upstream's <c>window_list::focus_window</c>.
    /// </summary>
    private static IntPtr FocusWindowOf(IntPtr window) => ThreadInfoOf(window) is { } info ? info.Focus : IntPtr.Zero;

    private static GuiThreadInfo? ThreadInfoOf(IntPtr window)
    {
        var thread = GetWindowThreadProcessId(window, out _);
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return thread != 0 && GetGUIThreadInfo(thread, ref info) ? info : null;
    }

    /// <summary>Waits up to <see cref="ForegroundGrace"/> for a condition, since the app answers a focus change in its own time. Upstream's <c>until</c>.</summary>
    private static bool Until(Func<bool> condition)
    {
        var deadline = Environment.TickCount64 + (long)ForegroundGrace.TotalMilliseconds;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }

            Thread.Sleep(ForegroundPoll);
        }

        return true;
    }

    /// <summary>Waits up to <see cref="ForegroundGrace"/> for the foreground to be this window, since the change lags the request.</summary>
    private static bool AwaitForeground(IntPtr hwnd)
    {
        var deadline = Environment.TickCount64 + (long)ForegroundGrace.TotalMilliseconds;
        while (true)
        {
            if (IsForeground(hwnd))
            {
                return true;
            }

            if (Environment.TickCount64 >= deadline)
            {
                return false;
            }

            Thread.Sleep(ForegroundPoll);
        }
    }

    /// <summary>
    /// Whether the foreground window is this one or its root, as the library's own injection guard reads it, or another window of
    /// the same process: a popup or a dialog the app owns takes the app's input, not another app's.
    /// </summary>
    private static bool IsForeground(IntPtr hwnd)
    {
        if (ForegroundGuard.ForegroundBelongsTo((long)hwnd))
        {
            return true;
        }

        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        GetWindowThreadProcessId(hwnd, out var wanted);
        GetWindowThreadProcessId(foreground, out var actual);
        return wanted != 0 && wanted == actual;
    }

    private const uint WmClose = 0x0010;
    private const uint WmContextMenu = 0x007B;
    private const uint EmSetSel = 0x00B1;
    private const uint WmSetText = 0x000C;
    private const nint EsReadOnly = 0x0800;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint PmNoRemove = 0x0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public IntPtr Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint Size;
        public uint Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr MenuOwner;
        public IntPtr MoveSize;
        public IntPtr Caret;
        public NativeRect CaretRect;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(
        out NativeMessage message,
        IntPtr hwnd,
        uint filterMin,
        uint filterMax,
        uint remove
    );

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetFocus(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetActiveWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsHungAppWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsChild(IntPtr parent, IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint SendMessageTimeoutText(
        IntPtr hwnd,
        uint message,
        nuint wParam,
        string lParam,
        uint flags,
        uint timeout,
        out nuint result
    );

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageTimeoutW(
        IntPtr hwnd,
        uint message,
        nuint wParam,
        nint lParam,
        uint flags,
        uint timeout,
        out nuint result
    );

    private const int SwRestore = 9;
    private const int SwMinimize = 6;
    private const int SwMaximize = 3;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(IntPtr hwnd);

    private const uint GwHwndNext = 2;
    private const uint GwChild = 5;
    private const int GwlStyle = -16;
    private const nint EsPassword = 0x0020;

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hwnd, uint command);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(IntPtr hwnd, int index);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    // The library's window box is the top-level window's frame; a child control's box is its own window rectangle.
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachThreadInput(
        uint attach,
        uint attachTo,
        [MarshalAs(UnmanagedType.Bool)] bool attaching
    );

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BringWindowToTop(IntPtr hwnd);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr hwnd, int command);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(
        IntPtr hwnd,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags
    );
}
