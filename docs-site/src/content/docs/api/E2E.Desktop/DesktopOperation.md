---
title: "DesktopOperation"
description: "The operation with one deadline: TimeoutMs reads what is left of the budget the call started with, so every call an action makes (a press that focuses first,..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopOperation"
  hidden: true
---

<a id="E2E_Desktop_DesktopOperation"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopOperation
```


The operation with one deadline: [TimeoutMs](#E2E_Desktop_DesktopOperation_TimeoutMs) reads what is left of the budget the call started with, so every call an action
makes (a press that focuses first, a type that clears first) shares one budget instead of each getting the whole of it. .NET-only: upstream
passes an `OperationContext` whose `signal` and `timeoutMs` this carries, and `withDeadline` in `surface.ts` makes the
getter; the port's [OperationContext](/api/E2E.Engine/OperationContext/) holds a [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) and the token comes as an argument.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOperation.cs)

## Constructors

<a id="E2E_Desktop_DesktopOperation__ctor_"></a>
<a id="E2E_Desktop_DesktopOperation__ctor_E2E_Engine_OperationOrigin_System_Int32_System_Threading_CancellationToken_System_String_System_Threading_CancellationToken_"></a>

### DesktopOperation(OperationOrigin, int, CancellationToken, string?, CancellationToken)


```csharp
public DesktopOperation(OperationOrigin origin, int timeoutMs, CancellationToken signal, string? screen = null, CancellationToken timeoutSignal = default)
```


An operation whose budget of `timeoutMs` counts from now.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `origin` | [OperationOrigin](/api/E2E.Engine/OperationOrigin/) |  |
| `timeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
| `screen` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeoutSignal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

## Properties

<a id="E2E_Desktop_DesktopOperation_BudgetMs_"></a>
<a id="E2E_Desktop_DesktopOperation_BudgetMs"></a>

### BudgetMs


```csharp
public int BudgetMs { get; }
```


The budget the operation started with, in milliseconds. Upstream's `timeoutMs`, which does not count down.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOperation_Origin_"></a>
<a id="E2E_Desktop_DesktopOperation_Origin"></a>

### Origin


```csharp
public OperationOrigin Origin { get; }
```


Who acts: the agent settles after an action, a test's own step does not. Upstream's `origin`.

**Value:** [OperationOrigin](/api/E2E.Engine/OperationOrigin/)

<a id="E2E_Desktop_DesktopOperation_Screen_"></a>
<a id="E2E_Desktop_DesktopOperation_Screen"></a>

### Screen


```csharp
public string? Screen { get; }
```


The window the call reads or acts on: an id a listing gave, or [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen). Null, the call goes to the active window. Upstream's `screen`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopOperation_Signal_"></a>
<a id="E2E_Desktop_DesktopOperation_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; }
```


The caller's cancellation. Upstream's `signal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Desktop_DesktopOperation_TimeoutMs_"></a>
<a id="E2E_Desktop_DesktopOperation_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; }
```


What is left of the budget, in milliseconds, never below zero.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOperation_TimeoutSignal_"></a>
<a id="E2E_Desktop_DesktopOperation_TimeoutSignal"></a>

### TimeoutSignal


```csharp
public CancellationToken TimeoutSignal { get; }
```


.NET-only: [TimeoutSignal](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_TimeoutSignal), cancelled when [Signal](#E2E_Desktop_DesktopOperation_Signal) ended because the call's budget ran out
(upstream tells it by the abort reason of `signal`). Default: never.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

## Methods

<a id="E2E_Desktop_DesktopOperation_Fresh_"></a>
<a id="E2E_Desktop_DesktopOperation_Fresh"></a>

### Fresh()


```csharp
public DesktopOperation Fresh()
```


This operation with its whole budget again, counted from now: what a read of a wait gets, as upstream's constant `timeoutMs` does. .NET-only.

**Returns:** [DesktopOperation](./)

<a id="E2E_Desktop_DesktopOperation_WithDeadline_"></a>
<a id="E2E_Desktop_DesktopOperation_WithDeadline"></a>

### WithDeadline()


```csharp
public DesktopOperation WithDeadline()
```


This operation with the budget it has left starting now. Upstream's `withDeadline`.

**Returns:** [DesktopOperation](./)

<a id="E2E_Desktop_DesktopOperation_WithoutScreen_"></a>
<a id="E2E_Desktop_DesktopOperation_WithoutScreen"></a>

### WithoutScreen()


```csharp
public DesktopOperation WithoutScreen()
```


This operation naming no window: the whole app's, as a launch is. Upstream's `const { screen: _named, ...appWide } = context`.

**Returns:** [DesktopOperation](./)
