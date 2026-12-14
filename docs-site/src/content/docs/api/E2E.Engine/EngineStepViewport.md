---
title: "EngineStepViewport"
description: "What a successful step records as its viewport: positive integer dimensions and a finite positive scale."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepViewport"
  hidden: true
---

<a id="E2E_Engine_EngineStepViewport"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStepViewport : IEquatable<EngineStepViewport>
```


What a successful step records as its viewport: positive integer dimensions and a finite positive scale.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStepViewport&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Constructors

<a id="E2E_Engine_EngineStepViewport__ctor_"></a>
<a id="E2E_Engine_EngineStepViewport__ctor_System_Int32_System_Int32_System_Double_"></a>

### EngineStepViewport(int, int, double)


```csharp
public EngineStepViewport(int Width, int Height, double Scale)
```


What a successful step records as its viewport: positive integer dimensions and a finite positive scale.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Width` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Height` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Scale` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Engine_EngineStepViewport_Height_"></a>
<a id="E2E_Engine_EngineStepViewport_Height"></a>

### Height


```csharp
public int Height { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_EngineStepViewport_Scale_"></a>
<a id="E2E_Engine_EngineStepViewport_Scale"></a>

### Scale


```csharp
public double Scale { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_EngineStepViewport_Width_"></a>
<a id="E2E_Engine_EngineStepViewport_Width"></a>

### Width


```csharp
public int Width { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
