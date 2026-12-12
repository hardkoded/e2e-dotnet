// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>Win32's <c>VARIANT</c>, 24 bytes on a 64-bit process.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct Variant
{
    [FieldOffset(0)]
    public ushort Type;

    [FieldOffset(8)]
    public short Boolean;

    [FieldOffset(8)]
    public int Int32;

    [FieldOffset(8)]
    public double Double;

    [FieldOffset(8)]
    public nint Bstr;

    /// <summary>Reads the value and frees what the variant holds. Upstream's <c>take</c>.</summary>
    [SupportedOSPlatform("windows")]
    public unsafe Uia.Value Take()
    {
        const ushort empty = 0;
        const ushort int32 = 3;
        const ushort real = 5;
        const ushort bstr = 8;
        const ushort boolean = 11;
        Uia.Value value = Type switch
        {
            boolean => new Uia.Value.Bool(Boolean != 0),
            int32 => new Uia.Value.Int(Int32),
            real => new Uia.Value.Number(Double),
            bstr => new Uia.Value.Text(Bstr == 0 ? string.Empty : Marshal.PtrToStringBSTR(Bstr)),
            empty => new Uia.Value.Empty(),
            _ => new Uia.Value.Other(),
        };
        fixed (Variant* variant = &this)
        {
            _ = Native.VariantClear(variant);
        }

        return value;
    }
}

/// <summary>One element a snapshot read, which a ref names until its control goes.</summary>
internal sealed partial class Element
{
    /// <summary>The element's own window, when its control has one: a Win32 control does, a WPF or UWP one does not. Upstream's <c>native_window</c>.</summary>
    public nint? NativeWindow()
    {
        try
        {
            var window = CurrentNativeWindowHandle();
            return window is 0 or -1 ? null : window;
        }
        catch (ComError)
        {
            return null;
        }
    }

    /// <summary>Whether the element still stands for a control: the failure's <c>HRESULT</c> when it does not (<c>UIA_E_ELEMENTNOTAVAILABLE</c> for a control that went), else null. Upstream's <c>alive</c>.</summary>
    public int? Alive()
    {
        try
        {
            CurrentProcessId();
            return null;
        }
        catch (ComError error)
        {
            return error.Code;
        }
    }
}

/// <summary>
/// UI Automation: the one client object every thread shares, and the reading of a property's <c>VARIANT</c> and of a failed
/// call's <c>HRESULT</c>. Rust's <c>win/uia.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Uia
{
    /// <summary>
    /// How long UI Automation waits for an app to answer one request, in milliseconds. An app that does not answer in time fails
    /// the request with <c>UIA_E_TIMEOUT</c>, which reads as a stall the next read may get past.
    /// </summary>
    private const uint TransactionTimeoutMs = 2_000;

    /// <summary>How long UI Automation waits to reach an app's provider at all.</summary>
    private const uint ConnectionTimeoutMs = 2_000;

    public const int ElementNotEnabled = unchecked((int)0x8004_0200);
    public const int ElementNotAvailable = unchecked((int)0x8004_0201);
    public const int TimedOut = unchecked((int)0x8013_1505);
    public const int InvalidOperation = unchecked((int)0x8013_1509);

    /// <summary>The app's provider went away: its process ended, or the element's window was destroyed.</summary>
    private const int Disconnected = unchecked((int)0x8001_0108);

    private const int ObjectNotConnected = unchecked((int)0x8004_01FD);
    private const int ServerUnavailable = unchecked((int)0x8007_06BA);
    private const int CallRejected = unchecked((int)0x8001_0001);
    private const int RetryLater = unchecked((int)0x8001_010A);
    private const int NotImplemented = unchecked((int)0x8000_4001);
    private const int NoInterface = unchecked((int)0x8000_4002);

    private static UiAutomation? s_client;

    /// <summary>
    /// The UI Automation client, created once for the process. A creation that failed is not kept: the next call tries again.
    /// Two threads that both find none may both create one; the first kept is the one every caller gets.
    /// </summary>
    public static UiAutomation Automation()
    {
        if (s_client is { } shared)
        {
            return shared;
        }

        UiAutomation created;
        try
        {
            created = UiAutomation.Create();
        }
        catch (ComError error)
        {
            throw Failure.Refused(Codes.Internal, $"UI Automation could not be started: {error.Message}");
        }

        created.SetTimeouts(ConnectionTimeoutMs, TransactionTimeoutMs);
        return Interlocked.CompareExchange(ref s_client, created, null) ?? created;
    }

    /// <summary>Whether a failed call says the element, or the app behind it, is gone.</summary>
    public static bool Gone(int code) =>
        code is ElementNotAvailable or Disconnected or ObjectNotConnected or ServerUnavailable;

    /// <summary>Whether a failed call says the app did not answer in time, which a later call may get past.</summary>
    public static bool Stalled(int code) => code is TimedOut or CallRejected or RetryLater;

    /// <summary>Whether a failed call says the element does not take it at all.</summary>
    public static bool Unsupported(int code) => code is NotImplemented or NoInterface or InvalidOperation;

    /// <summary>The failure for a call that sent nothing: a stale ref for a gone element, a retryable stall for an app that did not answer, and a refusal otherwise.</summary>
    public static Failure Refused(ComError error, string what)
    {
        var code = error.Code;
        if (Gone(code))
        {
            return Failure.Refused(Codes.StaleRef, $"{what}: the element no longer exists");
        }

        if (Stalled(code))
        {
            return Failure
                .Refused(Codes.AppUnresponsive, $"{what}: the app did not answer in time")
                .WithDetails(Failure.Retryable);
        }

        if (code == ElementNotEnabled)
        {
            return Failure.Refused(Codes.ActionFailed, $"{what}: the control is disabled");
        }

        return Unsupported(code)
            ? Failure.Refused(Codes.ActionNotSupported, $"{what}: the control does not take it ({error.Message})")
            : Failure.Refused(Codes.ActionFailed, $"{what}: {error.Message}");
    }

    /// <summary>
    /// The failure for a call that may have reached the app: one that was refused outright (a disabled element, one that does not
    /// take the call) sent nothing; anything else may have. An element or app that went away during the call may have gone
    /// because of it (a button that closes its window), so that is no refusal.
    /// </summary>
    public static Failure Failed(ComError error, string what)
    {
        var code = error.Code;
        if (code == ElementNotEnabled || Unsupported(code))
        {
            return Refused(error, what);
        }

        return Gone(code)
            ? Refused(error, what).Delivered()
            : Failure.Unconfirmed(Codes.ActionFailed, $"{what}: {error.Message}");
    }

    /// <summary>A property's value, read out of its <c>VARIANT</c>.</summary>
    internal abstract record Value
    {
        public sealed record Empty : Value;

        public sealed record Bool(bool Flag) : Value;

        public sealed record Int(int Whole) : Value;

        public sealed record Number(double Real) : Value;

        public sealed record Text(string Units) : Value;

        /// <summary>A type the driver does not read, or the provider's "not supported" sentinel.</summary>
        public sealed record Other : Value;

        public string? AsText() => (this as Text)?.Units;

        public bool? AsBool() => (this as Bool)?.Flag;

        public int? AsInt() => (this as Int)?.Whole;

        public double? AsNumber() =>
            this switch
            {
                Number number => number.Real,
                Int whole => whole.Whole,
                _ => null,
            };
    }

    /// <summary>A property of an element as the cache read it.</summary>
    public static Value Cached(Element element, int property)
    {
        try
        {
            return element.GetCachedPropertyValue(property);
        }
        catch (ComError)
        {
            return new Value.Empty();
        }
    }

    /// <summary>A property of an element, read from the app now.</summary>
    public static Value Current(Element element, int property) => element.GetCurrentPropertyValue(property);
}
