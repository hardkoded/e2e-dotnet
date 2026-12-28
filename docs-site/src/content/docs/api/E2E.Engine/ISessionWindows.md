---
title: "ISessionWindows"
description: "The session's tabs or windows (EngineScreensSpec). Named Windows here, since Screens is the trace's route. Each member fails with UNSUPPORTED_CAPABILITY when..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ISessionWindows"
  hidden: true
---

<a id="E2E_Engine_ISessionWindows"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public interface ISessionWindows
```


The session's tabs or windows ([EngineScreensSpec](/api/E2E.Engine/EngineScreensSpec/)). Named `Windows` here, since [Screens](/api/E2E.Engine/ITargetSession/#E2E_Engine_ITargetSession_Screens) is the trace's route.
Each member fails with UNSUPPORTED_CAPABILITY when the engine lacks it. Upstream's `SessionWindows`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Properties

<a id="E2E_Engine_ISessionWindows_Addressable_"></a>
<a id="E2E_Engine_ISessionWindows_Addressable"></a>

### Addressable


```csharp
bool Addressable { get; }
```


Whether the engine declared `screens`: only then may an operation name a screen.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ISessionWindows_HasUrl_"></a>
<a id="E2E_Engine_ISessionWindows_HasUrl"></a>

### HasUrl


```csharp
bool HasUrl { get; }
```


Whether the engine declared `screens.url`, so a screen has a URL (upstream's `windows.hasUrl`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ISessionWindows_Opens_"></a>
<a id="E2E_Engine_ISessionWindows_Opens"></a>

### Opens


```csharp
bool Opens { get; }
```


Whether the engine opens a blank screen on request ([Open](/api/E2E.Engine/EngineScreensSpec/#E2E_Engine_EngineScreensSpec_Open)).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Engine_ISessionWindows_ActivateAsync_"></a>
<a id="E2E_Engine_ISessionWindows_ActivateAsync_System_String_E2E_Engine_OperationContext_"></a>

### ActivateAsync(string, OperationContext)


```csharp
Task ActivateAsync(string id, OperationContext operation)
```


Makes a screen the active one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionWindows_CloseAsync_"></a>
<a id="E2E_Engine_ISessionWindows_CloseAsync_System_String_E2E_Engine_OperationContext_"></a>

### CloseAsync(string, OperationContext)


```csharp
Task CloseAsync(string id, OperationContext operation)
```


Closes a screen.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionWindows_ListAsync_"></a>
<a id="E2E_Engine_ISessionWindows_ListAsync_E2E_Engine_OperationContext_"></a>

### ListAsync(OperationContext)


```csharp
Task<IReadOnlyList<EngineScreen>> ListAsync(OperationContext operation)
```


The open screens, the first one ([First](/api/E2E.Engine/EngineScreen/#E2E_Engine_EngineScreen_First)) at the front, the rest in the engine's order.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_ISessionWindows_OpenAsync_"></a>
<a id="E2E_Engine_ISessionWindows_OpenAsync_E2E_Engine_OperationContext_"></a>

### OpenAsync(OperationContext)


```csharp
Task<EngineScreen> OpenAsync(OperationContext operation)
```


Opens a blank screen.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task&lt;EngineScreen&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_ISessionWindows_TitleAsync_"></a>
<a id="E2E_Engine_ISessionWindows_TitleAsync_E2E_Engine_OperationContext_"></a>

### TitleAsync(OperationContext)


```csharp
Task<string> TitleAsync(OperationContext operation)
```


The title of the screen `operation` names, else the active one: the engine's `screens.title` read, or the listed title when it declares none.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_ISessionWindows_UrlAsync_"></a>
<a id="E2E_Engine_ISessionWindows_UrlAsync_E2E_Engine_OperationContext_"></a>

### UrlAsync(OperationContext)


```csharp
Task<string> UrlAsync(OperationContext operation)
```


The URL of the screen `operation` names, else the active one. Requires [HasUrl](#E2E_Engine_ISessionWindows_HasUrl).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
