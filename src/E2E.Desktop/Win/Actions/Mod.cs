// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>An action on a ref, in the macOS driver's vocabulary. Rust's <c>actions::Action</c>; named apart here because <c>Action</c> is a delegate type in .NET.</summary>
internal abstract record DriverAction
{
    public sealed record Click : DriverAction;

    public sealed record DoubleClick : DriverAction;

    public sealed record RightClick : DriverAction;

    public sealed record Focus : DriverAction;

    public sealed record Clear : DriverAction;

    public sealed record Check(bool Wanted) : DriverAction;

    public sealed record ScrollTo : DriverAction;

    public sealed record Hover : DriverAction;

    public sealed record SetValue(string Text) : DriverAction;

    public sealed record SelectAll : DriverAction;

    public sealed record Select(string Label) : DriverAction;

    public sealed record Scroll(string Direction, double Pages) : DriverAction;

    public sealed record Type(string Text, bool Physical) : DriverAction;
}

/// <summary>
/// The actions a ref takes, through UI Automation's control patterns: a press is <c>Invoke</c>, a check box <c>Toggle</c>, a list
/// item <c>SelectionItem</c>, a field <c>Value</c>. Keys and text go to the control's window as posted messages, or with physical
/// input through the real keyboard; a point takes the real pointer. Every action states whether a failure sent anything
/// (<see cref="Delivery"/>). Rust's <c>win/actions/mod.rs</c>, with <c>pointer</c> and <c>select</c> in the partial files beside it.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class Actions
{
    /// <summary>How long an <c>Invoke</c> is waited for before it counts as delivered: a press that opens a modal dialog does not answer until the dialog closes.</summary>
    private static readonly TimeSpan s_invokeWait = TimeSpan.FromMilliseconds(1_500);

    /// <summary>How long an action's effect is watched for, at most.</summary>
    private static readonly TimeSpan s_effectWait = TimeSpan.FromMilliseconds(1_500);

    /// <summary>How often it is looked for.</summary>
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(30);

    /// <summary>How long before the deadline a wait that ends in a refusal gives up: the engine cuts the call off at that same deadline, and a refusal that came after it would read as input that may have reached the app.</summary>
    private static readonly TimeSpan s_answerMargin = TimeSpan.FromMilliseconds(200);

    /// <summary>How long an app that took input is given to answer a message, to tell a modal dialog from a stuck handler.</summary>
    private const uint AnswerWaitMs = 300;

    /// <summary>How long an app is given to answer a message sent to it.</summary>
    private const uint IdleWaitMs = 1_000;

    /// <summary>One action's run: its cancel mark and deadline, which every input it sends checks first, and the window that must take input before the first one goes.</summary>
    private sealed class Guard(uint? inputId, Instant deadline) : IDisposable
    {
        private (nint Window, string Gone)? _input;

        public Runs.TypingRun Run { get; } = Runs.TypingRun.Start(inputId);

        public Instant Deadline { get; } = deadline;

        /// <summary>Makes the first input of the run wait for <paramref name="window"/> to take it (<see cref="WindowList.TakesInput"/>); <paramref name="gone"/> is the code for a window that closes while it waits.</summary>
        public void NeedsInput(nint window, string gone) => _input = (window, gone);

        /// <summary>
        /// Fails, sending nothing, as <see cref="Live"/> does. Before the run's first input, it waits within the run's budget for
        /// the window to take input, as an actionability wait does, and refuses the action if it never does: input posted to a
        /// control in a window a dialog has disabled would still reach the app.
        /// </summary>
        public void Go(string what)
        {
            if (_input is var (window, gone))
            {
                _input = null;
                var refuseAt = Deadline.CheckedSub(s_answerMargin) ?? Deadline;
                while (!WindowList.TakesInput(window))
                {
                    if (!Native.IsWindow(window))
                    {
                        throw Failure.Refused(gone, $"{what}: the window closed");
                    }

                    if (Instant.Now + s_poll >= refuseAt)
                    {
                        throw Failure.Refused(
                            Codes.ActionFailed,
                            $"{what}: the window is disabled, as it is while a dialog is open over it"
                        );
                    }

                    Live(what);
                    Thread.Sleep(s_poll);
                }
            }

            Live(what);
        }

        /// <summary>Fails, sending nothing, once the caller cancelled or the deadline passed.</summary>
        public void Live(string what)
        {
            if (Run.Cancelled())
            {
                throw Failure.Refused(Codes.Timeout, $"{what}: the action was cancelled before its input was sent");
            }

            if (Instant.Now >= Deadline)
            {
                throw Failure.Refused(Codes.Timeout, $"{what}: the action's time ran out before its input was sent");
            }
        }

        public void Dispose() => Run.Dispose();
    }

    /// <summary>Polls <paramref name="check"/> until it holds, <see cref="s_effectWait"/> passes, or the deadline does.</summary>
    private static bool Until(Instant deadline, Func<bool> check)
    {
        var end = Instant.Min(Instant.Now + s_effectWait, deadline);
        while (true)
        {
            if (check())
            {
                return true;
            }

            if (Instant.Now + s_poll >= end)
            {
                return check();
            }

            Thread.Sleep(s_poll);
        }
    }

    /// <summary>The value a read answers, or <paramref name="fallback"/> when the call failed.</summary>
    private static T Or<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (ComError)
        {
            return fallback;
        }
    }

    /// <summary>Makes a call whose outcome is not looked at.</summary>
    private static void Ignore(Action call)
    {
        try
        {
            call();
        }
        catch (ComError)
        {
            // The action's own outcome is what counts.
        }
    }

    /// <summary>Makes a call that may have reached the app (<see cref="Uia.Failed"/>).</summary>
    private static void Sent(Action call, string what)
    {
        try
        {
            call();
        }
        catch (ComError error)
        {
            throw Uia.Failed(error, what);
        }
    }

    /// <summary>A read that sent nothing (<see cref="Uia.Refused"/>).</summary>
    private static T Asked<T>(Func<T> read, string what)
    {
        try
        {
            return read();
        }
        catch (ComError error)
        {
            throw Uia.Refused(error, what);
        }
    }

    /// <summary>The entry a ref names, while its element still stands for a control.</summary>
    private static Entry Resolve(string reference)
    {
        var entry = E2E.Desktop.Refs.Get<Entry>(reference)
            ?? throw Failure.Refused(Codes.StaleRef, $"{reference} is not a ref of a snapshot this driver still holds");
        if (entry.Element.Alive() is { } code)
        {
            throw Uia.Gone(code)
                ? Failure.Refused(Codes.StaleRef, $"{reference}: the element no longer exists")
                : Failure
                    .Refused(Codes.AppUnresponsive, $"{reference}: the app did not answer")
                    .WithDetails(Failure.Retryable);
        }

        return entry;
    }

    // A control pattern of an element, or null when it does not offer it.
    private static InvokePattern? Invoke(Element element) =>
        element.Pattern(UiaIds.InvokePatternId, UiaIds.Invoke, static found => new InvokePattern(found));

    private static TogglePattern? Toggle(Element element) =>
        element.Pattern(UiaIds.TogglePatternId, UiaIds.Toggle, static found => new TogglePattern(found));

    private static SelectionItemPattern? SelectionItem(Element element) =>
        element.Pattern(UiaIds.SelectionItemPatternId, UiaIds.SelectionItem, static found => new SelectionItemPattern(
            found
        ));

    private static ExpandCollapsePattern? ExpandCollapse(Element element) =>
        element.Pattern(
            UiaIds.ExpandCollapsePatternId,
            UiaIds.ExpandCollapse,
            static found => new ExpandCollapsePattern(found)
        );

    private static ValuePattern? ValueOf(Element element) =>
        element.Pattern(UiaIds.ValuePatternId, UiaIds.Value, static found => new ValuePattern(found));

    private static LegacyAccessiblePattern? Legacy(Element element) =>
        element.Pattern(
            UiaIds.LegacyAccessiblePatternId,
            UiaIds.LegacyAccessible,
            static found => new LegacyAccessiblePattern(found)
        );

    private static bool Enabled(Element element) => Or(element.CurrentIsEnabled, true);

    private static Rect? Bounds(Element element)
    {
        try
        {
            var rect = WindowList.FromRect(element.CurrentBoundingRectangle());
            return rect is { Width: > 0.0, Height: > 0.0 } ? rect : null;
        }
        catch (ComError)
        {
            return null;
        }
    }

    /// <summary>Fails, sending nothing, for a disabled control.</summary>
    private static void RequireEnabled(Element element, string what)
    {
        if (!Enabled(element))
        {
            throw Failure.Refused(Codes.ActionFailed, $"{what}: the control is disabled");
        }
    }

    /// <summary>Runs one action on the element <paramref name="reference"/> names.</summary>
    public static void Act(string reference, DriverAction action, uint? inputId, Instant deadline)
    {
        using var guard = new Guard(inputId, deadline);
        var entry = Resolve(reference);
        // A hover or a scroll presses nothing, so it goes to a window that takes no input too, as on macOS.
        if (action is not (DriverAction.Hover or DriverAction.ScrollTo or DriverAction.Scroll))
        {
            guard.NeedsInput(entry.Host, Codes.StaleRef);
        }

        var element = entry.Element;
        switch (action)
        {
            case DriverAction.Click:
                Click(entry, guard);
                break;
            case DriverAction.DoubleClick:
                PointerOn(entry, Pointer.DoubleTap, guard);
                break;
            case DriverAction.Hover:
                PointerOn(entry, Pointer.Hover, guard);
                break;
            case DriverAction.RightClick:
                RightClick(entry, guard);
                break;
            case DriverAction.Focus:
                RequireEnabled(element, "focus");
                Focus(element, guard, "focus");
                break;
            case DriverAction.Clear:
                SetText(element, string.Empty, guard, "clear");
                break;
            case DriverAction.SetValue set:
                SetValue(element, set.Text, guard);
                break;
            case DriverAction.Check check:
                Check(element, check.Wanted, guard);
                break;
            case DriverAction.ScrollTo:
                var scroll = element.Pattern(
                    UiaIds.ScrollItemPatternId,
                    UiaIds.ScrollItem,
                    static found => new ScrollItemPattern(found)
                ) ?? throw Failure.Refused(Codes.ActionNotSupported, "the element cannot be scrolled into view");
                guard.Go("scroll into view");
                Sent(scroll.ScrollIntoView, "scroll into view");
                break;
            case DriverAction.SelectAll:
                SelectAll(element, guard);
                break;
            case DriverAction.Select select:
                Select(element, select.Label, guard);
                break;
            case DriverAction.Scroll scrolled:
                Scroll(element, scrolled.Direction, scrolled.Pages, guard);
                break;
            case DriverAction.Type type:
                TypeInto(entry, type.Text, type.Physical, guard);
                break;
        }
    }

    /// <summary>
    /// Gives a control the keyboard focus and waits until it holds it. A control that is a window of its own takes its thread's
    /// focus in place (<see cref="InApp"/>), which leaves its window behind the one in front; any other, or one whose app refuses
    /// that, goes through UI Automation's <c>SetFocus</c>. Either answers before the app has moved its focus, and a window
    /// activated first puts the focus back on the control it last had (Windows Forms' active control), so a read right after it
    /// can find the focus anywhere.
    /// </summary>
    private static void Focus(Element element, Guard guard, string what)
    {
        if (HoldsFocus(element))
        {
            return;
        }

        guard.Go(what);
        var moved =
            element.NativeWindow() is { } window
            && InApp(window, guard.Deadline, what, static window => _ = Native.SetFocus(window));
        if (!moved)
        {
            Sent(element.SetFocus, what);
        }

        if (!Until(guard.Deadline, () => HoldsFocus(element)))
        {
            throw Failure.Unconfirmed(Codes.ActionFailed, $"{what}: the control did not take the keyboard focus");
        }
    }

    /// <summary>
    /// Runs a focus or activation call (<c>SetFocus</c>, <c>SetActiveWindow</c>) on a window of another app as that app's own
    /// thread would, without making its window the foreground one. UI Automation's <c>SetFocus</c> brings the control's window to
    /// the front first, which takes the foreground window and the keyboard from the app the user has in front. Windows' focus and
    /// activation calls act on the calling thread's input state only, so a thread of its own shares the app's input state for the
    /// call (<c>AttachThreadInput</c>): the window becomes the active one of its app, and the foreground window and the keyboard
    /// stay where they were. A window its app never activated is the exception: Windows raises it and can make it the foreground one
    /// (#3403). The call waits for the app to handle its focus messages, which an app that stopped responding never
    /// does, so it is not made for an app Windows reads as hung, and is waited for as long as a press is (<see cref="s_invokeWait"/>,
    /// <see cref="Hang.Bounded"/>). A call still running then may yet reach the app: it fails as unresponsive and delivered, and the
    /// helper thread stays attached until the app answers, the only one for that app. False when the app's input state cannot be
    /// shared (an app that runs as administrator refuses it), and nothing was sent.
    /// </summary>
    private static bool InApp(nint window, Instant deadline, string what, Action<nint> call)
    {
        var theirs = WindowList.OwnerThread(window);
        if (theirs == 0)
        {
            return false;
        }

        if (Hang.Hung(window))
        {
            throw Hang.Unresponsive($"{what}: the app is not responding");
        }

        var wait = TimeSpan.FromTicks(Math.Min(s_invokeWait.Ticks, deadline.Remaining.Ticks));
        var attached = Hang.Bounded(Kind.Focus, (nint)theirs, wait, () =>
        {
            // A thread needs a message queue to share input state; peeking at it makes one.
            var message = default(Message);
            _ = Native.PeekMessage(&message, 0, 0, 0, 0);
            var ours = Native.GetCurrentThreadId();
            if (!Native.AttachThreadInput(ours, theirs, true))
            {
                return false;
            }

            call(window);
            _ = Native.AttachThreadInput(ours, theirs, false);
            return true;
        });
        return attached switch
        {
            Bounded<bool>.Done done => done.Answer,
            Bounded<bool>.Busy => throw Hang.Unresponsive(
                $"{what}: the app has not yet answered an earlier focus change"
            ),
            _ => throw Hang.Unresponsive($"{what}: the app did not answer the focus change in time").Delivered(),
        };
    }

    /// <summary>
    /// Whether UI Automation serves an element through one of its own proxies, which run in this process: the MSAA proxy over a
    /// Windows Forms control on .NET Framework, or a proxy for a Win32 control. Their patterns bring the control's window to the
    /// front before they act (Windows then reports the control itself as the foreground window), so an action on such a control
    /// goes another way where one acts in place.
    /// </summary>
    private static bool Proxied(Element element)
    {
        try
        {
            return MainProviderIsProxy(element.CurrentProviderDescription());
        }
        catch (ComError)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a provider description names one of UI Automation's own proxies as the element's main provider. The description
    /// names each provider with its module, as in <c>Main:Nested [pid:4872,providerId:0x11D02D2 Main(parent link):Microsoft: MSAA
    /// Proxy (unmanaged:UIAutomationCore.DLL)]; Hwnd(parent link):Microsoft: HWND Proxy (unmanaged:uiautomationcore.dll)</c>: the
    /// first module after <c>Main</c> is the main provider's.
    /// </summary>
    internal static bool MainProviderIsProxy(string description)
    {
        var main = description.IndexOf("main", StringComparison.OrdinalIgnoreCase);
        if (main < 0)
        {
            return false;
        }

        for (var at = description.IndexOf('(', main); at >= 0; at = description.IndexOf('(', at + 1))
        {
            var module = description.AsSpan(at);
            if (
                module.StartsWith("(unmanaged:", StringComparison.OrdinalIgnoreCase)
                || module.StartsWith("(managed:", StringComparison.OrdinalIgnoreCase)
            )
            {
                return module.StartsWith("(unmanaged:uiautomationcore.dll)", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    /// <summary>The <c>IAccessible</c> of a control served by UI Automation's proxies, when it has a default action: what a press does.</summary>
    private static LegacyAccessiblePattern? DefaultAction(Element element) =>
        Proxied(element) && Legacy(element) is { } legacy && Or(legacy.CurrentDefaultAction, string.Empty).Length > 0
            ? legacy
            : null;

    /// <summary>What the thread of a detached press did.</summary>
    private abstract record Detached
    {
        /// <summary>The control's pattern could not be read, and nothing was sent.</summary>
        public sealed record Unread(ComError Error) : Detached;

        /// <summary>The run was cancelled, or its time ran out, before the press was sent.</summary>
        public sealed record Held(Failure Failure) : Detached;

        /// <summary>The press was sent, with its answer: null for one that succeeded.</summary>
        public sealed record Answered(ComError? Error) : Detached;

        /// <summary>The caller stopped waiting before the press was sent, so it was not.</summary>
        public sealed record TakenBack : Detached;
    }

    /// <summary>
    /// Runs a press on a thread of its own: <paramref name="read"/> gets the control's pattern there, and <paramref name="write"/>
    /// sends the press, once the run is checked again right before it (still not cancelled, its deadline not passed, its caller
    /// still waiting). The press is waited for up to <see cref="s_invokeWait"/>. One still running then has reached the app: a
    /// press that opened a modal dialog answers only once the dialog closes, and the app goes on answering messages meanwhile, so
    /// it counts as done, as it does on macOS; an app that answers nothing more may be stuck in the press's handler, so the press
    /// is unconfirmed (<see cref="Settled"/>). A wait that ends before the press was sent takes it back, so it never goes after its
    /// caller moved on.
    /// </summary>
    private static void Pressed<TPattern>(nint window, Guard guard, Func<TPattern> read, Action<TPattern> write)
    {
        const int waiting = 0;
        const int sent = 1;
        const int givenUp = 2;
        var state = new int[1];
        var run = guard.Run.Id;
        var deadline = guard.Deadline;
        var press = Mod.Spawn<Detached>(() =>
        {
            TPattern pattern;
            try
            {
                pattern = read();
            }
            catch (ComError error)
            {
                return new Detached.Unread(error);
            }

            if (Runs.Cancelled(run))
            {
                return new Detached.Held(
                    Failure.Refused(Codes.Timeout, "click: the action was cancelled before its input was sent")
                );
            }

            if (Instant.Now >= deadline)
            {
                return new Detached.Held(
                    Failure.Refused(Codes.Timeout, "click: the action's time ran out before its input was sent")
                );
            }

            if (Interlocked.CompareExchange(ref state[0], sent, waiting) != waiting)
            {
                // The caller stopped waiting and answered that nothing was sent.
                return new Detached.TakenBack();
            }

            try
            {
                write(pattern);
                return new Detached.Answered(null);
            }
            catch (ComError error)
            {
                return new Detached.Answered(error);
            }
        });
        var wait = TimeSpan.FromTicks(Math.Min(s_invokeWait.Ticks, guard.Deadline.Remaining.Ticks));
        if (((IAsyncResult)press).AsyncWaitHandle.WaitOne(wait))
        {
            switch (press.GetAwaiter().GetResult())
            {
                case Detached.Unread unread:
                    throw Uia.Refused(unread.Error, "click");
                case Detached.Held held:
                    throw held.Failure;
                // The app did not answer the press in time: it has it.
                case Detached.Answered { Error.Code: Uia.TimedOut }:
                    Settled(window, guard.Deadline, "click", "the press");
                    return;
                case Detached.Answered { Error: { } error }:
                    throw Uia.Failed(error, "click");
                default:
                    return;
            }
        }

        if (Interlocked.CompareExchange(ref state[0], givenUp, waiting) != waiting)
        {
            // Sent, and still running: the app has it.
            Settled(window, guard.Deadline, "click", "the press");
            return;
        }

        if (guard.Run.Cancelled())
        {
            throw Failure.Refused(Codes.Timeout, "click: the action was cancelled before its input was sent");
        }

        if (Instant.Now >= guard.Deadline)
        {
            throw Failure.Refused(Codes.Timeout, "click: the action's time ran out before its input was sent");
        }

        throw Failure
            .Refused(Codes.AppUnresponsive, "click: the app did not answer before the press was sent")
            .WithDetails(Failure.Retryable);
    }

    /// <summary>
    /// Clicks a Win32 button with a posted <c>BM_CLICK</c>. A button in a window that is not its app's active one may ignore it, so
    /// that window is made the active one of its app first, in place (<see cref="InApp"/>), which leaves it behind the window in
    /// front. A hung app is not sent a click it would take only once it recovers.
    /// </summary>
    private static void PostClick(nint button, Guard guard)
    {
        const uint bmClick = 0x00F5;
        if (Hang.Hung(button))
        {
            throw Hang.Unresponsive("click: the app is not responding");
        }

        guard.Go("click");
        var window = WindowList.Root(button);
        var activated =
            WindowList.ActiveWindow(WindowList.OwnerThread(window)) != window
            && InApp(window, guard.Deadline, "click", static window => _ = Native.SetActiveWindow(window));
        try
        {
            // Activation waits for the app, which may outlast a cancel or the deadline.
            guard.Go("click");
            if (!Native.PostMessage(button, bmClick, 0, 0))
            {
                throw Failure.Refused(
                    Codes.ActionFailed,
                    $"click: {System.Runtime.InteropServices.Marshal.GetLastPInvokeErrorMessage()}"
                );
            }
        }
        catch (Failure failure) when (activated)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>Whether a window class is Windows' own button, which handles <c>BM_CLICK</c>: <c>Button</c>, or Windows Forms' subclass of it (<c>WindowsForms10.BUTTON.app.0.&lt;id&gt;</c>). Another class with "button" in its name may draw a button of its own and ignore the message.</summary>
    internal static bool Win32Button(string name) =>
        name.Equals("button", StringComparison.OrdinalIgnoreCase)
        || (
            name.StartsWith("windowsforms", StringComparison.OrdinalIgnoreCase)
            && name.Contains(".button.", StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>
    /// The outcome of input (<paramref name="taken"/>, such as "the press") the app took and has not answered: done when its window
    /// closed (the input closed it) or the app still answers messages (a modal dialog it opened runs its own loop), else
    /// unconfirmed, as the app may be stuck in the input's handler. The app is asked within <paramref name="deadline"/> only.
    /// </summary>
    private static void Settled(nint window, Instant deadline, string what, string taken)
    {
        if (!Native.IsWindow(window))
        {
            return;
        }

        var wait = (uint)Math.Min(AnswerWaitMs, deadline.Remaining.TotalMilliseconds);
        if (wait == 0 || !Hang.Answers(window, wait))
        {
            throw Failure.Unconfirmed(
                Codes.AppUnresponsive,
                $"{what}: the app took {taken} and has answered nothing since"
            );
        }
    }

    /// <summary>A press: a posted <c>BM_CLICK</c> on a Win32 button, <c>Invoke</c> on any other button, <c>Toggle</c> on a check box, <c>Select</c> on a list item or a tab, <c>Expand</c> or <c>Collapse</c> on a combo box or a menu with a submenu, else the control's default action.</summary>
    private static void Click(Entry entry, Guard guard)
    {
        var element = entry.Element;
        RequireEnabled(element, "click");
        var controlType = Or(() => Uia.Current(element, UiaIds.ControlType).AsInt(), null);
        // A tap on a text field puts the keyboard there.
        if (controlType == UiaIds.Edit && Or(element.CurrentIsKeyboardFocusable, false))
        {
            Focus(element, guard, "click");
            return;
        }

        // A list item is chosen: a Win32 list's item also offers Invoke, which is its double click.
        if (controlType == UiaIds.ListItem && SelectionItem(element) is { } listItem)
        {
            guard.Go("click");
            Sent(() => Choose(element, listItem), "click");
            NotifySelection(Parent(element));
            return;
        }

        // A button that is a window of its own takes a posted `BM_CLICK`, as from a click on it, which leaves its window
        // behind and is handled in the app's own time. A press through `IAccessible` or a pattern answers only once the app's
        // click handler returns, which for one that opens a modal dialog is once the dialog closes; until then this
        // driver's other calls to the app wait behind it, so the dialog could be neither read nor closed.
        if (
            controlType == UiaIds.Button
            && element.NativeWindow() is { } button
            && Win32Button(WindowList.ClassName(button))
        )
        {
            PostClick(button, guard);
            return;
        }

        var window = WindowList.Handle(entry.Home.Window!.Value);
        // A control UI Automation's proxies serve is pressed through its default action, which leaves its window behind.
        if (DefaultAction(element) is not null)
        {
            guard.Go("click");
            Pressed(
                window,
                guard,
                () =>
                    element.RequirePattern(
                        UiaIds.LegacyAccessiblePatternId,
                        UiaIds.LegacyAccessible,
                        static found => new LegacyAccessiblePattern(found)
                    ),
                static legacy => legacy.DoDefaultAction()
            );
            return;
        }

        if (Invoke(element) is not null)
        {
            guard.Go("click");
            Pressed(
                window,
                guard,
                () =>
                    element.RequirePattern(UiaIds.InvokePatternId, UiaIds.Invoke, static found => new InvokePattern(
                        found
                    )),
                static invoke => invoke.Invoke()
            );
            return;
        }

        if (Toggle(element) is { } toggle)
        {
            guard.Go("click");
            Sent(toggle.Toggle, "click");
            return;
        }

        if (SelectionItem(element) is { } item)
        {
            guard.Go("click");
            Sent(() => Choose(element, item), "click");
            return;
        }

        if (ExpandCollapse(element) is { } expand)
        {
            var state = Asked(expand.CurrentExpandCollapseState, "click");
            guard.Go("click");
            Sent(state == UiaIds.Collapsed ? expand.Expand : expand.Collapse, "click");
            return;
        }

        if (Legacy(element) is { } legacy && Or(legacy.CurrentDefaultAction, string.Empty).Length > 0)
        {
            guard.Go("click");
            Sent(legacy.DoDefaultAction, "click");
            return;
        }

        throw Failure.Refused(Codes.ActionNotSupported, "the element takes no press");
    }

    /// <summary>Selects an item, as a click on it does. An item UI Automation's proxies serve is selected through its <c>IAccessible</c> with <c>SELFLAG_TAKESELECTION</c>, which moves no focus, since their <c>Select</c> brings the list's window to the front first; it takes <c>Select</c> when its <c>IAccessible</c> cannot select.</summary>
    private static void Choose(Element element, SelectionItemPattern item)
    {
        if (Proxied(element) && Legacy(element) is { } legacy && TakesSelection(legacy))
        {
            return;
        }

        item.Select();
    }

    /// <summary>.NET-only: whether the `IAccessible` selected, which Rust reads as `is_ok()` on the call.</summary>
    private static bool TakesSelection(LegacyAccessiblePattern legacy)
    {
        try
        {
            legacy.Select(UiaIds.SelectionFlagTakeSelection);
            return true;
        }
        catch (ComError)
        {
            return false;
        }
    }

    /// <summary>
    /// A context menu asked of a control's own window, as a right click or the Menu key asks for it, at the control's center. A
    /// control with no window of its own (WPF, UWP) takes it only through the real pointer. The request is posted: when this
    /// returns it waits in the app's queue, and the menu shows once the app handles it, which the engine's reads poll for.
    /// </summary>
    private static void RightClick(Entry entry, Guard guard)
    {
        var element = entry.Element;
        var target = element.NativeWindow()
            ?? throw Failure.Refused(
                Codes.ActionNotSupported,
                "the control has no window of its own to ask for its context menu"
            );
        var (x, y) = WindowList.Center(
            Bounds(element) ?? throw Failure.Refused(Codes.ActionFailed, "the control has no place on screen")
        );
        guard.Go("right click");
        // A right click activates the window it lands in, and an app opens its menu from its active window (Windows Forms
        // owns a context menu by it, and one opened with none is no popup of the window). The window is made the active one
        // of its app, which leaves it behind the window in front.
        var window = WindowList.Root(target);
        var activated =
            WindowList.ActiveWindow(WindowList.OwnerThread(window)) != window
            && InApp(window, guard.Deadline, "right click", static window => _ = Native.SetActiveWindow(window));
        try
        {
            // Activation waits for the app, which may outlast a cancel or the deadline.
            guard.Go("right click");
            var point = unchecked((int)((((uint)(int)y & 0xFFFF) << 16) | ((uint)(int)x & 0xFFFF)));
            if (!Native.PostMessage(target, Native.WmContextMenu, (nuint)target, point))
            {
                throw Failure.Refused(
                    Codes.ActionFailed,
                    $"right click: {System.Runtime.InteropServices.Marshal.GetLastPInvokeErrorMessage()}"
                );
            }
        }
        catch (Failure failure) when (activated)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>Sets a text field's whole text through the Value pattern.</summary>
    private static void SetText(Element element, string text, Guard guard, string what)
    {
        RequireEnabled(element, what);
        Mod.TextArg(text, what);
        var value = ValueOf(element)
            ?? throw Failure.Refused(Codes.ActionNotSupported, $"{what}: the control holds no text");
        if (Or(value.CurrentIsReadOnly, false))
        {
            throw Failure.Refused(Codes.ActionFailed, $"{what}: the field is read-only");
        }

        // A field UI Automation's proxies serve takes its text through its `IAccessible`, which leaves its window behind. It
        // is focused first, in place, as their `SetValue` focuses it: a key pressed next goes to the field.
        var legacy = Proxied(element) ? Legacy(element) : null;
        guard.Go(what);
        if (legacy is null)
        {
            Sent(() => value.SetValue(text), what);
            return;
        }

        if (element.NativeWindow() is { } window)
        {
            var focused = InApp(window, guard.Deadline, what, static window => _ = Native.SetFocus(window));
            // Focusing waits for the app, which may outlast a cancel or the deadline.
            try
            {
                guard.Go(what);
            }
            catch (Failure failure) when (focused)
            {
                throw failure.Delivered();
            }
        }

        Sent(() => legacy.SetValue(text), what);
    }

    /// <summary>Sets a value: a field's text, or a slider's or a spinner's number.</summary>
    private static void SetValue(Element element, string text, Guard guard)
    {
        var range = element.Pattern(
            UiaIds.RangeValuePatternId,
            UiaIds.RangeValue,
            static found => new RangeValuePattern(found)
        );
        if (range is not null && (ValueOf(element) is not { } value || Or(value.CurrentIsReadOnly, false)))
        {
            if (
                !double.TryParse(
                    text.Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var number
                )
            )
            {
                throw Failure.Refused(Codes.InvalidArgs, $"\"{text}\" is not a number the control takes");
            }

            RequireEnabled(element, "set the value");
            guard.Go("set the value");
            Sent(() => range.SetValue(number), "set the value");
            return;
        }

        SetText(element, text, guard, "set the value");
    }

    /// <summary>Checks or unchecks a check box, toggling it until it shows the state asked for (a three-state box passes through its mixed state), or selects a radio button.</summary>
    private static void Check(Element element, bool on, Guard guard)
    {
        RequireEnabled(element, "check");
        if (Toggle(element) is { } toggle)
        {
            var wanted = on ? UiaIds.ToggleOn : UiaIds.ToggleOff;
            // A box UI Automation's proxies serve toggles through its default action, which leaves its window behind.
            var proxy = DefaultAction(element);
            int? Read() => Or<int?>(() => toggle.CurrentToggleState(), null);
            var state = Asked(toggle.CurrentToggleState, "check");
            // A press moves the box one state on (a three-state box passes through its mixed state), so it takes up to
            // three; each waits for the box to show its new state, and a press that changed nothing ends it.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (state == wanted)
                {
                    return;
                }

                if (attempt == 0)
                {
                    guard.Go("check");
                    // A dialog may have set the box while this waited, and pressing it then would undo that.
                    state = Read() ?? state;
                    if (state == wanted)
                    {
                        return;
                    }

                    guard.Live("check");
                }
                else if (guard.Run.Cancelled() || Instant.Now >= guard.Deadline)
                {
                    throw Failure.Unconfirmed(
                        Codes.Timeout,
                        "check: the action was cancelled or ran out of time before the box showed its state"
                    );
                }

                try
                {
                    Sent(proxy is null ? toggle.Toggle : proxy.DoDefaultAction, "check");
                }
                catch (Failure failure) when (attempt > 0)
                {
                    throw failure.Delivered();
                }

                var before = state;
                int? now = null;
                if (!Until(guard.Deadline, () => (now = Read()) is { } read && read != before))
                {
                    throw Failure.Unconfirmed(
                        Codes.ActionFailed,
                        "check: the box did not change its state when pressed"
                    );
                }

                state = now ?? before;
            }

            if (state != wanted)
            {
                throw Failure.Unconfirmed(Codes.ActionFailed, "the box did not take the state asked for");
            }

            return;
        }

        if (SelectionItem(element) is { } item)
        {
            var selected = Asked(item.CurrentIsSelected, "check");
            if (selected == on)
            {
                return;
            }

            if (!on)
            {
                throw Failure.Refused(Codes.ActionNotSupported, "a radio button is unchecked by checking another");
            }

            guard.Go("check");
            // A radio button UI Automation's proxies serve is pressed through its default action, which leaves its window behind.
            var legacy = DefaultAction(element);
            Sent(legacy is null ? item.Select : legacy.DoDefaultAction, "check");
            return;
        }

        throw Failure.Refused(Codes.ActionNotSupported, "the element has no checked state");
    }

    /// <summary>Selects a field's whole text: the Text pattern's document range, else an edit control's own message.</summary>
    private static void SelectAll(Element element, Guard guard)
    {
        var text = element.Pattern(UiaIds.TextPatternId, UiaIds.Text, static found => new TextPattern(found));
        if (text is not null)
        {
            var range = Asked(text.DocumentRange, "select all");
            guard.Go("select all");
            Sent(range.Select, "select all");
            return;
        }

        if (
            element.NativeWindow() is { } window
            && WindowList.ClassName(window).Contains("edit", StringComparison.OrdinalIgnoreCase)
        )
        {
            const uint emSetSel = 0x00B1;
            guard.Go("select all");
            if (Ask(window, emSetSel, 0, -1) is null)
            {
                throw Failure.Unconfirmed(Codes.ActionFailed, "the field did not answer the selection");
            }

            return;
        }

        throw Failure.Refused(Codes.ActionNotSupported, "the control has no text to select");
    }

    /// <summary>Sends a message to a control of another app and waits for its answer, or null when the app did not answer.</summary>
    private static nint? Ask(nint window, uint message, nuint wparam, nint lparam)
    {
        nint result = 0;
        var sent = Native.SendMessageTimeout(
            window,
            message,
            wparam,
            lparam,
            Native.SmtoAbortIfHung,
            IdleWaitMs,
            &result
        );
        return sent != 0 ? result : null;
    }

    /// <summary>Scrolls a container by <paramref name="pages"/> of its view in <paramref name="direction"/>, through the Scroll pattern.</summary>
    private static void Scroll(Element element, string direction, double pages, Guard guard)
    {
        var scroll = element.Pattern(UiaIds.ScrollPatternId, UiaIds.Scroll, static found => new ScrollPattern(found))
            ?? throw Failure.Refused(Codes.ActionNotSupported, "the element does not scroll");
        var vertical = direction is "up" or "down";
        var sign = direction switch
        {
            "down" or "right" => 1.0,
            "up" or "left" => -1.0,
            _ => throw Failure.Refused(Codes.InvalidArgs, $"no scroll direction \"{direction}\""),
        };
        static T Read<T>(Func<T> read, string what)
        {
            try
            {
                return read();
            }
            catch (ComError)
            {
                throw Failure
                    .Refused(Codes.AppUnresponsive, $"scroll: the app did not answer {what}")
                    .WithDetails(Failure.Retryable);
            }
        }

        var scrollable = Read<bool>(
            vertical ? scroll.CurrentVerticallyScrollable : scroll.CurrentHorizontallyScrollable,
            "whether it scrolls"
        );
        var percent = Read<double>(
            vertical ? scroll.CurrentVerticalScrollPercent : scroll.CurrentHorizontalScrollPercent,
            "where it is"
        );
        var view = Read<double>(
            vertical ? scroll.CurrentVerticalViewSize : scroll.CurrentHorizontalViewSize,
            "its view"
        );
        if (!scrollable)
        {
            var way = vertical ? "vertically" : "horizontally";
            throw Failure.Refused(Codes.ActionNotSupported, $"the element does not scroll {way}");
        }

        var target = ScrollTarget(percent, view, sign * pages);
        guard.Go("scroll");
        if (Proxied(element) && element.NativeWindow() is { } window && ScrollInPlace(window, vertical, target))
        {
            return;
        }

        var (horizontalPercent, verticalPercent) = vertical
            ? (UiaIds.ScrollNoScroll, target)
            : (target, UiaIds.ScrollNoScroll);
        Sent(() => scroll.SetScrollPercent(horizontalPercent, verticalPercent), "scroll");
    }

    /// <summary>
    /// Where a scroll by <paramref name="pages"/> of the view ends, as a percent of the scrollable range. <c>ScrollPercent</c> runs
    /// over the range the content scrolls (the content less the view), and <c>ViewSize</c> is the view as a percent of the whole
    /// content, so a page is <c>view / (100 - view)</c> of the range, as macOS reckons a page against the content less the view. A
    /// view UI Automation does not report (no size, or the whole content) moves a quarter of the range per page.
    /// </summary>
    internal static double ScrollTarget(double percent, double view, double pages)
    {
        var page = view is > 0.0 and < 100.0 ? view / (100.0 - view) * 100.0 : 25.0;
        return Math.Clamp(percent + pages * page, 0.0, 100.0);
    }

    /// <summary>
    /// Scrolls a control that is a window of its own to <paramref name="percent"/> of its range with its own scroll messages, as
    /// the end of a drag of its scroll box does, which leaves its window behind: UI Automation's proxies bring the window to the
    /// front before they scroll. False, with nothing sent, when the window has no scroll bar of its own to read (one that is a
    /// control of its own) or a position the message cannot carry; false too when the control took the messages and stayed where
    /// it was, as one that reads the position only from a drag in progress does: the Scroll pattern scrolls those.
    /// </summary>
    private static bool ScrollInPlace(nint window, bool vertical, double percent)
    {
        const uint sifAll = 0x17;
        const nuint thumbPosition = 4;
        const nuint endScroll = 8;
        var bar = vertical ? 1 : 0;
        ScrollInfo? Read()
        {
            var info = default(ScrollInfo);
            info.Size = (uint)sizeof(ScrollInfo);
            info.Mask = sifAll;
            return Native.GetScrollInfo(window, bar, &info) ? info : null;
        }

        if (Read() is not { } info)
        {
            return false;
        }

        var span = Math.Max(info.Max - info.Min + 1 - (int)info.Page, 0);
        var position = info.Min + (int)Math.Round(percent / 100.0 * span, MidpointRounding.AwayFromZero);
        if (position is < 0 or > 0xFFFF)
        {
            return false;
        }

        if (position == info.Position)
        {
            return true;
        }

        var message = vertical ? Native.WmVScroll : Native.WmHScroll;
        foreach (var command in new[] { thumbPosition | ((nuint)position << 16), endScroll })
        {
            if (Ask(window, message, command, 0) is null)
            {
                throw Failure.Unconfirmed(Codes.ActionFailed, "scroll: the control did not answer");
            }
        }

        return Read() is { } after && after.Position != info.Position;
    }

    /// <summary>
    /// Whether a control holds its app's keyboard focus. A control that is a window of its own holds it when its thread's focus is
    /// that window or one inside it (an editable combo box's field), which Windows keeps while the app is in the background; UI
    /// Automation's flag lags a focus change, so the control that just lost the focus still reads as holding it. Any other control
    /// holds it by UI Automation's flag.
    /// </summary>
    private static bool HoldsFocus(Element element)
    {
        if (element.NativeWindow() is { } window)
        {
            return WindowList.FocusWindow(WindowList.OwnerThread(window)) is { } focus
                && (focus == window || Native.IsChild(window, focus));
        }

        return Or(element.CurrentHasKeyboardFocus, false);
    }

    /// <summary>
    /// Types text into a control: it is focused first, then each key goes to the control's window (or the window that holds its
    /// thread's focus), or with physical input through the real keyboard into the window brought forward. Either way the keys are
    /// queued for the app when this returns, not yet handled; the engine's reads poll for the text.
    /// </summary>
    private static void TypeInto(Entry entry, string text, bool physical, Guard guard)
    {
        var element = entry.Element;
        RequireEnabled(element, "type");
        var window = WindowList.Find(entry.Pid, entry.Home.Window!.Value);
        guard.Go("type");
        if (physical)
        {
            BringForward(window, guard);
        }

        var focusedNow = !HoldsFocus(element);
        if (focusedNow)
        {
            Focus(element, guard, "type");
        }

        var route = physical
            ? Route.Physical
            : Route.ToWindow(
                element.NativeWindow() ?? WindowList.FocusWindow(WindowList.OwnerThread(window)) ?? window
            );
        // Physical keys go to whatever app is in front, so each key goes only while the window is still in front. The focus
        // read can wait on UI Automation, so the front window is read after it.
        void Still()
        {
            if (!HoldsFocus(element))
            {
                throw Failure.Refused(Codes.ActionFailed, "type: the control lost the keyboard focus");
            }

            if (physical && !InFront(window))
            {
                throw Failure.Refused(Codes.ActionFailed, "type: another window came to the front");
            }
        }

        try
        {
            Input.TypeText(text, route, guard.Run, guard.Deadline, Still);
        }
        catch (Failure failure) when (focusedNow)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>
    /// Presses a key combo into a window. A key alone is posted to the control that holds the window's focus, which the app
    /// handles in the background, and so is a capital letter; any other combo with a modifier needs the keyboard's own state, so it
    /// goes only with physical input, through the real keyboard into the window brought forward. Without it, such a combo is
    /// refused even when the window happens to be in front, so a test does the same wherever it runs.
    /// <paramref name="focusedRef"/> names a control that must still hold the focus when the key goes. The key is queued for the app
    /// when this returns, not yet handled; the engine's reads poll for its effect, as they do on macOS, where events posted to an
    /// app are handled later too.
    /// </summary>
    public static void Press(
        int pid,
        uint window,
        string combo,
        bool physical,
        string? focusedRef,
        uint? inputId,
        Instant deadline
    )
    {
        using var guard = new Guard(inputId, deadline);
        var parsed = Input.ParseCombo(combo);
        var handle = WindowList.Find(pid, window);
        guard.NeedsInput(handle, Codes.WindowNotFound);
        var focused = focusedRef is null ? null : Resolve(focusedRef);
        static Failure LostFocus() =>
            Failure.Refused(Codes.ActionFailed, "press: the control no longer holds the keyboard focus");
        if (focused is not null && !HoldsFocus(focused.Element))
        {
            throw LostFocus();
        }

        if (physical)
        {
            guard.Go("press");
            // Bringing the window forward activates it, which the app hears of: a failure after that may have reached it.
            var moved = !InFront(handle);
            BringForward(handle, guard);
            try
            {
                // Activation takes time, and the app's handler may move its focus: the focus, the front window, and the run are
                // checked again right before the keys go, the run last, since the focus read can wait on UI Automation.
                if (focused is not null && !HoldsFocus(focused.Element))
                {
                    throw LostFocus();
                }

                if (!InFront(handle))
                {
                    throw Failure.Refused(Codes.ActionFailed, "press: another window came to the front");
                }

                guard.Go("press");
                Input.PressPhysical(parsed);
            }
            catch (Failure failure) when (moved)
            {
                throw failure.Delivered();
            }
        }
        else if (parsed.Held())
        {
            throw Failure.Refused(
                Codes.ActionNotSupported,
                "a key combo with a modifier (other than Shift with a letter) needs the real keyboard, which only desktop({ physicalInput: true }) uses"
            );
        }
        else
        {
            guard.Go("press");
            if (focused is not null && !HoldsFocus(focused.Element))
            {
                throw LostFocus();
            }

            guard.Live("press");
            var target =
                WindowList.FocusWindow(WindowList.OwnerThread(handle)) is { } focus && WindowList.Root(focus) == handle
                    ? focus
                    : handle;
            Input.PostKey(target, parsed);
        }
    }

    /// <summary>Whether the window, or a window of its app it owns or is owned by, is the one in front, the one physical keys go to.</summary>
    private static bool InFront(nint window) =>
        WindowList.Foreground() is { } foreground && WindowList.RootOwner(foreground) == WindowList.RootOwner(window);

    /// <summary>
    /// Brings a window forward and makes it the one keys go to, or fails. Nothing waits on an app with no time limit: a window
    /// Windows reads as hung is refused, a minimized one is restored without waiting for it (<c>ShowWindowAsync</c>), and the step
    /// that shares the front app's input state runs bounded (<see cref="Hang.Bounded"/>), since that app may not respond either.
    /// The run is checked between the steps; a failure after Windows was asked to bring the window forward may yet reach the app.
    /// </summary>
    private static void BringForward(nint window, Guard guard)
    {
        const string what = "bring the window forward";
        if (Hang.Hung(window))
        {
            throw Hang.Unresponsive($"{what}: the app is not responding");
        }

        bool Forward() =>
            WindowList.Foreground() is { } foreground
            && (
                foreground == window
                || WindowList.RootOwner(foreground) == window
                || Native.GetLastActivePopup(window) == foreground
            );
        Instant Within(int wait) => Instant.Min(Instant.Now + TimeSpan.FromMilliseconds(wait), guard.Deadline);
        void GoOn()
        {
            try
            {
                guard.Go(what);
            }
            catch (Failure failure)
            {
                throw failure.Delivered();
            }
        }

        if (Native.IsIconic(window))
        {
            _ = Native.ShowWindowAsync(window, Native.SwRestore);
        }

        if (Forward())
        {
            return;
        }

        _ = Native.SetForegroundWindow(window);
        if (!Until(Within(300), Forward))
        {
            GoOn();
            // Windows lets only the app in front give the foreground away. A thread that shares the front app's input
            // state may, which is how a tool brings another app forward; calls made while it shares that state wait on the
            // front app too.
            var front = WindowList.Foreground();
            if (front is { } hung && Hang.Hung(hung))
            {
                throw Hang.Unresponsive(
                        $"{what}: the window in front is not responding, so it cannot give the foreground away"
                    )
                    .Delivered();
            }

            var theirs = front is { } shown ? WindowList.OwnerThread(shown) : 0;
            var wait = TimeSpan.FromTicks(
                Math.Min(TimeSpan.FromMilliseconds(1_000).Ticks, guard.Deadline.Remaining.Ticks)
            );
            var shared = Hang.Bounded(Kind.Forward, 0, wait, () =>
            {
                var ours = Native.GetCurrentThreadId();
                // A thread needs a message queue to share input state; peeking at it makes one.
                var message = default(Message);
                _ = Native.PeekMessage(&message, 0, 0, 0, 0);
                var attached = theirs != 0 && theirs != ours && Native.AttachThreadInput(ours, theirs, true);
                _ = Native.BringWindowToTop(window);
                _ = Native.SetForegroundWindow(window);
                if (attached)
                {
                    _ = Native.AttachThreadInput(ours, theirs, false);
                }

                return true;
            });
            switch (shared)
            {
                case Bounded<bool>.Busy:
                    throw Hang.Unresponsive($"{what}: an earlier attempt still waits on an app that does not respond")
                        .Delivered();
                case Bounded<bool>.TimedOut:
                    throw Hang.Unresponsive($"{what}: an app did not answer in time").Delivered();
            }
        }

        if (!Until(Within(500), Forward))
        {
            GoOn();
            // UI Automation bounds its own calls (`Uia.Automation`'s timeouts).
            try
            {
                Uia.Automation().ElementFromHandle(window).SetFocus();
            }
            catch (Exception error) when (error is ComError or Failure)
            {
                // The check below says whether the window came forward.
            }
        }

        if (!Until(Within(500), Forward))
        {
            throw Failure.Refused(Codes.ActionFailed, "Windows did not bring the window forward");
        }
    }

    /// <summary>Brings a window and its app forward.</summary>
    public static void FocusWindow(int pid, uint window, uint? inputId, Instant deadline)
    {
        using var guard = new Guard(inputId, deadline);
        var handle = WindowList.Find(pid, window);
        guard.Go("bring the window forward");
        BringForward(handle, guard);
    }

    /// <summary>Closes a window as its close button does (the system menu's Close), and waits for it to go.</summary>
    public static void CloseWindow(int pid, uint window, uint? inputId, Instant deadline)
    {
        using var guard = new Guard(inputId, deadline);
        guard.Go("close the window");
        var handle = WindowList.Find(pid, window);
        if ((WindowList.Style(handle) & Native.WsSysMenu) == 0)
        {
            throw Failure.Refused(Codes.ActionNotSupported, "the window has no close button");
        }

        if (!Native.IsWindowEnabled(handle))
        {
            throw Failure.Refused(
                Codes.ActionFailed,
                "the window is disabled, as it is while a dialog is open over it"
            );
        }

        if (!Native.PostMessage(handle, Native.WmSysCommand, Native.ScClose, 0))
        {
            throw Failure.Refused(
                Codes.ActionFailed,
                $"close the window: {System.Runtime.InteropServices.Marshal.GetLastPInvokeErrorMessage()}"
            );
        }

        if (!Until(guard.Deadline, () => WindowList.Closed(pid, window)))
        {
            throw Failure.Unconfirmed(
                Codes.ActionFailed,
                "the window stayed open after its close button was pressed; it may be asking to save its changes"
            );
        }
    }
}
