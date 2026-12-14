---
title: "EngineStepOptions"
description: "How one step EngineStepFactory builds is recorded and budgeted (upstream's EngineStepOptions). .NET-only shape: the callbacks take the step's arguments as an..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepOptions"
  hidden: true
---

<a id="E2E_Engine_EngineStepOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStepOptions : IEquatable<EngineStepOptions>
```


How one step [EngineStepFactory](/api/E2E.Engine/EngineStepFactory/) builds is recorded and budgeted (upstream's `EngineStepOptions`). .NET-only shape: the
callbacks take the step's arguments as an array, since C# has no variadic generics.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStepOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Properties

<a id="E2E_Engine_EngineStepOptions_Assertion_"></a>
<a id="E2E_Engine_EngineStepOptions_Assertion"></a>

### Assertion


```csharp
public bool Assertion { get; init; }
```


Whether the step is an assertion; a resource by default.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineStepOptions_Label_"></a>
<a id="E2E_Engine_EngineStepOptions_Label"></a>

### Label


```csharp
public Func<object?[], string>? Label { get; init; }
```


The step's label in reports and traces.

**Value:** [Func&lt;object\[\], string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStepOptions_Name_"></a>
<a id="E2E_Engine_EngineStepOptions_Name"></a>

### Name


```csharp
public required string Name { get; init; }
```


The step's API name in reports and traces, such as `context.goto`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineStepOptions_Timeout_"></a>
<a id="E2E_Engine_EngineStepOptions_Timeout"></a>

### Timeout


```csharp
public Func<object?[], EngineStepBudget?>? Timeout { get; init; }
```


The step's budget, read at invocation: null is the action timeout.

**Value:** [Func&lt;object\[\], EngineStepBudget&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStepOptions_Verifies_"></a>
<a id="E2E_Engine_EngineStepOptions_Verifies"></a>

### Verifies


```csharp
public bool? Verifies { get; init; }
```


The step verifies something; assertions do by default.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineStepOptions_Viewport_"></a>
<a id="E2E_Engine_EngineStepOptions_Viewport"></a>

### Viewport


```csharp
public Func<object?[], EngineStepViewport?>? Viewport { get; init; }
```


Read at invocation. A successful step records positive integer dimensions and a finite positive scale.

**Value:** [Func&lt;object\[\], EngineStepViewport&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
