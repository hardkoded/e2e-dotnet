---
title: "RecordedTarget"
description: "RecordedTarget in E2E."
editUrl: false
prev: false
next: false
sidebar:
  label: "RecordedTarget"
  hidden: true
---

<a id="E2E_RecordedTarget"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class RecordedTarget
```


**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Cache/StepCache.cs)

## Properties

<a id="E2E_RecordedTarget_ActionLabel_"></a>
<a id="E2E_RecordedTarget_ActionLabel"></a>

### ActionLabel


```csharp
public string? ActionLabel { get; set; }
```


Upstream's `actionLabel`. See [ActionLabel](/api/E2E/RecordedAction/#E2E_RecordedAction_ActionLabel).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_ActionLabelPattern_"></a>
<a id="E2E_RecordedTarget_ActionLabelPattern"></a>

### ActionLabelPattern


```csharp
public string? ActionLabelPattern { get; set; }
```


Upstream's `actionLabelPattern`. See [ActionLabelPattern](/api/E2E/RecordedAction/#E2E_RecordedAction_ActionLabelPattern).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_AlertText_"></a>
<a id="E2E_RecordedTarget_AlertText"></a>

### AlertText


```csharp
public string? AlertText { get; set; }
```


Upstream's `alertText`. See [AlertText](/api/E2E/RecordedAction/#E2E_RecordedAction_AlertText).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_CountedOnEarlierLook_"></a>
<a id="E2E_RecordedTarget_CountedOnEarlierLook"></a>

### CountedOnEarlierLook


```csharp
public bool? CountedOnEarlierLook { get; set; }
```


Upstream's `countedOnEarlierLook` of the target descriptor: set when [Position](#E2E_RecordedTarget_Position) or [TwinsWithoutTestId](#E2E_RecordedTarget_TwinsWithoutTestId) was
counted on the look an earlier action of the same step had already run from, so replay does not stop on a lone match for that count.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_RecordedTarget_InputPurpose_"></a>
<a id="E2E_RecordedTarget_InputPurpose"></a>

### InputPurpose


```csharp
public string? InputPurpose { get; set; }
```


An anchor's input purpose, such as `password`. Null for `none`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Name_"></a>
<a id="E2E_RecordedTarget_Name"></a>

### Name


```csharp
public string? Name { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Placeholder_"></a>
<a id="E2E_RecordedTarget_Placeholder"></a>

### Placeholder


```csharp
public string? Placeholder { get; set; }
```


An anchor's placeholder.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Position_"></a>
<a id="E2E_RecordedTarget_Position"></a>

### Position


```csharp
public TracePosition? Position { get; set; }
```


Upstream's `position`: where the target stood among the controls its own description matched. See [Position](/api/E2E/RecordedAction/#E2E_RecordedAction_Position).

**Value:** [TracePosition](/api/E2E/TracePosition/)

<a id="E2E_RecordedTarget_Role_"></a>
<a id="E2E_RecordedTarget_Role"></a>

### Role


```csharp
public string? Role { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Selector_"></a>
<a id="E2E_RecordedTarget_Selector"></a>

### Selector


```csharp
public string? Selector { get; set; }
```


The target descriptor's structural selector, provenance only (see [Selector](/api/E2E/RecordedAction/#E2E_RecordedAction_Selector)). Anchors never set it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_States_"></a>
<a id="E2E_RecordedTarget_States"></a>

### States


```csharp
public List<string>? States { get; set; }
```


An anchor's `checked`, `expanded`, `pressed`, and `selected` states that are on. Null for none.

**Value:** [List&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1)

<a id="E2E_RecordedTarget_TestId_"></a>
<a id="E2E_RecordedTarget_TestId"></a>

### TestId


```csharp
public string? TestId { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Text_"></a>
<a id="E2E_RecordedTarget_Text"></a>

### Text


```csharp
public string? Text { get; set; }
```


An anchor's text when it differs from its name, with secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_TwinsWithoutTestId_"></a>
<a id="E2E_RecordedTarget_TwinsWithoutTestId"></a>

### TwinsWithoutTestId


```csharp
public bool? TwinsWithoutTestId { get; set; }
```


Upstream's `twinsWithoutTestId` of the target descriptor: set only on a target recorded by its test id when its other fields matched
other controls too. Replay falls back to those fields once the test id is gone; this tells it a lone match there is as likely a twin, so it
diverges instead. A target recorded before this field existed lacks it and is matched as it was.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_RecordedTarget_Value_"></a>
<a id="E2E_RecordedTarget_Value"></a>

### Value


```csharp
public string? Value { get; set; }
```


An anchor's value, with secrets redacted. Null for an empty or secure field.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_Within_"></a>
<a id="E2E_RecordedTarget_Within"></a>

### Within


```csharp
public string? Within { get; set; }
```


Upstream's `within`: the key of the container the target sat in. See [Within](/api/E2E/RecordedAction/#E2E_RecordedAction_Within).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_RecordedTarget_WithinTestId_"></a>
<a id="E2E_RecordedTarget_WithinTestId"></a>

### WithinTestId


```csharp
public string? WithinTestId { get; set; }
```


Upstream's `withinTestId`. See [WithinTestId](/api/E2E/RecordedAction/#E2E_RecordedAction_WithinTestId).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
