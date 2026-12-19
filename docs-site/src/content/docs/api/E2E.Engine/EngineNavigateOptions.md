---
title: "EngineNavigateOptions"
description: "Upstream's EngineNavigateOptions: the URL as the test or the agent wrote it, and the engine-specific options of Screen.NavigateAsync(url, options). Options i..."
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


Upstream's `EngineNavigateOptions`: the URL as the test or the agent wrote it, and the engine-specific options of
`Screen.NavigateAsync(url, options)`. [Options](#E2E_Engine_EngineNavigateOptions_Options) is the options object a test passed (core reads
[Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) from it); null when the call passed none or only a timeout.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineNavigateOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Constructors

<a id="E2E_Engine_EngineNavigateOptions__ctor_"></a>
<a id="E2E_Engine_EngineNavigateOptions__ctor_System_String_System_Object_"></a>

### EngineNavigateOptions(string, object?)


```csharp
public EngineNavigateOptions(string Url, object? Options = null)
```


Upstream's `EngineNavigateOptions`: the URL as the test or the agent wrote it, and the engine-specific options of
`Screen.NavigateAsync(url, options)`. [Options](#E2E_Engine_EngineNavigateOptions_Options) is the options object a test passed (core reads
[Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) from it); null when the call passed none or only a timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The path or URL to open. |
| `Options` | [object](https://learn.microsoft.com/dotnet/api/system.object) | The test's options object when it carries engine-specific members; the engine validates it and rejects a member it does not take. |

## Properties

<a id="E2E_Engine_EngineNavigateOptions_Options_"></a>
<a id="E2E_Engine_EngineNavigateOptions_Options"></a>

### Options


```csharp
public object? Options { get; init; }
```


The test's options object when it carries engine-specific members; the engine validates it and rejects a member it does not take.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineNavigateOptions_Url_"></a>
<a id="E2E_Engine_EngineNavigateOptions_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


The path or URL to open.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
