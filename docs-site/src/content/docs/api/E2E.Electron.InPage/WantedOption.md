---
title: "WantedOption"
description: "The option selectOption names: by label (the default), value, or position. Upstream's WantedOption."
editUrl: false
prev: false
next: false
sidebar:
  label: "WantedOption"
  hidden: true
---

<a id="E2E_Electron_InPage_WantedOption"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record WantedOption : IEquatable<WantedOption>
```


The option `selectOption` names: by label (the default), value, or position. Upstream's `WantedOption`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WantedOption&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Properties

<a id="E2E_Electron_InPage_WantedOption_Index_"></a>
<a id="E2E_Electron_InPage_WantedOption_Index"></a>

### Index


```csharp
[JsonPropertyName("index")]
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public int? Index { get; init; }
```


The option's position.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_InPage_WantedOption_Label_"></a>
<a id="E2E_Electron_InPage_WantedOption_Label"></a>

### Label


```csharp
[JsonPropertyName("label")]
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public string? Label { get; init; }
```


The option's label.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_WantedOption_Value_"></a>
<a id="E2E_Electron_InPage_WantedOption_Value"></a>

### Value


```csharp
[JsonPropertyName("value")]
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public string? Value { get; init; }
```


The option's value.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
