// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace E2E.MobileExperimental.Core.IosSim;

// The accessibility tree, read from the Mac. Upstream's `ios_sim/ax.rs`.
//
// CoreSimulator passes accessibility requests on to a bridge inside the simulator. One attribute of an app,
// `AXPAttributeUserTestingSnapshot`, makes the bridge take XCTest's own snapshot, so one request answers the whole tree
// and nothing has to be installed or started on the simulator.

internal sealed class Accessibility
{
    internal const string Framework =
        "/System/Library/PrivateFrameworks/AccessibilityPlatformTranslation.framework/AccessibilityPlatformTranslation";

    /// <summary><c>AXPTranslatorRequest.requestType</c>. Type 11 crashes the bridge on iOS, so nothing may send it.</summary>
    internal static class Request
    {
        public const ulong Application = 1;
        public const ulong Attribute = 2;
        public const ulong Frontmost = 4;
    }

    private const ulong UserTestingSnapshot = 52;

    /// <summary>XCTest's attribute numbers.</summary>
    internal static class Attribute
    {
        public const long Label = 2001;
        public const long Frame = 2003;
        public const long Traits = 2004;
        public const long Value = 2006;
        public const long ActivationPoint = 2007;
        public const long Children = 5001;
        public const long BaseType = 5004;
        public const long Identifier = 5019;
        public const long InTransition = 5028;
        public const long Placeholder = 5043;
        public const long Address = 5046;
        public const long AutomationType = 5058;

        public static readonly long[] All =
        [
            Address,
            AutomationType,
            BaseType,
            Label,
            Value,
            Identifier,
            Frame,
            ActivationPoint,
            Traits,
            Placeholder,
            InTransition,
        ];
    }

    /// <summary>UIKit builds an element for every row of a table, on screen or not, so a very long list needs an end.</summary>
    private const uint MaxChildren = 1000;

    private const uint MaxDepth = 250;

    /// <summary>How deep web pages and widgets inside one another are followed.</summary>
    private const uint MaxNesting = 4;

    /// <summary>How long one request may take. The bridge drops some, as while an app launches, and never says so.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(10);

    /// <summary>How long the frontmost app may stay unknown before the bridge is taken for broken.</summary>
    private static readonly TimeSpan s_bridgePatience = TimeSpan.FromSeconds(2);

    private static readonly object s_dropTurn = new();
    private static bool s_dropped;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void IgnoreNotification(nint self, nint selector, ulong notification, nint data, nint associated);

    private static readonly IgnoreNotification s_ignore = Ignore;

    private readonly Device _device;
    private readonly Keys _keys;
    private bool _restarted;

    private Accessibility(Device device, Keys keys)
    {
        _device = device;
        _keys = keys;
    }

    /// <summary>The app in a tree, by its reference.</summary>
    internal sealed record App(Id Element, int Pid);

    internal sealed class Elements(int capacity = 256)
    {
        public List<Element> List { get; } = new(capacity);

        /// <summary>Some element had more children, or was deeper, than was read.</summary>
        public bool Truncated { get; set; }

        public bool KeyboardTruncated { get; set; }
    }

    private sealed record Keys(Id Attributes, Id Children, Id Element);

    public static Accessibility Connect(Device device)
    {
        ObjC.Load(Framework);
        _ = ObjC.Class("AXPTranslatorRequest");
        DropNotifications();
        if (!ObjC.Responds(device.Object, "sendAccessibilityRequestAsync:completionQueue:completionHandler:"))
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine("this version of CoreSimulator cannot read the accessibility tree")
                    .WithHint("install Xcode 26 or later")
            );
        }

        return new Accessibility(
            device,
            new Keys(
                ObjC.Ns("UIAccessibilitySnapshotKeyAttributes"),
                ObjC.Ns("UIAccessibilitySnapshotKeyChildren"),
                ObjC.Ns("UIAccessibilitySnapshotKeyElement")
            )
        );
    }

    /// <summary>Asks the bridge, and answers null when it had nothing to say.</summary>
    private Id? Ask(ulong kind, ulong attribute, nint on, Id parameters, Call call)
    {
        call.Check();
        var answer = new TaskCompletionSource<Id?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Id? response = null;
        using (
            var onAnswer = new Block(
                (nint handle) =>
                {
                    _ = answer.TrySetResult(Id.Retain(handle));
                }
            )
        )
        {
            ObjC.Guard("an accessibility request", () =>
            {
                var request = ObjC.Send(ObjC.Class("AXPTranslatorRequest"), "requestWithTranslation:", on).Id!;
                ObjC.Send(request, "setRequestType:", kind);
                ObjC.Send(request, "setAttributeType:", attribute);
                ObjC.Send(request, "setParameters:", parameters);
                ObjC.Send(
                    _device.Object,
                    "sendAccessibilityRequestAsync:completionQueue:completionHandler:",
                    request,
                    ObjC.Queue(),
                    onAnswer.Handle
                );
            });
            var asked = Call.Now;
            while (true)
            {
                var limit = call.Remaining < Device.Tick ? call.Remaining : Device.Tick;
                if (answer.Task.Wait(limit))
                {
                    response = answer.Task.Result;
                    break;
                }

                if (Call.Now - asked >= s_patience)
                {
                    break;
                }

                call.Check();
            }
        }

        if (response is null)
        {
            return null;
        }

        return ObjC.Guard("an accessibility answer", () => ObjC.Send(response, "resultData").Id);
    }

    /// <summary>
    /// The app in front, which is SpringBoard on the home screen and under a system alert. Null while one app gives way to
    /// another.
    /// </summary>
    public App? Frontmost(Call call)
    {
        var display = ObjC.Number(0);
        var element = Ask(Request.Frontmost, 0, 0, ObjC.Dict(("displayId", display)), call);
        var front = element is not null ? AppOf(element) : null;
        if (front is not null && Device.ProcessName(front.Pid) is { } name && ServesTheDock(name))
        {
            return _device.HomeScreen() is { } springboard ? Application(springboard, call) : null;
        }

        return front;
    }

    /// <summary>The app in front, waited for.</summary>
    public App Front(Call call)
    {
        var started = Call.Now;
        while (true)
        {
            if (Frontmost(call) is { } app)
            {
                return app;
            }

            Mend(started, call);
            try
            {
                call.Wait(TimeSpan.FromMilliseconds(50));
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.Timeout)
            {
                throw new DriverFailureException(
                    failure
                        .Failure.WithMessage(
                            $"{failure.Failure.Message}: the simulator does not say which app is in front"
                        )
                        .WithHint("restart the simulator")
                );
            }
        }
    }

    /// <summary>
    /// Restarts the bridge once it has named no app in front since <paramref name="silent"/>, which no launch takes that long
    /// for. One that was asked before SpringBoard was up, as right after a boot, answers nothing until then.
    /// </summary>
    public void Mend(TimeSpan silent, Call call)
    {
        if (_restarted || Call.Now - silent <= s_bridgePatience)
        {
            return;
        }

        _restarted = _device.EndService("com.apple.CoreSimulator.bridge", "CoreSimulatorBridge", call);
        if (_restarted)
        {
            call.Wait(Device.ServiceStarts);
        }
    }

    /// <summary>The app of a process, in front or not. Null until it answers, which an app does from about its first frame on.</summary>
    public App? Application(int pid, Call call)
    {
        var element = Ask(Request.Application, 0, 0, ObjC.Dict(("pid", ObjC.Number(pid))), call);
        return element is null ? null
            : AppOf(element) is var app && app.Pid == pid ? app
            : null;
    }

    /// <summary>The whole tree of the app, web pages included. Null when the app did not answer, as when its main thread is busy.</summary>
    public Elements? ElementsOf(App app, uint? maxChildren, Call call)
    {
        var wanted = maxChildren ?? MaxChildren;
        var limit =
            wanted < 1 ? 1
            : wanted > 100_000 ? 100_000
            : wanted;
        var elements = TreeOf(app.Element, limit, call);
        if (elements is null)
        {
            return null;
        }

        if (elements.List.Any(IsRemote))
        {
            elements = WithRemote(app.Element, elements, limit, 0, call);
        }

        return elements;
    }

    /// <summary>Whether the app answers at all. Its main thread does that, so an app that is held up takes as long as it is.</summary>
    public bool Answers(App app, Call call) => RawTree(app.Element, [Attribute.BaseType], 0, 1, call) is not null;

    private Id? RawTree(Id element, long[] attributes, uint maxDepth, uint maxChildren, Call call)
    {
        var array = ObjC.Send(ObjC.Class("NSMutableArray"), "array").Id!;
        foreach (var attribute in attributes)
        {
            ObjC.Send(array, "addObject:", ObjC.Number(attribute));
        }

        var listed = ObjC.Send(ObjC.Class("NSArray"), "arrayWithArray:", array).Id!;
        // One more than is wanted tells a full list from a cut one.
        var children = ObjC.Number((int)maxChildren + 1);
        var options = ObjC.Dict(
            ("attributes", listed),
            ("maxDepth", ObjC.Number((int)maxDepth)),
            ("maxChildren", children),
            ("maxArrayCount", children),
            ("traverseFromParentsToChildren", ObjC.Number(true))
        );
        return Ask(Request.Attribute, UserTestingSnapshot, element.Handle, ObjC.Dict(("parameter", options)), call);
    }

    private Elements? TreeOf(Id element, uint maxChildren, Call call)
    {
        var root = RawTree(element, Attribute.All, MaxDepth, maxChildren, call);
        if (root is null)
        {
            return null;
        }

        return ObjC.Guard("reading the accessibility tree", () =>
        {
            var read = new Elements();
            if (ObjC.AsDict(root) is { } dictionary)
            {
                Flatten(dictionary, 0, (int)maxChildren, false, read);
            }

            return read.List.Count == 0 ? null : read;
        });
    }

    private void Flatten(Id from, uint depth, int maxChildren, bool inKeyboard, Elements into)
    {
        if (ObjC.Entry(from, _keys.Attributes) is { } attributes && ObjC.AsDict(attributes) is { } attributesDictionary)
        {
            var element = ReadElement(attributesDictionary, depth);
            inKeyboard |= element.Class == Tree.KeyboardWindow || element.Kind == Kinds.Keyboard;
            into.List.Add(element);
        }

        var childrenValue = ObjC.Entry(from, _keys.Children);
        var children = childrenValue is not null && ObjC.IsKind(childrenValue, "NSArray") ? childrenValue : null;
        var cut = depth + 1 >= MaxDepth || (children is not null && ObjC.Send(children, "count").Long > maxChildren);
        into.Truncated |= cut;
        into.KeyboardTruncated |= cut && (depth <= 1 || inKeyboard);
        if (children is null)
        {
            return;
        }

        var at = 0;
        foreach (var child in ObjC.Items(children))
        {
            if (at >= maxChildren)
            {
                break;
            }

            at++;
            if (ObjC.AsDict(child) is { } childDictionary)
            {
                Flatten(childDictionary, depth + 1, maxChildren, inKeyboard, into);
            }
        }
    }

    /// <summary>
    /// Puts what other processes draw under the elements that stand for it: a page is drawn by WebKit's own process, and its
    /// element has to be asked for its tree in turn.
    /// </summary>
    private Elements WithRemote(Id from, Elements elements, uint maxChildren, uint nesting, Call call)
    {
        // An element of the tree is no reference. Only the `children` attribute of its parent has one.
        var references = RawTree(from, [Attribute.Children, Attribute.AutomationType], MaxDepth, maxChildren, call);
        if (references is null)
        {
            elements.Truncated = true;
            return elements;
        }

        var remotes = new List<Id>();
        ObjC.Guard("reading the accessibility tree", () =>
        {
            if (ObjC.AsDict(references) is { } referencesDictionary)
            {
                RemoteReferences(referencesDictionary, (int)maxChildren, remotes);
            }
        });

        // The screen changed in between: the tree without the page is still true.
        // The first element is `from` itself, whose references are of what is under it alone.
        if (remotes.Count != elements.List.Skip(1).Count(IsRemote))
        {
            elements.Truncated = true;
            return elements;
        }

        var nextRemote = 0;
        var whole = new Elements(elements.List.Count + 128)
        {
            Truncated = elements.Truncated,
            KeyboardTruncated = elements.KeyboardTruncated,
        };
        uint? web = null;
        for (var at = 0; at < elements.List.Count; at++)
        {
            var element = elements.List[at];
            web =
                web is { } webDepth && element.Depth > webDepth ? web
                : element.Kind == Kinds.WebView ? element.Depth
                : null;
            var (host, isRemote) = (element.Frame, at > 0 && IsRemote(element));
            var depth = element.Depth;
            whole.List.Add(element);
            if (!isRemote || nextRemote >= remotes.Count)
            {
                continue;
            }

            var reference = remotes[nextRemote++];
            var inner = TreeOf(reference, maxChildren, call);
            if (inner is null)
            {
                whole.Truncated |= !DrawsDrags(Device.ProcessName(ProcessOf(reference)) ?? string.Empty);
                continue;
            }

            // WebKit reports where its elements are on the screen, but only from its second answer on: in the first, the page
            // starts at zero. So does one that is scrolled just so far, and that one stays there.
            static bool Unplaced(Rect host, Elements inner) =>
                (host.X != 0.0 || host.Y != 0.0)
                && inner.List.Count > 2
                && inner.List[2].Frame.X == 0.0
                && inner.List[2].Frame.Y == 0.0;
            for (var tries = 0; tries < 3; tries++)
            {
                if (web is null || !Unplaced(host, inner))
                {
                    break;
                }

                call.Wait(TimeSpan.FromMilliseconds(30));
                if (TreeOf(reference, maxChildren, call) is { } again)
                {
                    inner = again;
                }
            }

            if (inner.List.Skip(1).Any(IsRemote))
            {
                if (nesting < MaxNesting)
                {
                    inner = WithRemote(reference, inner, maxChildren, nesting + 1, call);
                }
                else
                {
                    inner.Truncated = true;
                }
            }

            // Other processes report where their elements are in their own window.
            var ownWindow =
                web is null && inner.List.Count > 0 && inner.List[0].Frame.X == 0.0 && inner.List[0].Frame.Y == 0.0;
            var (dx, dy) = ownWindow ? (host.X, host.Y) : (0.0, 0.0);
            whole.Truncated |= inner.Truncated;
            foreach (var innerElement in inner.List.Skip(1))
            {
                whole.List.Add(
                    innerElement with
                    {
                        Depth = innerElement.Depth + depth,
                        Frame = new Rect(
                            innerElement.Frame.X + dx,
                            innerElement.Frame.Y + dy,
                            innerElement.Frame.Width,
                            innerElement.Frame.Height
                        ),
                    }
                );
            }
        }

        return whole;
    }

    /// <summary>References to the elements of other processes, in the order <see cref="Flatten"/> lists them.</summary>
    private void RemoteReferences(Id from, int maxChildren, List<Id> into)
    {
        var children = ObjC.Entry(from, _keys.Children);
        if (children is null || !ObjC.IsKind(children, "NSArray"))
        {
            return;
        }

        List<Id>? referenceItems = null;
        if (
            ObjC.Entry(from, _keys.Attributes) is { } attributes
            && ObjC.AsDict(attributes) is { } attributesDictionary
            && ObjC.Entry(attributesDictionary, ObjC.Number(Attribute.Children)) is { } references
            && ObjC.IsKind(references, "NSArray")
        )
        {
            referenceItems = ObjC.Items(references).ToList();
        }

        var at = 0;
        foreach (var child in ObjC.Items(children))
        {
            if (at >= maxChildren)
            {
                break;
            }

            var index = at++;
            if (ObjC.AsDict(child) is not { } childDictionary)
            {
                continue;
            }

            Id? automation = null;
            if (
                ObjC.Entry(childDictionary, _keys.Attributes) is { } childAttributes
                && ObjC.AsDict(childAttributes) is { } childAttributesDictionary
            )
            {
                automation = ObjC.Entry(childAttributesDictionary, ObjC.Number(Attribute.AutomationType));
            }

            if (
                automation is not null
                && Tree.ElementKind(unchecked((ushort)Whole(automation)), 0, string.Empty) == Kinds.Remote
                && referenceItems is not null
                && index < referenceItems.Count
                && ObjC.AsDict(referenceItems[index]) is { } referenceDictionary
                && ObjC.Entry(referenceDictionary, _keys.Element) is { } reference
            )
            {
                into.Add(reference);
            }

            RemoteReferences(childDictionary, maxChildren, into);
        }
    }

    /// <summary>
    /// Makes this process drop what a simulator reports on its own, such as that another app came to the front.
    ///
    /// CoreSimulator passes each report to `AXPTranslator`, which queues it for the main thread. Node never runs that queue, so
    /// every report would stay for good, with its data and the Mach voucher it came with: one more port for each app that is
    /// launched. Nothing here reads them, and neither framework has a switch for them.
    /// </summary>
    internal static void DropNotifications()
    {
        if (s_dropped)
        {
            return;
        }

        lock (s_dropTurn)
        {
            if (s_dropped)
            {
                return;
            }

            var translator = ObjC.TryClass("AXPTranslator");
            if (translator != 0)
            {
                // A version whose method is gone, or takes something else, keeps what it has: a leak is better than a crash.
                var handler = ObjC.InstanceMethod(translator, "handleNotification:data:associatedObject:");
                if (handler != 0 && TakesANotification(handler))
                {
                    _ = ObjC.SetImplementation(handler, Marshal.GetFunctionPointerForDelegate(s_ignore));
                }
            }

            s_dropped = true;
        }
    }

    /// <summary>Whether a method takes an unsigned 64-bit integer and two objects, and answers nothing.</summary>
    internal static bool TakesANotification(nint method)
    {
        string[] takes = ["@", ":", "Q", "@", "@"];
        return ObjC.ReturnType(method) == "v"
            && ObjC.ArgumentsCount(method) == takes.Length
            && Enumerable.Range(0, takes.Length).All(at => ObjC.ArgumentType(method, (uint)at) == takes[at]);
    }

    internal static bool ServesTheDock(string process) => process == "DockFolderViewService";

    internal static bool DrawsDrags(string process) => process == "druid";

    private static bool IsRemote(Element element) => element.Kind == Kinds.Remote;

    private static void Ignore(nint self, nint selector, ulong notification, nint data, nint associated) { }

    private static App AppOf(Id element) => new(element, ProcessOf(element));

    private static int ProcessOf(Id element) =>
        ObjC.Guard("reading an element's process id", () => ObjC.Send(element, "pid").Int);

    private static long Whole(Id value) =>
        ObjC.IsKind(value, "NSNumber") ? ObjC.Guarded<long>(() => ObjC.Send(value, "longLongValue").Long) : 0;

    private static string Text(Id value)
    {
        if (ObjC.Text(value) is { } text)
        {
            return text;
        }

        return ObjC.IsKind(value, "NSNumber")
            ? ObjC.Guarded(() => ObjC.Text(ObjC.Send(value, "stringValue").Id)) ?? string.Empty
            : string.Empty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NsRect(double X, double Y, double Width, double Height);

    private static Rect RectOf(Id value)
    {
        if (!ObjC.IsKind(value, "NSValue") || !ObjC.Responds(value, "rectValue"))
        {
            return default;
        }

        var buffer = Marshal.AllocHGlobal(32);
        try
        {
            ObjC.Send(value, "getValue:", buffer);
            var rect = Marshal.PtrToStructure<NsRect>(buffer);
            // An element with no place on the screen is at infinity, which JSON has no word for.
            return
                double.IsFinite(rect.X)
                && double.IsFinite(rect.Y)
                && double.IsFinite(rect.Width)
                && double.IsFinite(rect.Height)
                ? new Rect(rect.X, rect.Y, rect.Width, rect.Height)
                : default;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static Point? PointOf(Id value)
    {
        if (!ObjC.IsKind(value, "NSValue") || !ObjC.Responds(value, "pointValue"))
        {
            return null;
        }

        var reply = ObjC.Send(value, "pointValue");
        return new Point(BitConverter.Int64BitsToDouble(reply.Low), BitConverter.Int64BitsToDouble(reply.High));
    }

    internal static Element ReadElement(Id attributes, uint depth)
    {
        Id? Get(long attribute) => ObjC.Send(attributes, "objectForKey:", ObjC.Number(attribute)).Id;
        string Read(long attribute) => Get(attribute) is { } value ? Text(value) : string.Empty;
        var traits = Get(Attribute.Traits) is { } traitsValue ? unchecked((ulong)Whole(traitsValue)) : 0;
        var cls = Read(Attribute.BaseType);
        var frame = Get(Attribute.Frame) is { } frameValue ? RectOf(frameValue) : default;
        // One that has none, such as a menu's button, says that it is at zero.
        var activation =
            Get(Attribute.ActivationPoint) is { } activationValue
            && PointOf(activationValue) is { } point
            && point != default
            && frame.Contains(point)
                ? new Point(point.X - frame.X, point.Y - frame.Y)
                : (Point?)null;
        var automation = Get(Attribute.AutomationType) is { } automationValue
            ? unchecked((ushort)Whole(automationValue))
            : (ushort)0;
        return new Element
        {
            Depth = depth,
            Kind = Tree.ElementKind(automation, traits, cls),
            Traits = traits,
            Frame = frame,
            Activation = activation,
            Class = cls,
            Label = Read(Attribute.Label),
            Identifier = Read(Attribute.Identifier),
            Value = Read(Attribute.Value),
            Placeholder = Read(Attribute.Placeholder),
            Address = Read(Attribute.Address),
            InTransition = Get(Attribute.InTransition) is { } inTransition && Whole(inTransition) == 1,
        };
    }
}
