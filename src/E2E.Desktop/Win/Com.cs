// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>A COM call that failed, with its <c>HRESULT</c>. .NET-only: the <c>windows</c> crate's <c>Error</c>.</summary>
internal sealed class ComError(int code) : Exception(Marshal.GetPInvokeErrorMessage(code).Trim())
{
    public int Code { get; } = code;
}

/// <summary>
/// One COM interface pointer, called through its vtable and released once nothing holds it. The pointers are only used from
/// threads in the multithreaded apartment (<see cref="Mod.PrepareThread"/>), where UI Automation's client objects are
/// free-threaded. .NET-only: the slots are those of <c>UIAutomationClient.h</c>, which Rust reaches through the <c>windows</c> crate.
/// </summary>
[SupportedOSPlatform("windows")]
internal abstract unsafe class ComObject(nint pointer)
{
    /// <summary><c>E_POINTER</c>: a call that succeeded and handed back nothing.</summary>
    private const int NoPointer = unchecked((int)0x8000_4003);

    public nint Pointer { get; } = pointer;

    ~ComObject()
    {
        if (Pointer != 0)
        {
            Marshal.Release(Pointer);
        }
    }

    protected void* Slot(int index) => (*(void***)Pointer)[index];

    /// <summary>Throws for a failed <c>HRESULT</c>, and keeps this object alive until the call has returned.</summary>
    protected void Check(int result)
    {
        GC.KeepAlive(this);
        if (result < 0)
        {
            throw new ComError(result);
        }
    }

    protected void Call(int slot) => Check(((delegate* unmanaged<nint, int>)Slot(slot))(Pointer));

    protected int Int(int slot)
    {
        int value = 0;
        Check(((delegate* unmanaged<nint, int*, int>)Slot(slot))(Pointer, &value));
        return value;
    }

    protected bool Bool(int slot) => Int(slot) != 0;

    protected double Double(int slot)
    {
        double value = 0;
        Check(((delegate* unmanaged<nint, double*, int>)Slot(slot))(Pointer, &value));
        return value;
    }

    protected nint Out(int slot)
    {
        nint value = 0;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(slot))(Pointer, &value));
        return value;
    }

    protected string Bstr(int slot)
    {
        var value = Out(slot);
        if (value == 0)
        {
            return string.Empty;
        }

        try
        {
            return Marshal.PtrToStringBSTR(value);
        }
        finally
        {
            Marshal.FreeBSTR(value);
        }
    }

    protected static nint Required(nint value) => value != 0 ? value : throw new ComError(NoPointer);
}

/// <summary><c>IUIAutomation</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class UiAutomation(nint pointer) : ComObject(pointer)
{
    private static readonly Guid s_classId = new("e22ad333-b25f-460c-83d0-0581107395c9");
    private static readonly Guid s_interfaceId = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
    private static readonly Guid s_interfaceId2 = new("34723aff-0c9d-49d0-9896-7ab52df8cd8a");

    /// <summary>A new <c>CUIAutomation8</c> client.</summary>
    public static UiAutomation Create()
    {
        const uint inProcess = 1;
        nint instance = 0;
        var classId = s_classId;
        var interfaceId = s_interfaceId;
        var result = Native.CoCreateInstance(&classId, 0, inProcess, &interfaceId, &instance);
        return result < 0 ? throw new ComError(result) : new UiAutomation(Required(instance));
    }

    /// <summary>Sets <c>IUIAutomation2</c>'s connection and transaction timeouts, where the client has them.</summary>
    public void SetTimeouts(uint connectionMs, uint transactionMs)
    {
        if (Marshal.QueryInterface(Pointer, in s_interfaceId2, out var timed) < 0)
        {
            return;
        }

        _ = ((delegate* unmanaged<nint, uint, int>)(*(void***)timed)[61])(timed, connectionMs);
        _ = ((delegate* unmanaged<nint, uint, int>)(*(void***)timed)[63])(timed, transactionMs);
        Marshal.Release(timed);
        GC.KeepAlive(this);
    }

    public Element ElementFromHandle(nint window)
    {
        nint element = 0;
        Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(6))(Pointer, window, &element));
        return new Element(Required(element));
    }

    public Element ElementFromPoint(NativePoint point)
    {
        nint element = 0;
        Check(((delegate* unmanaged<nint, NativePoint, nint*, int>)Slot(7))(Pointer, point, &element));
        return new Element(Required(element));
    }

    public Element ElementFromHandleBuildCache(nint window, CacheRequest cache)
    {
        nint element = 0;
        Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)Slot(10))(Pointer, window, cache.Pointer, &element));
        GC.KeepAlive(cache);
        return new Element(Required(element));
    }

    public TreeWalker ControlViewWalker() => new(Required(Out(14)));

    public Condition ControlViewCondition() => new(Required(Out(18)));

    public CacheRequest CreateCacheRequest() => new(Required(Out(20)));
}

/// <summary><c>IUIAutomationCondition</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class Condition(nint pointer) : ComObject(pointer);

/// <summary><c>IUIAutomationCacheRequest</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class CacheRequest(nint pointer) : ComObject(pointer)
{
    public void AddProperty(int property) => Check(((delegate* unmanaged<nint, int, int>)Slot(3))(Pointer, property));
}

/// <summary><c>IUIAutomationTreeWalker</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class TreeWalker(nint pointer) : ComObject(pointer)
{
    public Element GetParentElement(Element element)
    {
        nint parent = 0;
        Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(3))(Pointer, element.Pointer, &parent));
        GC.KeepAlive(element);
        return new Element(Required(parent));
    }
}

/// <summary><c>IUIAutomationElementArray</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class ElementArray(nint pointer) : ComObject(pointer)
{
    public int Length() => Int(3);

    public Element GetElement(int index)
    {
        nint element = 0;
        Check(((delegate* unmanaged<nint, int, nint*, int>)Slot(4))(Pointer, index, &element));
        return new Element(Required(element));
    }
}

/// <summary><c>IUIAutomationElement</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class Element(nint pointer) : ComObject(pointer)
{
    public const int ScopeChildren = 0x2;
    public const int ScopeDescendants = 0x4;

    public void SetFocus() => Call(3);

    public ElementArray FindAll(int scope, Condition condition)
    {
        nint found = 0;
        Check(((delegate* unmanaged<nint, int, nint, nint*, int>)Slot(6))(Pointer, scope, condition.Pointer, &found));
        GC.KeepAlive(condition);
        return new ElementArray(Required(found));
    }

    public ElementArray FindAllBuildCache(int scope, Condition condition, CacheRequest cache)
    {
        nint found = 0;
        Check(
            ((delegate* unmanaged<nint, int, nint, nint, nint*, int>)Slot(8))(
                Pointer,
                scope,
                condition.Pointer,
                cache.Pointer,
                &found
            )
        );
        GC.KeepAlive(condition);
        GC.KeepAlive(cache);
        return new ElementArray(Required(found));
    }

    public Uia.Value GetCurrentPropertyValue(int property) => Property(10, property);

    public Uia.Value GetCachedPropertyValue(int property) => Property(12, property);

    private Uia.Value Property(int slot, int property)
    {
        var variant = default(Variant);
        Check(((delegate* unmanaged<nint, int, Variant*, int>)Slot(slot))(Pointer, property, &variant));
        return variant.Take();
    }

    /// <summary>A control pattern of this element, or null when it does not offer it.</summary>
    public T? Pattern<T>(int pattern, Guid interfaceId, Func<nint, T> wrap)
        where T : ComObject
    {
        nint found = 0;
        var result = ((delegate* unmanaged<nint, int, Guid*, nint*, int>)Slot(14))(
            Pointer,
            pattern,
            &interfaceId,
            &found
        );
        GC.KeepAlive(this);
        return result < 0 || found == 0 ? null : wrap(found);
    }

    /// <summary>As <see cref="Pattern{T}"/>, throwing for a call that failed.</summary>
    public T RequirePattern<T>(int pattern, Guid interfaceId, Func<nint, T> wrap)
        where T : ComObject
    {
        nint found = 0;
        Check(((delegate* unmanaged<nint, int, Guid*, nint*, int>)Slot(14))(Pointer, pattern, &interfaceId, &found));
        return wrap(Required(found));
    }

    public int CurrentProcessId() => Int(20);

    public bool CurrentHasKeyboardFocus() => Bool(26);

    public bool CurrentIsKeyboardFocusable() => Bool(27);

    public bool CurrentIsEnabled() => Bool(28);

    public nint CurrentNativeWindowHandle() => Out(36);

    public NativeRect CurrentBoundingRectangle() => Rectangle(43);

    public string CurrentProviderDescription() => Bstr(51);

    public nint CachedNativeWindowHandle() => Out(68);

    public NativeRect CachedBoundingRectangle() => Rectangle(75);

    private NativeRect Rectangle(int slot)
    {
        var rect = default(NativeRect);
        Check(((delegate* unmanaged<nint, NativeRect*, int>)Slot(slot))(Pointer, &rect));
        return rect;
    }
}

/// <summary><c>IUIAutomationInvokePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class InvokePattern(nint pointer) : ComObject(pointer)
{
    public void Invoke() => Call(3);
}

/// <summary><c>IUIAutomationTogglePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class TogglePattern(nint pointer) : ComObject(pointer)
{
    public void Toggle() => Call(3);

    public int CurrentToggleState() => Int(4);
}

/// <summary><c>IUIAutomationSelectionItemPattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class SelectionItemPattern(nint pointer) : ComObject(pointer)
{
    public void Select() => Call(3);

    public bool CurrentIsSelected() => Bool(6);
}

/// <summary><c>IUIAutomationExpandCollapsePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ExpandCollapsePattern(nint pointer) : ComObject(pointer)
{
    public void Expand() => Call(3);

    public void Collapse() => Call(4);

    public int CurrentExpandCollapseState() => Int(5);
}

/// <summary><c>IUIAutomationValuePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class ValuePattern(nint pointer) : ComObject(pointer)
{
    public void SetValue(string value)
    {
        var text = Marshal.StringToBSTR(value);
        try
        {
            Check(((delegate* unmanaged<nint, nint, int>)Slot(3))(Pointer, text));
        }
        finally
        {
            Marshal.FreeBSTR(text);
        }
    }

    public bool CurrentIsReadOnly() => Bool(5);
}

/// <summary><c>IUIAutomationRangeValuePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class RangeValuePattern(nint pointer) : ComObject(pointer)
{
    public void SetValue(double value) => Check(((delegate* unmanaged<nint, double, int>)Slot(3))(Pointer, value));
}

/// <summary><c>IUIAutomationScrollItemPattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ScrollItemPattern(nint pointer) : ComObject(pointer)
{
    public void ScrollIntoView() => Call(3);
}

/// <summary><c>IUIAutomationScrollPattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class ScrollPattern(nint pointer) : ComObject(pointer)
{
    public void SetScrollPercent(double horizontal, double vertical) =>
        Check(((delegate* unmanaged<nint, double, double, int>)Slot(4))(Pointer, horizontal, vertical));

    public double CurrentHorizontalScrollPercent() => Double(5);

    public double CurrentVerticalScrollPercent() => Double(6);

    public double CurrentHorizontalViewSize() => Double(7);

    public double CurrentVerticalViewSize() => Double(8);

    public bool CurrentHorizontallyScrollable() => Bool(9);

    public bool CurrentVerticallyScrollable() => Bool(10);
}

/// <summary><c>IUIAutomationTextPattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class TextPattern(nint pointer) : ComObject(pointer)
{
    public TextRange DocumentRange() => new(Required(Out(7)));
}

/// <summary><c>IUIAutomationTextRange</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class TextRange(nint pointer) : ComObject(pointer)
{
    public void Select() => Call(16);
}

/// <summary><c>IUIAutomationLegacyIAccessiblePattern</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class LegacyAccessiblePattern(nint pointer) : ComObject(pointer)
{
    public void Select(int flags) => Check(((delegate* unmanaged<nint, int, int>)Slot(3))(Pointer, flags));

    public void DoDefaultAction() => Call(4);

    public void SetValue(string value)
    {
        fixed (char* text = value)
        {
            Check(((delegate* unmanaged<nint, char*, int>)Slot(5))(Pointer, text));
        }
    }

    public string CurrentDefaultAction() => Bstr(15);
}
