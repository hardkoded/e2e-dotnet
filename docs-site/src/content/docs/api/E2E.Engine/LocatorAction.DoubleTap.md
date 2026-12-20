---
title: "LocatorAction.DoubleTap"
description: "A double tap. Modifiers are held for both clicks, as for LocatorAction.Tap. Pointer is Mouse when the test called dblclick() or click({ count: 2 })."
editUrl: false
prev: false
next: false
sidebar:
  label: "LocatorAction.DoubleTap"
  hidden: true
---

<a id="E2E_Engine_LocatorAction_DoubleTap"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record LocatorAction.DoubleTap : LocatorAction, IEquatable<LocatorAction>, IEquatable<LocatorAction.DoubleTap>
```


A double tap. `Modifiers` are held for both clicks, as for [LocatorAction.Tap](/api/E2E.Engine/LocatorAction.Tap/). `Pointer` is
[Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) when the test called `dblclick()` or `click({ count: 2 })`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [LocatorAction](/api/E2E.Engine/LocatorAction/)

**Implements:** [IEquatable&lt;LocatorAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;LocatorAction.DoubleTap&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Constructors

<a id="E2E_Engine_LocatorAction_DoubleTap__ctor_"></a>
<a id="E2E_Engine_LocatorAction_DoubleTap__ctor_System_Collections_Generic_IReadOnlyList_E2E_Engine_KeyModifier__System_Nullable_E2E_Engine_TapPointer__"></a>

### `DoubleTap(IReadOnlyList<KeyModifier>?, TapPointer?)`


```csharp
public DoubleTap(IReadOnlyList<KeyModifier>? Modifiers = null, TapPointer? Pointer = null)
```


A double tap. `Modifiers` are held for both clicks, as for [LocatorAction.Tap](/api/E2E.Engine/LocatorAction.Tap/). `Pointer` is
[Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) when the test called `dblclick()` or `click({ count: 2 })`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Modifiers` | [IReadOnlyList&lt;KeyModifier&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `Pointer` | `TapPointer?` |  |

## Properties

<a id="E2E_Engine_LocatorAction_DoubleTap_Modifiers_"></a>
<a id="E2E_Engine_LocatorAction_DoubleTap_Modifiers"></a>

### Modifiers


```csharp
public IReadOnlyList<KeyModifier>? Modifiers { get; init; }
```


**Value:** [IReadOnlyList&lt;KeyModifier&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_LocatorAction_DoubleTap_Pointer_"></a>
<a id="E2E_Engine_LocatorAction_DoubleTap_Pointer"></a>

### Pointer


```csharp
public TapPointer? Pointer { get; init; }
```


**Value:** `TapPointer?`
