---
title: "EngineBasicAuth"
description: "HTTP Basic credentials for the app's origin, as a target declares them on its app (upstream's EngineBasicAuth)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineBasicAuth"
  hidden: true
---

<a id="E2E_Engine_EngineBasicAuth"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class EngineBasicAuth
```


HTTP Basic credentials for the app's origin, as a target declares them on its `app` (upstream's `EngineBasicAuth`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Constructors

<a id="E2E_Engine_EngineBasicAuth__ctor_"></a>
<a id="E2E_Engine_EngineBasicAuth__ctor_System_String_E2E_Secret_"></a>

### EngineBasicAuth(string, Secret)


```csharp
public EngineBasicAuth(string username, Secret password)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `username` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `password` | [Secret](/api/E2E/Secret/) |  |

<a id="E2E_Engine_EngineBasicAuth__ctor_System_String_System_String_"></a>

### EngineBasicAuth(string, string)


```csharp
public EngineBasicAuth(string username, string password)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `username` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `password` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Engine_EngineBasicAuth_Username_"></a>
<a id="E2E_Engine_EngineBasicAuth_Username"></a>

### Username


```csharp
public string Username { get; }
```


The user name. RFC 7617 does not allow `:` in one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
