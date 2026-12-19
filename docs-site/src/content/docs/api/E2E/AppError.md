---
title: "AppError"
description: "One error nothing in the app caught, secrets redacted (upstream's AppError)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppError"
  hidden: true
---

<a id="E2E_AppError"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AppError : IEquatable<AppError>
```


One error nothing in the app caught, secrets redacted (upstream's `AppError`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/LogStream.cs)

## Constructors

<a id="E2E_AppError__ctor_"></a>
<a id="E2E_AppError__ctor_System_DateTimeOffset_System_String_System_String_System_String_"></a>

### AppError(DateTimeOffset, string, string, string)


```csharp
public AppError(DateTimeOffset At, string Name, string Message, string Stack)
```


One error nothing in the app caught, secrets redacted (upstream's `AppError`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `At` | [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset) | When the harness received it. |
| `Name` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error's name, such as `TypeError`; empty when the engine reports none. |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error's message. |
| `Stack` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The stack as the app's runtime printed it; empty when the engine reports none. |

## Properties

<a id="E2E_AppError_At_"></a>
<a id="E2E_AppError_At"></a>

### At


```csharp
public DateTimeOffset At { get; init; }
```


When the harness received it.

**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_AppError_Message_"></a>
<a id="E2E_AppError_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


The error's message.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AppError_Name_"></a>
<a id="E2E_AppError_Name"></a>

### Name


```csharp
public string Name { get; init; }
```


The error's name, such as `TypeError`; empty when the engine reports none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AppError_Stack_"></a>
<a id="E2E_AppError_Stack"></a>

### Stack


```csharp
public string Stack { get; init; }
```


The stack as the app's runtime printed it; empty when the engine reports none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
