---
title: "AgentDeviceError"
description: "A failure the agent-device daemon reported: a stable Code (SESSION_NOT_FOUND, COMMAND_FAILED) and a details bag the failure itself declared (reason, hint, ru..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceError"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceError"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class AgentDeviceError : Exception, ISerializable
```


A failure the agent-device daemon reported: a stable [Code](#E2E_Mobile_AgentDeviceError_Code) (`SESSION_NOT_FOUND`,
`COMMAND_FAILED`) and a details bag the failure itself declared (`reason`, `hint`,
`runnerErrorCode`, `dispatched`). This is agent-device's `AppError`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceError.cs)

## Constructors

<a id="E2E_Mobile_AgentDeviceError__ctor_"></a>
<a id="E2E_Mobile_AgentDeviceError__ctor_System_String_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_Object__System_Exception_"></a>

### `AgentDeviceError(string, string, IReadOnlyDictionary<string, object?>?, Exception?)`


```csharp
public AgentDeviceError(string code, string message, IReadOnlyDictionary<string, object?>? details = null, Exception? inner = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `details` | [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `inner` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

## Properties

<a id="E2E_Mobile_AgentDeviceError_Code_"></a>
<a id="E2E_Mobile_AgentDeviceError_Code"></a>

### Code


```csharp
public string Code { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_AgentDeviceError_Details_"></a>
<a id="E2E_Mobile_AgentDeviceError_Details"></a>

### Details


```csharp
public IReadOnlyDictionary<string, object?>? Details { get; }
```


**Value:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
