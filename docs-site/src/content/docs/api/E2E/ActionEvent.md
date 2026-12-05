---
title: "ActionEvent"
description: "One completed action of an agent.act step, as OnAction receives it. Upstream types it as a union keyed by action; here the base event is a record and TapAtAc..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ActionEvent"
  hidden: true
---

<a id="E2E_ActionEvent"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public record ActionEvent : IEquatable<ActionEvent>
```


One completed action of an `agent.act` step, as [OnAction](/api/E2E/ActOptions/#E2E_ActOptions_OnAction) receives it. Upstream types it as a union
keyed by `action`; here the base event is a record and [TapAtActionEvent](/api/E2E/TapAtActionEvent/), [HoverAtActionEvent](/api/E2E/HoverAtActionEvent/), and
[DragAtActionEvent](/api/E2E/DragAtActionEvent/) carry the details of their action. Match on the type, or on [ActionName](#E2E_ActionEvent_ActionName), to read them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ActionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [DragAtActionEvent](/api/E2E/DragAtActionEvent/), [HoverAtActionEvent](/api/E2E/HoverAtActionEvent/), [SwipeAtActionEvent](/api/E2E/SwipeAtActionEvent/), [TapAtActionEvent](/api/E2E/TapAtActionEvent/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Agent.cs)

## Constructors

<a id="E2E_ActionEvent__ctor_"></a>
<a id="E2E_ActionEvent__ctor_System_Int32_System_String_System_String_E2E_ActionSource_"></a>

### ActionEvent(int, string, string, ActionSource)


```csharp
public ActionEvent(int Index, string Action, string Summary, ActionSource Source)
```


One completed action of an `agent.act` step, as [OnAction](/api/E2E/ActOptions/#E2E_ActOptions_OnAction) receives it. Upstream types it as a union
keyed by `action`; here the base event is a record and [TapAtActionEvent](/api/E2E/TapAtActionEvent/), [HoverAtActionEvent](/api/E2E/HoverAtActionEvent/), and
[DragAtActionEvent](/api/E2E/DragAtActionEvent/) carry the details of their action. Match on the type, or on [ActionName](#E2E_ActionEvent_ActionName), to read them.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | 1-based position in the step's action budget; a failed attempt uses a number too. |
| `Action` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The committed action, such as `tap` or `navigate`; a mutating project tool reads `tool:name`. |
| `Summary` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the action did, secrets redacted. |
| `Source` | [ActionSource](/api/E2E/ActionSource/) | Who chose the action. |

## Properties

<a id="E2E_ActionEvent_Action_"></a>
<a id="E2E_ActionEvent_Action"></a>

### Action


```csharp
public string Action { get; init; }
```


The committed action, such as `tap` or `navigate`; a mutating project tool reads `tool:name`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ActionEvent_ActionName_"></a>
<a id="E2E_ActionEvent_ActionName"></a>

### ActionName


```csharp
public ActionName ActionName { get; init; }
```


The action as a name, [Tool](/api/E2E/ActionName/#E2E_ActionName_Tool) for a mutating project tool. Upstream types `action` as `ActionName`; the string [Action](#E2E_ActionEvent_Action) stays for compatibility.

**Value:** [ActionName](/api/E2E/ActionName/)

<a id="E2E_ActionEvent_Index_"></a>
<a id="E2E_ActionEvent_Index"></a>

### Index


```csharp
public int Index { get; init; }
```


1-based position in the step's action budget; a failed attempt uses a number too.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ActionEvent_Source_"></a>
<a id="E2E_ActionEvent_Source"></a>

### Source


```csharp
public ActionSource Source { get; init; }
```


Who chose the action.

**Value:** [ActionSource](/api/E2E/ActionSource/)

<a id="E2E_ActionEvent_Summary_"></a>
<a id="E2E_ActionEvent_Summary"></a>

### Summary


```csharp
public string Summary { get; init; }
```


What the action did, secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ActionEvent_ToolName_"></a>
<a id="E2E_ActionEvent_ToolName"></a>

### ToolName


```csharp
public string? ToolName { get; init; }
```


The name of the project tool that ran, when [ActionName](#E2E_ActionEvent_ActionName) is [Tool](/api/E2E/ActionName/#E2E_ActionName_Tool); null otherwise.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
