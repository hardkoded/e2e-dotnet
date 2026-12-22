---
title: "RawNode"
description: "One agent-device snapshot node as this engine reads it: the fields agent-device's SnapshotNode carries that the projection uses, every one optional, since th..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawNode"
  hidden: true
---

<a id="E2E_Mobile_RawNode"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record RawNode : IEquatable<RawNode>
```


One agent-device snapshot node as this engine reads it: the fields agent-device's `SnapshotNode`
carries that the projection uses, every one optional, since the projection tolerates each one missing
(a fixture, a producer that does not read it). A flag that is null is unavailable, not false.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawNode&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/RawNode.cs)

## Properties

<a id="E2E_Mobile_RawNode_AppName_"></a>
<a id="E2E_Mobile_RawNode_AppName"></a>

### AppName


```csharp
public string? AppName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_BundleId_"></a>
<a id="E2E_Mobile_RawNode_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Checked_"></a>
<a id="E2E_Mobile_RawNode_Checked"></a>

### Checked


```csharp
public bool? Checked { get; init; }
```


The checked state of a checkable control (switch, checkbox, radio); null means not checkable or unavailable.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_ContentDescription_"></a>
<a id="E2E_Mobile_RawNode_ContentDescription"></a>

### ContentDescription


```csharp
public string? ContentDescription { get; init; }
```


The Android content description when it is not already the label.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Depth_"></a>
<a id="E2E_Mobile_RawNode_Depth"></a>

### Depth


```csharp
public int? Depth { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_RawNode_Editable_"></a>
<a id="E2E_Mobile_RawNode_Editable"></a>

### Editable


```csharp
public bool? Editable { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Enabled_"></a>
<a id="E2E_Mobile_RawNode_Enabled"></a>

### Enabled


```csharp
public bool? Enabled { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Focused_"></a>
<a id="E2E_Mobile_RawNode_Focused"></a>

### Focused


```csharp
public bool? Focused { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Heading_"></a>
<a id="E2E_Mobile_RawNode_Heading"></a>

### Heading


```csharp
public bool? Heading { get; init; }
```


The accessibility heading flag an app set on the node.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_HiddenContentAbove_"></a>
<a id="E2E_Mobile_RawNode_HiddenContentAbove"></a>

### HiddenContentAbove


```csharp
public bool? HiddenContentAbove { get; init; }
```


Whether agent-device reports content hidden above the scroll container; null when the capture does not say.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_HiddenContentBelow_"></a>
<a id="E2E_Mobile_RawNode_HiddenContentBelow"></a>

### HiddenContentBelow


```csharp
public bool? HiddenContentBelow { get; init; }
```


Whether agent-device reports content hidden below the scroll container; null when the capture does not say.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_HintShowing_"></a>
<a id="E2E_Mobile_RawNode_HintShowing"></a>

### HintShowing


```csharp
public bool? HintShowing { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Hittable_"></a>
<a id="E2E_Mobile_RawNode_Hittable"></a>

### Hittable


```csharp
public bool? Hittable { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Identifier_"></a>
<a id="E2E_Mobile_RawNode_Identifier"></a>

### Identifier


```csharp
public string? Identifier { get; init; }
```


The accessibility identifier (iOS) or resource id (Android).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Index_"></a>
<a id="E2E_Mobile_RawNode_Index"></a>

### Index


```csharp
public int? Index { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_RawNode_KeyboardOwned_"></a>
<a id="E2E_Mobile_RawNode_KeyboardOwned"></a>

### KeyboardOwned


```csharp
public bool? KeyboardOwned { get; init; }
```


Whether agent-device marked the node as the soft keyboard's own (its suggestion bar, its dock); null when the capture does not say.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Kind_"></a>
<a id="E2E_Mobile_RawNode_Kind"></a>

### Kind


```csharp
public string? Kind { get; init; }
```


The role agent-device itself presents for the node, when it publishes one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Label_"></a>
<a id="E2E_Mobile_RawNode_Label"></a>

### Label


```csharp
public string? Label { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_ParentIndex_"></a>
<a id="E2E_Mobile_RawNode_ParentIndex"></a>

### ParentIndex


```csharp
public int? ParentIndex { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_RawNode_Password_"></a>
<a id="E2E_Mobile_RawNode_Password"></a>

### Password


```csharp
public bool? Password { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Placeholder_"></a>
<a id="E2E_Mobile_RawNode_Placeholder"></a>

### Placeholder


```csharp
public string? Placeholder { get; init; }
```


The placeholder text of a text field (the Android hint), whether or not the field is showing it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Rect_"></a>
<a id="E2E_Mobile_RawNode_Rect"></a>

### Rect


```csharp
public Rect? Rect { get; init; }
```


**Value:** `Rect?`

<a id="E2E_Mobile_RawNode_Ref_"></a>
<a id="E2E_Mobile_RawNode_Ref"></a>

### Ref


```csharp
public string? Ref { get; init; }
```


The agent-device ref, with or without its `@` prefix.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Role_"></a>
<a id="E2E_Mobile_RawNode_Role"></a>

### Role


```csharp
public string? Role { get; init; }
```


The fallback some platforms send instead of [Type](#E2E_Mobile_RawNode_Type).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_RoleDescription_"></a>
<a id="E2E_Mobile_RawNode_RoleDescription"></a>

### RoleDescription


```csharp
public string? RoleDescription { get; init; }
```


The localized role description an app set beside the native class, verbatim (`Tab`, `Tab List`, `Link`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Scrollable_"></a>
<a id="E2E_Mobile_RawNode_Scrollable"></a>

### Scrollable


```csharp
public bool? Scrollable { get; init; }
```


Whether Android marked the view as scrollable; null when the capture does not say.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Selected_"></a>
<a id="E2E_Mobile_RawNode_Selected"></a>

### Selected


```csharp
public bool? Selected { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_Text_"></a>
<a id="E2E_Mobile_RawNode_Text"></a>

### Text


```csharp
public string? Text { get; init; }
```


The Android node's text. An empty string is a described field with no text; null is a node that reports none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Type_"></a>
<a id="E2E_Mobile_RawNode_Type"></a>

### Type


```csharp
public string? Type { get; init; }
```


The platform class: `NavigationBar` on iOS, `android.widget.TextView` on Android.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_Value_"></a>
<a id="E2E_Mobile_RawNode_Value"></a>

### Value


```csharp
public string? Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawNode_VisibleToUser_"></a>
<a id="E2E_Mobile_RawNode_VisibleToUser"></a>

### VisibleToUser


```csharp
public bool? VisibleToUser { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_RawNode_WindowTitle_"></a>
<a id="E2E_Mobile_RawNode_WindowTitle"></a>

### WindowTitle


```csharp
public string? WindowTitle { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
