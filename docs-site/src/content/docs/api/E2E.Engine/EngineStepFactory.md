---
title: "EngineStepFactory"
description: "The step builder Extend and Screen receive, bound to one handle (and screen). The function it returns records one step per call, resolves its budget, and pas..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepFactory"
  hidden: true
---

<a id="E2E_Engine_EngineStepFactory"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public abstract class EngineStepFactory
```


The step builder [Extend](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Extend) and [Screen](/api/E2E.Engine/EngineExtension/#E2E_Engine_EngineExtension_Screen) receive, bound to one handle (and screen).
The function it returns records one step per call, resolves its budget, and passes `run` the [EngineCall](/api/E2E.Engine/EngineCall/) first. Upstream's
`EngineStepFactory`. .NET-only shape: an overload per argument count, since C# has no variadic generics.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Methods

<a id="E2E_Engine_EngineStepFactory_Step_"></a>
<a id="E2E_Engine_EngineStepFactory_Step__1_E2E_Engine_EngineStepOptions_System_Func_E2E_Engine_EngineCall_System_Threading_Tasks_Task___0___"></a>

### `Step<TResult>(EngineStepOptions, Func<EngineCall, Task<TResult>>)`


```csharp
public abstract Func<Task<TResult>> Step<TResult>(EngineStepOptions options, Func<EngineCall, Task<TResult>> run)
```


A step without arguments.

**Type parameters**

| Name | Description |
| --- | --- |
| `TResult` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStepOptions](/api/E2E.Engine/EngineStepOptions/) |  |
| `run` | [Func&lt;EngineCall, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [Func&lt;Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1)

<a id="E2E_Engine_EngineStepFactory_Step__2_E2E_Engine_EngineStepOptions_System_Func_E2E_Engine_EngineCall___0_System_Threading_Tasks_Task___1___"></a>

### `Step<T1, TResult>(EngineStepOptions, Func<EngineCall, T1, Task<TResult>>)`


```csharp
public abstract Func<T1, Task<TResult>> Step<T1, TResult>(EngineStepOptions options, Func<EngineCall, T1, Task<TResult>> run)
```


A step of one argument.

**Type parameters**

| Name | Description |
| --- | --- |
| `T1` |  |
| `TResult` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStepOptions](/api/E2E.Engine/EngineStepOptions/) |  |
| `run` | [Func&lt;EngineCall, T1, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) |  |

**Returns:** [Func&lt;T1, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStepFactory_Step__3_E2E_Engine_EngineStepOptions_System_Func_E2E_Engine_EngineCall___0___1_System_Threading_Tasks_Task___2___"></a>

### `Step<T1, T2, TResult>(EngineStepOptions, Func<EngineCall, T1, T2, Task<TResult>>)`


```csharp
public abstract Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(EngineStepOptions options, Func<EngineCall, T1, T2, Task<TResult>> run)
```


A step of two arguments.

**Type parameters**

| Name | Description |
| --- | --- |
| `T1` |  |
| `T2` |  |
| `TResult` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineStepOptions](/api/E2E.Engine/EngineStepOptions/) |  |
| `run` | [Func&lt;EngineCall, T1, T2, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-4) |  |

**Returns:** [Func&lt;T1, T2, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)
