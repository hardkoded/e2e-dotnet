---
title: "EngineKeyboard"
description: "Upstream's EngineKeyboard. Requires Observe: input to whatever holds focus."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineKeyboard"
  hidden: true
---

<a id="E2E_Engine_EngineKeyboard"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineKeyboard : IEquatable<EngineKeyboard>
```


Upstream's `EngineKeyboard`. Requires [Observe](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Observe): input to whatever holds focus.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineKeyboard&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineKeyboard_Dismiss_"></a>
<a id="E2E_Engine_EngineKeyboard_Dismiss"></a>

### Dismiss


```csharp
public Func<EngineCall, Task>? Dismiss { get; init; }
```


Hides an on-screen keyboard. Platforms without one leave it out.

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineKeyboard_Press_"></a>
<a id="E2E_Engine_EngineKeyboard_Press"></a>

### Press


```csharp
public Func<EnginePressOptions, EngineCall, Task>? Press { get; init; }
```


Sends one key, with optional held modifiers, to whatever holds focus. Required.

**Value:** [Func&lt;EnginePressOptions, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineKeyboard_Type_"></a>
<a id="E2E_Engine_EngineKeyboard_Type"></a>

### Type


```csharp
public Func<EngineTypeOptions, EngineCall, Task>? Type { get; init; }
```


Types into the focused field through the platform's keyboard path. `NOT_ACTIONABLE` when nothing that accepts text has focus. Required.

**Value:** [Func&lt;EngineTypeOptions, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)
