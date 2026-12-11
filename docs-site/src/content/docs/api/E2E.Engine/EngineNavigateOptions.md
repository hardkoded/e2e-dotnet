---
title: "EngineNavigateOptions"
description: "Upstream's EngineNavigateOptions: the URL as the test or the agent wrote it."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineNavigateOptions"
  hidden: true
---

<a id="E2E_Engine_EngineNavigateOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineNavigateOptions : IEquatable<EngineNavigateOptions>
```


Upstream's `EngineNavigateOptions`: the URL as the test or the agent wrote it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineNavigateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Constructors

<a id="E2E_Engine_EngineNavigateOptions__ctor_"></a>
<a id="E2E_Engine_EngineNavigateOptions__ctor_System_String_"></a>

### EngineNavigateOptions(string)


```csharp
public EngineNavigateOptions(string Url)
```


Upstream's `EngineNavigateOptions`: the URL as the test or the agent wrote it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_EngineNavigateOptions_Url_"></a>
<a id="E2E_Engine_EngineNavigateOptions_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
