---
title: "AgentDeviceErrors"
description: "agent-device's normalizeAgentDeviceError, reduced to the code and message the engine reads."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceErrors"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceErrors"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class AgentDeviceErrors
```


agent-device's `normalizeAgentDeviceError`, reduced to the code and message the engine reads.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

## Methods

<a id="E2E_Mobile_AgentDeviceErrors_DefaultHintForCode_"></a>
<a id="E2E_Mobile_AgentDeviceErrors_DefaultHintForCode_System_String_"></a>

### DefaultHintForCode(string)


```csharp
public static string DefaultHintForCode(string code)
```


agent-device's `defaultHintForCode` (0.21.35): the CLI advice its normalizer adds to a failure of this code.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_AgentDeviceErrors_IsAgentDeviceError_"></a>
<a id="E2E_Mobile_AgentDeviceErrors_IsAgentDeviceError_System_Exception_"></a>

### IsAgentDeviceError(Exception?)


```csharp
public static bool IsAgentDeviceError(Exception? cause)
```


True for a failure the daemon reported.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_AgentDeviceErrors_Normalize_"></a>
<a id="E2E_Mobile_AgentDeviceErrors_Normalize_System_Exception_"></a>

### Normalize(Exception)


```csharp
public static NormalizedAgentDeviceError Normalize(Exception cause)
```


The code and message of any failure. A failure that is not the daemon's has code `UNKNOWN` and
keeps its message. A failed process reports the line of its stderr that names the problem.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [NormalizedAgentDeviceError](/api/E2E.Mobile/NormalizedAgentDeviceError/)
