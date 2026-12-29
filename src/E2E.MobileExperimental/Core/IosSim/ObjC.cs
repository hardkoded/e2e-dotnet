// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Text;

namespace E2E.MobileExperimental.Core.IosSim;

// The Objective-C runtime, with every failure turned into a `DriverFailure`. Upstream's `ios_sim/objc.rs`.
//
// CoreSimulator, its proxies, and the accessibility classes are private: a selector that a new Xcode dropped raises an
// exception, which would end the process. So every message goes out through `ObjC.Send`, which raises it here instead.

/// <summary>An Objective-C object this process holds a reference to. Upstream's <c>Id</c>, a <c>Retained&lt;AnyObject&gt;</c>.</summary>
internal sealed class Id
{
    private Id(nint handle) => Handle = handle;

    public nint Handle { get; }

    /// <summary>Takes a reference of its own, or answers null for nil.</summary>
    public static Id? Retain(nint handle)
    {
        if (handle == 0)
        {
            return null;
        }

        ObjC.Retain(handle);
        return new Id(handle);
    }

    /// <summary>
    /// Takes over the reference an <c>alloc</c>, <c>init</c>, or <c>new</c> made, or answers null for nil. Upstream's
    /// <c>Retained::from_raw</c>.
    /// </summary>
    public static Id? Own(nint handle) => handle == 0 ? null : new Id(handle);

    ~Id()
    {
        ObjC.ReleaseInPool(Handle);
    }
}

/// <summary>One argument of a message, as the bytes of its C value. .NET-only: <c>msg_send!</c> takes them typed.</summary>
internal readonly struct Arg
{
    private Arg(long value, object? keep = null)
    {
        Value = value;
        Keep = keep;
    }

    public long Value { get; }

    /// <summary>What must not be collected while the message is on its way.</summary>
    public object? Keep { get; }

    public static implicit operator Arg(nint value) => new((long)value);

    public static implicit operator Arg(Id? value) => new(value?.Handle ?? 0, keep: value);

    public static implicit operator Arg(bool value) => new(value ? 1 : 0);

    public static implicit operator Arg(byte value) => new((long)value);

    public static implicit operator Arg(int value) => new((long)value);

    public static implicit operator Arg(uint value) => new((long)value);

    public static implicit operator Arg(long value) => new(value);

    public static implicit operator Arg(ulong value) => new(unchecked((long)value));

    public static implicit operator Arg(double value) => new(BitConverter.DoubleToInt64Bits(value));
}

/// <summary>What a message answered, as the bytes of its C value.</summary>
internal readonly record struct Reply(long Low, long High)
{
    public nint Object => (nint)Low;

    public Id? Id => IosSim.Id.Retain(Object);

    /// <summary>A <c>BOOL</c>, which is one byte.</summary>
    public bool Bool => (Low & 0xff) != 0;

    public int Int => unchecked((int)Low);

    public uint UInt => unchecked((uint)Low);

    public long Long => Low;

    public ulong ULong => unchecked((ulong)Low);

    public float Float => BitConverter.Int32BitsToSingle(Int);

    public double Double => BitConverter.Int64BitsToDouble(Low);

    /// <summary>A structure of two doubles, such as an <c>NSSize</c>.</summary>
    public (double Width, double Height) Size => (Double, BitConverter.Int64BitsToDouble(High));
}

/// <summary>An Objective-C exception. Only <see cref="ObjC.Guard{T}"/> turns it into a failure; anywhere else it is a bug.</summary>
internal sealed class ObjCException(string reason) : Exception(reason);

internal static class ObjC
{
    private const string ObjCPath = "/usr/lib/libobjc.A.dylib";
    private const string SystemPath = "/usr/lib/libSystem.B.dylib";
    private const string FoundationPath = "/System/Library/Frameworks/Foundation.framework/Foundation";

    private static readonly Lazy<nint> s_foundation = new(
        () => NativeLibrary.Load(FoundationPath),
        LazyThreadSafetyMode.PublicationOnly
    );

    /// <summary>The user-interactive queue, so that an answer from the simulator never waits behind background work.</summary>
    public static nint Queue()
    {
        const nint UserInteractive = 0x21;
        return dispatch_get_global_queue(UserInteractive, 0);
    }

    /// <summary>The clock input events are stamped with.</summary>
    public static ulong UptimeNs()
    {
        const int UptimeRaw = 8;
        return clock_gettime_nsec_np(UptimeRaw);
    }

    public static void Load(string path)
    {
        try
        {
            NativeLibrary.Load(path);
        }
        catch (Exception error) when (error is DllNotFoundException or BadImageFormatException)
        {
            throw new DriverFailureException(DriverFailure.Engine($"could not load {path}: {error.Message}"));
        }
    }

    /// <summary>The class of this name, as a handle.</summary>
    public static nint Class(string name)
    {
        var found = TryClass(name);
        return found != 0
            ? found
            : throw new DriverFailureException(DriverFailure.Engine($"the class {name} is missing"));
    }

    public static nint TryClass(string name) => LookUpClass(name);

    /// <summary>Whether instances of the class answer the selector.</summary>
    public static bool HasInstanceMethod(nint type, string selector) => InstanceMethod(type, selector) != 0;

    public static nint InstanceMethod(nint type, string selector) => class_getInstanceMethod(type, Selector(selector));

    public static uint ArgumentsCount(nint method) => method_getNumberOfArguments(method);

    public static string? ReturnType(nint method) => CopyType(method_copyReturnType(method));

    public static string? ArgumentType(nint method, uint at) => CopyType(method_copyArgumentType(method, at));

    public static nint SetImplementation(nint method, nint implementation) =>
        method_setImplementation(method, implementation);

    public static void Retain(nint handle) => objc_retain(handle);

    public static void ReleaseInPool(nint handle) =>
        AutoreleasePool(() =>
        {
            objc_release(handle);
            return true;
        });

    /// <summary>Upstream's <c>autoreleasepool</c>.</summary>
    public static T AutoreleasePool<T>(Func<T> work)
    {
        // Nothing autoreleases where there is no runtime.
        if (!OperatingSystem.IsMacOS())
        {
            return work();
        }

        var pool = objc_autoreleasePoolPush();
        try
        {
            return work();
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// Sends a message, and raises <see cref="ObjCException"/> where it raised an Objective-C exception. A message to nil
    /// answers zero. .NET-only: <c>msg_send!</c>.
    /// </summary>
    public static Reply Send(nint receiver, string selector, params ReadOnlySpan<Arg> arguments)
    {
        if (receiver == 0)
        {
            return default;
        }

        _ = s_foundation.Value;
        var send = ObjCShim.Send;
        var message = Selector(selector);
        // Two words for each argument, the widest value a message here takes, and two more for what it answers.
        var values = new long[(arguments.Length * 2) + 2];
        for (var index = 0; index < arguments.Length; index++)
        {
            values[index * 2] = arguments[index].Value;
        }

        var answer = arguments.Length * 2;
        var held = GCHandle.Alloc(values, GCHandleType.Pinned);
        try
        {
            var start = held.AddrOfPinnedObject();
            var reason = send(receiver, message, start, arguments.Length, start + (answer * sizeof(long)));
            if (reason != 0)
            {
                var text = TextOf(reason);
                objc_release(reason);
                throw new ObjCException(text ?? "nil");
            }

            foreach (var argument in arguments)
            {
                GC.KeepAlive(argument.Keep);
            }

            return new Reply(values[answer], values[answer + 1]);
        }
        finally
        {
            held.Free();
        }
    }

    public static Reply Send(Id receiver, string selector, params ReadOnlySpan<Arg> arguments)
    {
        var reply = Send(receiver.Handle, selector, arguments);
        GC.KeepAlive(receiver);
        return reply;
    }

    /// <summary>
    /// Runs <paramref name="work"/>, and answers a failure when it raises an Objective-C exception. Any other exception goes on
    /// through it, as a Rust panic does.
    /// </summary>
    public static T Guard<T>(string what, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (ObjCException exception)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{what} raised an exception: {exception.Message}"));
        }
    }

    public static void Guard(string what, Action work) => Guard(what, () =>
        {
            work();
            return true;
        });

    /// <summary><see cref="Guard{T}"/> for a value that is only worth having, such as a name in a message.</summary>
    public static T? Guarded<T>(Func<T?> work)
    {
        try
        {
            return Guard("a read", work);
        }
        catch (DriverFailureException)
        {
            return default;
        }
    }

    public static Id Ns(string text)
    {
        var characters = Marshal.StringToHGlobalUni(text);
        try
        {
            return Send(Class("NSString"), "stringWithCharacters:length:", characters, (long)text.Length).Id!;
        }
        finally
        {
            Marshal.FreeHGlobal(characters);
        }
    }

    public static Id Number(bool value) => Send(Class("NSNumber"), "numberWithBool:", value).Id!;

    public static Id Number(int value) => Send(Class("NSNumber"), "numberWithInt:", value).Id!;

    public static Id Number(long value) => Send(Class("NSNumber"), "numberWithLongLong:", value).Id!;

    public static bool IsKind(Id value, string type) => Send(value, "isKindOfClass:", Class(type)).Bool;

    public static bool Responds(Id value, string selector) =>
        Guarded<bool>(() => Send(value, "respondsToSelector:", Selector(selector)).Bool);

    /// <summary>The text of an <c>NSString</c>, or null for anything else. Upstream's <c>downcast_ref::&lt;NSString&gt;</c>.</summary>
    public static string? Text(Id? value) =>
        value is not null && IsKind(value, "NSString") ? TextOf(value.Handle) : null;

    /// <summary>A string property, null when it is nil.</summary>
    public static string? StringOf(Id value, string selector) => Guarded(() => Text(Send(value, selector).Id));

    public static Id Dict(params ReadOnlySpan<(string Key, Id Value)> pairs)
    {
        var dictionary = Send(Class("NSMutableDictionary"), "dictionary").Id!;
        foreach (var (key, value) in pairs)
        {
            Send(dictionary, "setObject:forKey:", value, Ns(key));
        }

        return dictionary;
    }

    public static Id Strings(IEnumerable<string> items)
    {
        var array = Send(Class("NSMutableArray"), "array").Id!;
        foreach (var item in items)
        {
            Send(array, "addObject:", Ns(item));
        }

        return array;
    }

    /// <summary>The items of an array, or none for nil.</summary>
    public static IEnumerable<Id> Items(Id? array)
    {
        if (array is null)
        {
            yield break;
        }

        var count = Send(array, "count").Long;
        for (var index = 0L; index < count; index++)
        {
            if (Send(array, "objectAtIndex:", index).Id is { } item)
            {
                yield return item;
            }
        }
    }

    public static Id? AsDict(Id? value) => value is not null && IsKind(value, "NSDictionary") ? value : null;

    public static Id? Entry(Id dictionary, string key) => Send(dictionary, "objectForKey:", Ns(key)).Id;

    public static Id? Entry(Id dictionary, Id key) => Send(dictionary, "objectForKey:", key).Id;

    public static string? EntryText(Id dictionary, string key) => Text(Entry(dictionary, key));

    public static Id FileUrl(string path) => Send(Class("NSURL"), "fileURLWithPath:", Ns(path)).Id!;

    /// <summary>Null for text that is no URL.</summary>
    public static Id? Url(string text) => Send(Class("NSURL"), "URLWithString:", Ns(text)).Id;

    /// <summary>A path out of a value that is a file URL, or the text of one.</summary>
    public static string? PathOf(Id value)
    {
        if (IsKind(value, "NSURL"))
        {
            return Text(Send(value, "path").Id);
        }

        if (Text(value) is not { } text)
        {
            return null;
        }

        if (!text.StartsWith("file:", StringComparison.Ordinal))
        {
            return text;
        }

        return Url(text) is { } url ? Text(Send(url, "path").Id) : null;
    }

    /// <summary>What an <c>NSError</c> says, its causes included.</summary>
    public static string ErrorText(Id error) =>
        Guarded(() =>
        {
            var said = new List<string>();
            Id? next = error;
            while (next is { } current)
            {
                next = null;
                if (said.Count > 6)
                {
                    break;
                }

                var info = AsDict(Send(current, "userInfo").Id);
                Add(Text(Send(current, "localizedDescription").Id));
                if (info is not null)
                {
                    Add(EntryText(info, "NSLocalizedFailureReason"));
                    next = Entry(info, "NSUnderlyingError");
                }
            }

            return string.Join(": ", said);

            void Add(string? text)
            {
                var trimmed = text?.Trim().TrimEnd('.');
                if (
                    !string.IsNullOrEmpty(trimmed)
                    && !said.Exists(known => known.Contains(trimmed, StringComparison.Ordinal))
                )
                {
                    said.Add(trimmed);
                }
            }
        }) ?? string.Empty;

    /// <summary>The failure behind an <c>error:</c> argument.</summary>
    public static DriverFailureException Failure(string what, Id? error) =>
        new(DriverFailure.Engine(error is null ? $"{what} failed, and gave no reason" : $"{what}: {ErrorText(error)}"));

    /// <summary><paramref name="value"/> from a method that answers nil and an error.</summary>
    public static Id SomeOr(Id? value, string what, Id? error) => value ?? throw Failure(what, error);

    public static void OkOr(bool done, string what, Id? error)
    {
        if (!done)
        {
            throw Failure(what, error);
        }
    }

    /// <summary>
    /// Sends a message that takes an <c>error:</c> last, and answers what it answered and the error it left.
    /// .NET-only: an out argument of a span of arguments.
    /// </summary>
    public static (Reply Reply, Id? Error) SendError(Id receiver, string selector, params ReadOnlySpan<Arg> arguments)
    {
        var (reply, error) = SendError(receiver.Handle, selector, arguments);
        GC.KeepAlive(receiver);
        return (reply, error);
    }

    public static (Reply Reply, Id? Error) SendError(nint receiver, string selector, params ReadOnlySpan<Arg> arguments)
    {
        var slot = Marshal.AllocHGlobal(nint.Size);
        try
        {
            Marshal.WriteIntPtr(slot, 0);
            Arg[] all = [.. arguments, slot];
            var reply = Send(receiver, selector, all);
            return (reply, Id.Retain(Marshal.ReadIntPtr(slot)));
        }
        finally
        {
            Marshal.FreeHGlobal(slot);
        }
    }

    /// <summary>Calls a method that answers <c>BOOL</c> and takes an <c>error:</c> last, inside <see cref="Guard{T}"/>. Upstream's <c>attempt!</c>.</summary>
    public static void Attempt(string what, Id receiver, string selector, params ReadOnlySpan<Arg> arguments)
    {
        Arg[] copy = [.. arguments];
        Guard(what, () =>
        {
            var (reply, error) = SendError(receiver, selector, copy);
            OkOr(reply.Bool, what, error);
        });
    }

    private static nint LookUpClass(string name)
    {
        _ = s_foundation.Value;
        var bytes = Utf8(name);
        return objc_getClass(bytes);
    }

    public static nint Selector(string name) => sel_registerName(Utf8(name));

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + '\0');

    private static string? CopyType(nint pointer)
    {
        if (pointer == 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringAnsi(pointer);
        }
        finally
        {
            free(pointer);
        }
    }

    private static string? TextOf(nint text) =>
        text == 0 ? null : Marshal.PtrToStringUTF8(MsgSend(text, Selector("UTF8String")));

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint objc_getClass(byte[] name);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint sel_registerName(byte[] name);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint class_getInstanceMethod(nint type, nint selector);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint method_getNumberOfArguments(nint method);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint method_copyReturnType(nint method);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint method_copyArgumentType(nint method, uint at);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint method_setImplementation(nint method, nint implementation);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint objc_retain(nint value);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void objc_release(nint value);

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjCPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(ObjCPath, EntryPoint = "objc_msgSend")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint MsgSend(nint receiver, nint selector);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint dispatch_get_global_queue(nint identifier, nint flags);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern ulong clock_gettime_nsec_np(int clock);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void free(nint pointer);
#pragma warning restore SYSLIB1054
}
