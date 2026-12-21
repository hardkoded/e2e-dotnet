---
title: "ISessionApp"
description: "Upstream's SessionApp: the app's session hooks, each failing with UNSUPPORTED_CAPABILITY when the engine lacks it."
editUrl: false
prev: false
next: false
sidebar:
  label: "ISessionApp"
  hidden: true
---

<a id="E2E_Engine_ISessionApp"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public interface ISessionApp
```


Upstream's `SessionApp`: the app's session hooks, each failing with `UNSUPPORTED_CAPABILITY` when the engine lacks it.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Properties

<a id="E2E_Engine_ISessionApp_HasOpen_"></a>
<a id="E2E_Engine_ISessionApp_HasOpen"></a>

### HasOpen


```csharp
bool HasOpen { get; }
```


Whether the handle can launch or foreground an app through `OpenAppAsync` (upstream's `session.app.hasOpen`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Engine_ISessionApp_BackAsync_"></a>
<a id="E2E_Engine_ISessionApp_BackAsync_E2E_Engine_OperationContext_"></a>

### BackAsync(OperationContext)


```csharp
Task BackAsync(OperationContext operation)
```


Navigates back once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_CloseAppAsync_"></a>
<a id="E2E_Engine_ISessionApp_CloseAppAsync_E2E_Engine_OperationContext_"></a>

### CloseAppAsync(OperationContext)


```csharp
Task CloseAppAsync(OperationContext operation)
```


Closes every tab and keeps the context and its storage; shows nothing until `OpenAsync`. Upstream's `app.close`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_CloseTabAsync_"></a>
<a id="E2E_Engine_ISessionApp_CloseTabAsync_System_Int32_E2E_Engine_OperationContext_"></a>

### CloseTabAsync(int, OperationContext)


```csharp
Task CloseTabAsync(int index, OperationContext operation)
```


Closes the open tab at a zero-based index, in the order the tabs opened.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_OpenAppAsync_"></a>
<a id="E2E_Engine_ISessionApp_OpenAppAsync_E2E_Engine_OperationContext_System_Object_"></a>

### OpenAppAsync(OperationContext, object?)


```csharp
Task OpenAppAsync(OperationContext operation, object? options = null)
```


Launches or foregrounds the app for `App.OpenAsync(options)`: `options` is the test's options object, or null.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `options` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_OpenAsync_"></a>
<a id="E2E_Engine_ISessionApp_OpenAsync_System_String_E2E_Engine_OperationContext_System_Object_"></a>

### OpenAsync(string, OperationContext, object?)


```csharp
Task OpenAsync(string url, OperationContext operation, object? options = null)
```


Opens the app at one resolved URL. `options` are the engine-specific options of `Screen.NavigateAsync(url, options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `options` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_OpenLinkAsync_"></a>
<a id="E2E_Engine_ISessionApp_OpenLinkAsync_System_String_E2E_Engine_OperationContext_System_Object_"></a>

### OpenLinkAsync(string, OperationContext, object?)


```csharp
Task OpenLinkAsync(string url, OperationContext operation, object? options = null)
```


Opens one checked link in the app under test. `options` are the engine-specific options of `Screen.NavigateAsync(url, options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `options` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_ResetAsync_"></a>
<a id="E2E_Engine_ISessionApp_ResetAsync_E2E_Engine_OperationContext_"></a>

### ResetAsync(OperationContext)


```csharp
Task ResetAsync(OperationContext operation)
```


Clears persisted client state and recreates the context; shows nothing until `OpenAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_ResizeAsync_"></a>
<a id="E2E_Engine_ISessionApp_ResizeAsync_E2E_Reports_ViewportSize_E2E_Engine_OperationContext_"></a>

### ResizeAsync(ViewportSize, OperationContext)


```csharp
Task ResizeAsync(ViewportSize size, OperationContext operation)
```


Sets the viewport size in CSS pixels.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `size` | [ViewportSize](/api/E2E.Reports/ViewportSize/) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_RestartAsync_"></a>
<a id="E2E_Engine_ISessionApp_RestartAsync_E2E_Engine_OperationContext_"></a>

### RestartAsync(OperationContext)


```csharp
Task RestartAsync(OperationContext operation)
```


Recreates the app context without clearing persisted state; shows nothing until `OpenAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_ISessionApp_SwitchTabAsync_"></a>
<a id="E2E_Engine_ISessionApp_SwitchTabAsync_System_Int32_E2E_Engine_OperationContext_"></a>

### SwitchTabAsync(int, OperationContext)


```csharp
Task SwitchTabAsync(int index, OperationContext operation)
```


Shows the open tab at a zero-based index, in the order the tabs opened.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
