---
title: "EngineEvent.PageError"
description: "An error nothing in the app caught. Upstream's { type: 'pageError' }."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.PageError"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_PageError"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.PageError : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.PageError>
```


An error nothing in the app caught. Upstream's `{ type: 'pageError' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.PageError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_PageError__ctor_"></a>
<a id="E2E_Engine_EngineEvent_PageError__ctor_System_String_"></a>

### PageError(string)


```csharp
public PageError(string Text)
```


An error nothing in the app caught. Upstream's `{ type: 'pageError' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error. |

## Properties

<a id="E2E_Engine_EngineEvent_PageError_Text_"></a>
<a id="E2E_Engine_EngineEvent_PageError_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The error.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
