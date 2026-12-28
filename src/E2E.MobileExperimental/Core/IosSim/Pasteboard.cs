// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.IosSim;

/// <summary>
/// The simulator's clipboard, through a pasteboard of its own on this Mac, so the user's clipboard is never touched.
/// Upstream's <c>ios_sim/pasteboard.rs</c>.
/// </summary>
internal sealed class Pasteboard : IDisposable
{
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    private const string Plus =
        "/Library/Developer/PrivateFrameworks/CoreSimulator.framework/Versions/A/Frameworks/SimPasteboardPlus.framework/SimPasteboardPlus";

    private const string TextType = "public.utf8-plain-text";

    /// <summary>How many links a text is pushed over.</summary>
    private const int Links = 3;

    /// <summary>How long the simulator gets to answer, first and when it is asked again.</summary>
    private static readonly TimeSpan[] s_answers = [TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(750)];

    /// <summary>How long the text may take to follow the change that clears the clipboard for it. It took 15 ms on a busy Mac.</summary>
    private static readonly TimeSpan s_fills = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan s_look = TimeSpan.FromMilliseconds(2);

    private readonly Device _device;
    private Link _link;

    private Pasteboard(Device device, Link link)
    {
        _device = device;
        _link = link;
    }

    public static Pasteboard Connect(Device device) => new(device, Link.Connect(device));

    /// <summary>Writes the text, and returns once the simulator has it.</summary>
    public void Write(string text, AtomicBool touched, Call call) =>
        PushUntilTaken(
            ref _link,
            () => Link.Connect(_device),
            touched,
            call,
            link => link.Put(text),
            link => link.Holds(text, call)
        );

    /// <summary>Null when the clipboard holds no text.</summary>
    public string? Read(Call call)
    {
        if (!_link.Pull(s_answers[1], call))
        {
            // An empty clipboard may bring no change, and neither does a link that broke. What was put there last is no answer,
            // and a new link starts with nothing.
            var link = Link.Connect(_device);
            _link.Dispose();
            _link = link;
            _link.Pull(s_answers[1], call);
        }

        return call.Until(s_fills, s_look, () => _link.Text());
    }

    public void Dispose() => _link.Dispose();

    /// <summary>
    /// The simulator can have the text before a call learns that it has. A link can break after its first message, with no
    /// error, and then nothing that is pushed over it arrives, so each further push goes over a new one.
    /// </summary>
    internal static void PushUntilTaken<TLink>(
        ref TLink link,
        Func<TLink> renew,
        AtomicBool touched,
        Call call,
        Action<TLink> push,
        Func<TLink, bool> taken
    )
    {
        for (var tried = 0; tried < Links; tried++)
        {
            if (tried > 0)
            {
                var renewed = renew();
                (link as IDisposable)?.Dispose();
                link = renewed;
            }

            var current = link;
            Worker.Change(touched, call, () => push(current));
            if (taken(current))
            {
                return;
            }
        }

        throw new DriverFailureException(DriverFailure.Engine("the simulator's clipboard did not take the text"));
    }

    private sealed class Link : IDisposable
    {
        private readonly Id _local;
        private readonly Id _remote;

        private Link(Id local, Id remote)
        {
            _local = local;
            _remote = remote;
        }

        public static Link Connect(Device device)
        {
            ObjC.Load(AppKit);
            ObjC.Load(Plus);
            var listener = ObjC.Class("SimPasteboardPlus.SimPasteboardInterfaceListener");
            var service = ObjC.Guard("the clipboard service", () =>
                ObjC.Text(ObjC.Send(listener, "machServiceName").Id)
            );
            using var port = device.Lookup(service ?? string.Empty);
            return ObjC.Guard("connecting to the clipboard", () =>
            {
                var local = ObjC.Send(ObjC.Class("NSPasteboard"), "pasteboardWithUniqueName").Id!;
                var type = ObjC.Class("SimPasteboardPlus.SimPasteboardInterface");
                // `alloc` and `init` hand over the reference they make, which `Id.Own` takes.
                var allocated = ObjC.Send(type, "alloc").Object;
                var remote = Id.Own(
                    ObjC.Send(
                        allocated,
                        "initWithConnectingToPort:managingPasteboard:delegate:delegateQueue:",
                        port.IntoName(),
                        local,
                        (nint)0,
                        ObjC.Queue()
                    ).Object
                );
                return new Link(
                    local,
                    remote
                        ?? throw new DriverFailureException(
                            DriverFailure.Engine("the simulator's clipboard refused the connection")
                        )
                );
            });
        }

        public void Put(string text) => ObjC.Guard("writing the clipboard", () =>
            {
                ObjC.Send(_local, "clearContents");
                if (!ObjC.Send(_local, "setString:forType:", ObjC.Ns(text), ObjC.Ns(TextType)).Bool)
                {
                    throw new DriverFailureException(
                        DriverFailure.Engine("this Mac refused the text for the clipboard")
                    );
                }

                ObjC.Send(_remote, "push");
            });

        /// <summary>Whether the simulator answers with the text. Without an answer, what is read is what was put there just now.</summary>
        public bool Holds(string text, Call call) =>
            s_answers.Any(limit => Pull(limit, call) && (Text() ?? string.Empty) == text);

        /// <summary>Asks the simulator for its clipboard, and answers whether it came.</summary>
        public bool Pull(TimeSpan limit, Call call)
        {
            var before = Changes();
            ObjC.Guard("reading the clipboard", () =>
            {
                ObjC.Send(_remote, "pull");
            });
            // An empty clipboard may bring no change to wait for.
            return call.Until(limit, s_look, () => Changes() != before ? new object() : null) is not null;
        }

        public string? Text() =>
            ObjC.Guard("reading the clipboard", () =>
                ObjC.Text(ObjC.Send(_local, "stringForType:", ObjC.Ns(TextType)).Id)
            );

        [SlopwatchSuppress("SW003", "As upstream: a pasteboard that cannot be let go of is left behind")]
        public void Dispose()
        {
            try
            {
                ObjC.Guard("letting go of the clipboard", () =>
                {
                    ObjC.Send(_local, "releaseGlobally");
                });
            }
            catch (DriverFailureException)
            {
                // Nothing to do about it.
            }
        }

        private long Changes() => ObjC.Guarded<long>(() => ObjC.Send(_local, "changeCount").Long);
    }
}
