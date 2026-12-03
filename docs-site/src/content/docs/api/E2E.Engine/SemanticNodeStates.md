---
title: "SemanticNodeStates"
description: "Upstream's SemanticNode.states: the boolean states the platform reports. A null flag is absent: the platform does not say. Readonly is present only on a node..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SemanticNodeStates"
  hidden: true
---

<a id="E2E_Engine_SemanticNodeStates"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SemanticNodeStates : IEquatable<SemanticNodeStates>
```


Upstream's `SemanticNode.states`: the boolean states the platform reports. A null flag is absent: the platform does not say.
[Readonly](#E2E_Engine_SemanticNodeStates_Readonly) is present only on a node that has a read-only state. [Empty](#E2E_Engine_SemanticNodeStates_Empty) is whether the node holds nothing, reported on
the nodes `Locate` returns, never in an observation, and never on a secure field.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SemanticNodeStates&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/SpiContract.cs)

## Constructors

<a id="E2E_Engine_SemanticNodeStates__ctor_"></a>
<a id="E2E_Engine_SemanticNodeStates__ctor_System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__System_Nullable_System_Boolean__"></a>

### SemanticNodeStates(bool?, bool?, bool?, bool?, bool?, bool?, bool?, bool?, bool?, bool?)


```csharp
public SemanticNodeStates(bool? Secure = null, bool? Hidden = null, bool? Checked = null, bool? Disabled = null, bool? Selected = null, bool? Expanded = null, bool? Pressed = null, bool? Focused = null, bool? Readonly = null, bool? Empty = null)
```


Upstream's `SemanticNode.states`: the boolean states the platform reports. A null flag is absent: the platform does not say.
[Readonly](#E2E_Engine_SemanticNodeStates_Readonly) is present only on a node that has a read-only state. [Empty](#E2E_Engine_SemanticNodeStates_Empty) is whether the node holds nothing, reported on
the nodes `Locate` returns, never in an observation, and never on a secure field.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Secure` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Hidden` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Checked` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Disabled` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Selected` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Expanded` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Pressed` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Focused` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Readonly` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `Empty` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Engine_SemanticNodeStates_Checked_"></a>
<a id="E2E_Engine_SemanticNodeStates_Checked"></a>

### Checked


```csharp
public bool? Checked { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Disabled_"></a>
<a id="E2E_Engine_SemanticNodeStates_Disabled"></a>

### Disabled


```csharp
public bool? Disabled { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Empty_"></a>
<a id="E2E_Engine_SemanticNodeStates_Empty"></a>

### Empty


```csharp
public bool? Empty { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Expanded_"></a>
<a id="E2E_Engine_SemanticNodeStates_Expanded"></a>

### Expanded


```csharp
public bool? Expanded { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Focused_"></a>
<a id="E2E_Engine_SemanticNodeStates_Focused"></a>

### Focused


```csharp
public bool? Focused { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Hidden_"></a>
<a id="E2E_Engine_SemanticNodeStates_Hidden"></a>

### Hidden


```csharp
public bool? Hidden { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Pressed_"></a>
<a id="E2E_Engine_SemanticNodeStates_Pressed"></a>

### Pressed


```csharp
public bool? Pressed { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Readonly_"></a>
<a id="E2E_Engine_SemanticNodeStates_Readonly"></a>

### Readonly


```csharp
public bool? Readonly { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Secure_"></a>
<a id="E2E_Engine_SemanticNodeStates_Secure"></a>

### Secure


```csharp
public bool? Secure { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_SemanticNodeStates_Selected_"></a>
<a id="E2E_Engine_SemanticNodeStates_Selected"></a>

### Selected


```csharp
public bool? Selected { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
