---
title: "SemanticNode"
description: "Upstream's SemanticNode (engine/contract.ts): one node of an engine's tree, in an observation and in what Locate answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "SemanticNode"
  hidden: true
---

<a id="E2E_Engine_SemanticNode"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SemanticNode : IEquatable<SemanticNode>
```


Upstream's `SemanticNode` (`engine/contract.ts`): one node of an engine's tree, in an observation and in what `Locate`
answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/SpiContract.cs)

## Constructors

<a id="E2E_Engine_SemanticNode__ctor_"></a>
<a id="E2E_Engine_SemanticNode__ctor_E2E_Engine_NodeRef_System_String_System_String_System_Collections_Generic_IReadOnlyList_E2E_Engine_SemanticNode__E2E_Engine_SemanticNodeStates_System_String_System_String_System_String_System_String_System_String_System_Nullable_System_Int32__System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__E2E_Engine_BoundingBox_System_Nullable_E2E_Engine_Point__System_String_System_Collections_Generic_IReadOnlyList_System_String__System_Nullable_System_Int32__"></a>

### `SemanticNode(NodeRef, string?, string?, IReadOnlyList<SemanticNode>?, SemanticNodeStates?, string?, string?, string?, string?, string?, int?, IReadOnlyDictionary<string, string>?, BoundingBox?, Point?, string?, IReadOnlyList<string>?, int?)`


```csharp
public SemanticNode(NodeRef Ref, string? Role = null, string? Name = null, IReadOnlyList<SemanticNode>? Children = null, SemanticNodeStates? States = null, string? Text = null, string? Value = null, string? Selection = null, string? TestId = null, string? InputPurpose = null, int? Level = null, IReadOnlyDictionary<string, string>? Attributes = null, BoundingBox? Rect = null, Point? Origin = null, string? Selector = null, IReadOnlyList<string>? FramePath = null, int? ChildrenOutOfView = null)
```


Upstream's `SemanticNode` (`engine/contract.ts`): one node of an engine's tree, in an observation and in what `Locate`
answers.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Ref` | [NodeRef](/api/E2E.Engine/NodeRef/) | Node reference, valid against the observation it came from. |
| `Role` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Semantic role. |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Accessible name, cut at [Name](/api/E2E.Engine/ObservationLimits/#E2E_Engine_ObservationLimits_Name). |
| `Children` | [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | Child nodes. |
| `States` | [SemanticNodeStates](/api/E2E.Engine/SemanticNodeStates/) | Boolean states the platform reports. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Visible text, cut at [Text](/api/E2E.Engine/ObservationLimits/#E2E_Engine_ObservationLimits_Text). |
| `Value` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Current input value; never reported for a secure field. |
| `Selection` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Text selected inside the node; absent when the selection is collapsed, and never reported for a secure field. |
| `TestId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The node's test id, when the platform gives it one. The `testId` query resolves against this field. |
| `InputPurpose` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What a field takes: `username`, `password`, `one-time-code`, `generic-secret`, or `none`. |
| `Level` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | Level of a heading node (`1` through `6` for a heading tag), or the one a list item, row, or tree item states; absent elsewhere. |
| `Attributes` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) | Platform attributes, what `getAttribute` reads. The `placeholder` query reads `placeholder` from here. |
| `Rect` | [BoundingBox](/api/E2E.Engine/BoundingBox/) | The node's box in the top-level viewport's CSS pixels. |
| `Origin` | `Point?` | The point an offset into the node is measured from, in `Rect`'s space, when it is not its top-left corner. |
| `Selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Platform selector that addresses this node within its own document, when the platform has one. |
| `FramePath` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | Enclosing nested-document chain as selectors of each boundary node, outermost first. |
| `ChildrenOutOfView` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | How many children the engine left out of `Children` because they lie wholly out of view, such as the rows of a long list scrolled away: a scroll brings them into a later observation. Null when the engine listed every child it read. The harness shows the count on the node's line, so a reader knows the list goes on. |

## Properties

<a id="E2E_Engine_SemanticNode_Attributes_"></a>
<a id="E2E_Engine_SemanticNode_Attributes"></a>

### Attributes


```csharp
public IReadOnlyDictionary<string, string>? Attributes { get; init; }
```


Platform attributes, what `getAttribute` reads. The `placeholder` query reads `placeholder` from here.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_SemanticNode_Children_"></a>
<a id="E2E_Engine_SemanticNode_Children"></a>

### Children


```csharp
public IReadOnlyList<SemanticNode>? Children { get; init; }
```


Child nodes.

**Value:** [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_SemanticNode_ChildrenOutOfView_"></a>
<a id="E2E_Engine_SemanticNode_ChildrenOutOfView"></a>

### ChildrenOutOfView


```csharp
public int? ChildrenOutOfView { get; init; }
```


How many children the engine left out of `Children` because they lie wholly out of view, such as the rows of a long list scrolled away: a scroll brings them into a later observation. Null when the engine listed every child it read. The harness shows the count on the node's line, so a reader knows the list goes on.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_SemanticNode_FramePath_"></a>
<a id="E2E_Engine_SemanticNode_FramePath"></a>

### FramePath


```csharp
public IReadOnlyList<string>? FramePath { get; init; }
```


Enclosing nested-document chain as selectors of each boundary node, outermost first.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_SemanticNode_InputPurpose_"></a>
<a id="E2E_Engine_SemanticNode_InputPurpose"></a>

### InputPurpose


```csharp
public string? InputPurpose { get; init; }
```


What a field takes: `username`, `password`, `one-time-code`, `generic-secret`, or `none`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Level_"></a>
<a id="E2E_Engine_SemanticNode_Level"></a>

### Level


```csharp
public int? Level { get; init; }
```


Level of a heading node (`1` through `6` for a heading tag), or the one a list item, row, or tree item states; absent elsewhere.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_SemanticNode_Name_"></a>
<a id="E2E_Engine_SemanticNode_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


Accessible name, cut at [Name](/api/E2E.Engine/ObservationLimits/#E2E_Engine_ObservationLimits_Name).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Origin_"></a>
<a id="E2E_Engine_SemanticNode_Origin"></a>

### Origin


```csharp
public Point? Origin { get; init; }
```


The point an offset into the node is measured from, in `Rect`'s space, when it is not its top-left corner.

**Value:** `Point?`

<a id="E2E_Engine_SemanticNode_Rect_"></a>
<a id="E2E_Engine_SemanticNode_Rect"></a>

### Rect


```csharp
public BoundingBox? Rect { get; init; }
```


The node's box in the top-level viewport's CSS pixels.

**Value:** [BoundingBox](/api/E2E.Engine/BoundingBox/)

<a id="E2E_Engine_SemanticNode_Ref_"></a>
<a id="E2E_Engine_SemanticNode_Ref"></a>

### Ref


```csharp
public NodeRef Ref { get; init; }
```


Node reference, valid against the observation it came from.

**Value:** [NodeRef](/api/E2E.Engine/NodeRef/)

<a id="E2E_Engine_SemanticNode_Role_"></a>
<a id="E2E_Engine_SemanticNode_Role"></a>

### Role


```csharp
public string? Role { get; init; }
```


Semantic role.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Selection_"></a>
<a id="E2E_Engine_SemanticNode_Selection"></a>

### Selection


```csharp
public string? Selection { get; init; }
```


Text selected inside the node; absent when the selection is collapsed, and never reported for a secure field.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Selector_"></a>
<a id="E2E_Engine_SemanticNode_Selector"></a>

### Selector


```csharp
public string? Selector { get; init; }
```


Platform selector that addresses this node within its own document, when the platform has one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_States_"></a>
<a id="E2E_Engine_SemanticNode_States"></a>

### States


```csharp
public SemanticNodeStates? States { get; init; }
```


Boolean states the platform reports.

**Value:** [SemanticNodeStates](/api/E2E.Engine/SemanticNodeStates/)

<a id="E2E_Engine_SemanticNode_TestId_"></a>
<a id="E2E_Engine_SemanticNode_TestId"></a>

### TestId


```csharp
public string? TestId { get; init; }
```


The node's test id, when the platform gives it one. The `testId` query resolves against this field.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Text_"></a>
<a id="E2E_Engine_SemanticNode_Text"></a>

### Text


```csharp
public string? Text { get; init; }
```


Visible text, cut at [Text](/api/E2E.Engine/ObservationLimits/#E2E_Engine_ObservationLimits_Text).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_SemanticNode_Value_"></a>
<a id="E2E_Engine_SemanticNode_Value"></a>

### Value


```csharp
public string? Value { get; init; }
```


Current input value; never reported for a secure field.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
