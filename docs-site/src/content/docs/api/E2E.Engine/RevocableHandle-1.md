---
title: "RevocableHandle<T>"
description: "A value a handle drives until the handle is disposed: Value throws INVALID_STATE from the first dispose on, so a stale handle never reaches a surface the wor..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RevocableHandle<T>"
  hidden: true
---

<a id="E2E_Engine_RevocableHandle_1"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class RevocableHandle<T> where T : class
```


A value a handle drives until the handle is disposed: `Value` throws `INVALID_STATE` from the first dispose on, so a stale
handle never reaches a surface the worker hands to the next one. Upstream's `RevocableHandle` (`engine/revocable.ts`), whose
`revocableHandle` is the constructor. .NET-only differences: the dispose takes no options, since the closure that releases the value
already holds what it needs, and a stale handle names the attempt it served (`AttemptId`), which a context kept past its attempt
is checked against.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` | What the handle drives. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/RevocableHandle.cs)

## Constructors

<a id="E2E_Engine_RevocableHandle_1__ctor_"></a>
<a id="E2E_Engine_RevocableHandle_1__ctor__0_System_Func_System_Threading_Tasks_Task__System_String_System_String_"></a>

### `RevocableHandle(T, Func<Task>, string, string?)`


```csharp
public RevocableHandle(T value, Func<Task> close, string what = "handle", string? attemptId = null)
```


Wraps `value` so a handle stops reaching it once disposed; `close` releases it once and must not await `DisposeAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | `T` |  |
| `close` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `what` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `attemptId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_RevocableHandle_1_AttemptId_"></a>
<a id="E2E_Engine_RevocableHandle_1_AttemptId"></a>

### AttemptId


```csharp
public string? AttemptId { get; }
```


The id of the attempt this handle serves, or null when it names none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_RevocableHandle_1_Current_"></a>
<a id="E2E_Engine_RevocableHandle_1_Current"></a>

### Current


```csharp
public T? Current { get; }
```


The value while the handle is open, else null: for a step label, which must not throw.

**Value:** `T`

<a id="E2E_Engine_RevocableHandle_1_Value_"></a>
<a id="E2E_Engine_RevocableHandle_1_Value"></a>

### Value


```csharp
public T Value { get; }
```


The value, until the handle is disposed. Throws `INVALID_STATE` after.

**Value:** `T`

## Methods

<a id="E2E_Engine_RevocableHandle_1_DisposeAsync_"></a>
<a id="E2E_Engine_RevocableHandle_1_DisposeAsync"></a>

### DisposeAsync()


```csharp
public Task DisposeAsync()
```


Revokes the value and runs the close once; every later call shares that first disposal.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
