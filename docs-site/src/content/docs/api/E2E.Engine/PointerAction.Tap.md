---
title: "PointerAction.Tap"
description: "A tap at the point. Pointer is Mouse when the test called click({ position }) rather than tap({ position }) or screen.tapAt(). Upstream's pointer?: 'mouse'."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointerAction.Tap"
  hidden: true
---

<a id="E2E_Engine_PointerAction_Tap"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record PointerAction.Tap : PointerAction, IEquatable<PointerAction>, IEquatable<PointerAction.Tap>
```


A tap at the point. [Pointer](#E2E_Engine_PointerAction_Tap_Pointer) is [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) when the test called `click({ position })` rather than
`tap({ position })` or `screen.tapAt()`. Upstream's `pointer?: 'mouse'`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PointerAction](/api/E2E.Engine/PointerAction/)

**Implements:** [IEquatable&lt;PointerAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PointerAction.Tap&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PointerAction.cs)

## Constructors

<a id="E2E_Engine_PointerAction_Tap__ctor_"></a>
<a id="E2E_Engine_PointerAction_Tap__ctor_System_Nullable_E2E_Engine_TapPointer__"></a>

### Tap(TapPointer?)


```csharp
public Tap(TapPointer? Pointer = null)
```


A tap at the point. [Pointer](#E2E_Engine_PointerAction_Tap_Pointer) is [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) when the test called `click({ position })` rather than
`tap({ position })` or `screen.tapAt()`. Upstream's `pointer?: 'mouse'`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pointer` | `TapPointer?` |  |

## Properties

<a id="E2E_Engine_PointerAction_Tap_Pointer_"></a>
<a id="E2E_Engine_PointerAction_Tap_Pointer"></a>

### Pointer


```csharp
public TapPointer? Pointer { get; init; }
```


**Value:** `TapPointer?`
