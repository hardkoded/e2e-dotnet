---
title: "NormalizedAgentDeviceError"
description: "An error in agent-device's normalized form: its code and its message."
editUrl: false
prev: false
next: false
sidebar:
  label: "NormalizedAgentDeviceError"
  hidden: true
---

<a id="E2E_Mobile_NormalizedAgentDeviceError"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record NormalizedAgentDeviceError : IEquatable<NormalizedAgentDeviceError>
```


An error in agent-device's normalized form: its code and its message.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;NormalizedAgentDeviceError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceError.cs)

## Constructors

<a id="E2E_Mobile_NormalizedAgentDeviceError__ctor_"></a>
<a id="E2E_Mobile_NormalizedAgentDeviceError__ctor_System_String_System_String_"></a>

### NormalizedAgentDeviceError(string, string)


```csharp
public NormalizedAgentDeviceError(string Code, string Message)
```


An error in agent-device's normalized form: its code and its message.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Mobile_NormalizedAgentDeviceError_Code_"></a>
<a id="E2E_Mobile_NormalizedAgentDeviceError_Code"></a>

### Code


```csharp
public string Code { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_NormalizedAgentDeviceError_Message_"></a>
<a id="E2E_Mobile_NormalizedAgentDeviceError_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
