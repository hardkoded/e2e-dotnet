---
title: "EnginePressOptions"
description: "Upstream's EnginePressOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "EnginePressOptions"
  hidden: true
---

<a id="E2E_Engine_EnginePressOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EnginePressOptions : IEquatable<EnginePressOptions>
```


Upstream's `EnginePressOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EnginePressOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Constructors

<a id="E2E_Engine_EnginePressOptions__ctor_"></a>
<a id="E2E_Engine_EnginePressOptions__ctor_System_String_"></a>

### EnginePressOptions(string)


```csharp
public EnginePressOptions(string Key)
```


Upstream's `EnginePressOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_EnginePressOptions_Key_"></a>
<a id="E2E_Engine_EnginePressOptions_Key"></a>

### Key


```csharp
public string Key { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EnginePressOptions_Modifiers_"></a>
<a id="E2E_Engine_EnginePressOptions_Modifiers"></a>

### Modifiers


```csharp
public IReadOnlyList<KeyModifier>? Modifiers { get; init; }
```


Modifiers held for the key.

**Value:** [IReadOnlyList&lt;KeyModifier&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
