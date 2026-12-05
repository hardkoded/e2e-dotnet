---
title: "InfrastructureException"
description: "A failure of the machine or the environment rather than of the test or the engine's contract: a download that failed, an app nothing answers at. Upstream's I..."
editUrl: false
prev: false
next: false
sidebar:
  label: "InfrastructureException"
  hidden: true
---

<a id="E2E_InfrastructureException"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class InfrastructureException : E2EException, ISerializable
```


A failure of the machine or the environment rather than of the test or the engine's contract: a download that failed, an app nothing answers
at. Upstream's `InfrastructureError`. Reported in the `infrastructure` category.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception) → [E2EException](/api/E2E/E2EException/)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Errors/E2EException.cs)

## Constructors

<a id="E2E_InfrastructureException__ctor_"></a>
<a id="E2E_InfrastructureException__ctor_System_String_System_String_"></a>

### InfrastructureException(string, string)


```csharp
public InfrastructureException(string code, string message)
```


Creates the error.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_InfrastructureException__ctor_System_String_System_String_System_Exception_"></a>

### InfrastructureException(string, string, Exception)


```csharp
public InfrastructureException(string code, string message, Exception inner)
```


Creates the error with the failure that caused it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inner` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
