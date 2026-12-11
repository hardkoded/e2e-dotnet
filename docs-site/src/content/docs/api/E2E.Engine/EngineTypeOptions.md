---
title: "EngineTypeOptions"
description: "Upstream's EngineTypeOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineTypeOptions"
  hidden: true
---

<a id="E2E_Engine_EngineTypeOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineTypeOptions : IEquatable<EngineTypeOptions>
```


Upstream's `EngineTypeOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineTypeOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Constructors

<a id="E2E_Engine_EngineTypeOptions__ctor_"></a>
<a id="E2E_Engine_EngineTypeOptions__ctor_System_String_"></a>

### EngineTypeOptions(string)


```csharp
public EngineTypeOptions(string Text)
```


Upstream's `EngineTypeOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_EngineTypeOptions_Replace_"></a>
<a id="E2E_Engine_EngineTypeOptions_Replace"></a>

### Replace


```csharp
public bool Replace { get; init; }
```


Clears the field first.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineTypeOptions_Text_"></a>
<a id="E2E_Engine_EngineTypeOptions_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
