---
title: "LocatorAction.Swipe"
description: "Scrolls a scrollable node about three quarters of its height or width. The viewport swipe is SwipeAsync. Continuation marks a further viewport swipe in the s..."
editUrl: false
prev: false
next: false
sidebar:
  label: "LocatorAction.Swipe"
  hidden: true
---

<a id="E2E_Engine_LocatorAction_Swipe"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record LocatorAction.Swipe : LocatorAction, IEquatable<LocatorAction>, IEquatable<LocatorAction.Swipe>
```


Scrolls a scrollable node about three quarters of its height or width. The viewport swipe is `SwipeAsync`.
`Continuation` marks a further viewport swipe in the same `Screen.ScrollUntilVisibleAsync` search, after a fresh check of the
target: an engine can use it to shorten the wait between swipes. The first swipe, standalone swipes, and agent replay leave it &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;
(upstream's `continuation?: true`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [LocatorAction](/api/E2E.Engine/LocatorAction/)

**Implements:** [IEquatable&lt;LocatorAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;LocatorAction.Swipe&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Constructors

<a id="E2E_Engine_LocatorAction_Swipe__ctor_"></a>
<a id="E2E_Engine_LocatorAction_Swipe__ctor_E2E_Engine_ScrollDirection_System_Nullable_E2E_Engine_Momentum__System_Boolean_"></a>

### Swipe(ScrollDirection, Momentum?, bool)


```csharp
public Swipe(ScrollDirection Direction, Momentum? Momentum = null, bool Continuation = false)
```


Scrolls a scrollable node about three quarters of its height or width. The viewport swipe is `SwipeAsync`.
`Continuation` marks a further viewport swipe in the same `Screen.ScrollUntilVisibleAsync` search, after a fresh check of the
target: an engine can use it to shorten the wait between swipes. The first swipe, standalone swipes, and agent replay leave it &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;
(upstream's `continuation?: true`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `Momentum` | `Momentum?` |  |
| `Continuation` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Engine_LocatorAction_Swipe_Continuation_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Continuation"></a>

### Continuation


```csharp
public bool Continuation { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_LocatorAction_Swipe_Direction_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Direction"></a>

### Direction


```csharp
public ScrollDirection Direction { get; init; }
```


**Value:** [ScrollDirection](/api/E2E.Engine/ScrollDirection/)

<a id="E2E_Engine_LocatorAction_Swipe_Momentum_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Momentum"></a>

### Momentum


```csharp
public Momentum? Momentum { get; init; }
```


**Value:** `Momentum?`
