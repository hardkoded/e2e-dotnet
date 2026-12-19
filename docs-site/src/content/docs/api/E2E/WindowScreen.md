---
title: "WindowScreen"
description: "A screen of an engine that has more than one: a tab on the web, a window on Electron and the desktop. Every call goes to this screen, whichever one is active..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowScreen"
  hidden: true
---

<a id="E2E_WindowScreen"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class WindowScreen : Screen
```


A screen of an engine that has more than one: a tab on the web, a window on Electron and the desktop. Every call goes to this screen, whichever one is
active. Upstream's `WindowScreen` (`types.ts`), the `asWindowScreen` of `run/context.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Screen](/api/E2E/Screen/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/WindowScreen.cs)

## Properties

<a id="E2E_WindowScreen_Errors_"></a>
<a id="E2E_WindowScreen_Errors"></a>

### Errors


```csharp
public LogStream<AppError> Errors { get; }
```


The errors nothing caught on this screen during the attempt, as [Errors](/api/E2E/App/#E2E_App_Errors) keeps them. Needs an engine that declares
[Errors](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Errors); any other fails with `UNSUPPORTED_CAPABILITY`. Upstream's `screen.errors`.

**Value:** `LogStream<AppError>`

<a id="E2E_WindowScreen_Logs_"></a>
<a id="E2E_WindowScreen_Logs"></a>

### Logs


```csharp
public LogStream<LogEntry> Logs { get; }
```


What the app wrote to its console on this screen during the attempt, as [Logs](/api/E2E/App/#E2E_App_Logs) keeps it. A screen that has closed keeps its
entries. Needs an engine that declares [Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs); any other fails with `UNSUPPORTED_CAPABILITY`. Upstream's `screen.logs`.

**Value:** `LogStream<LogEntry>`

## Methods

<a id="E2E_WindowScreen_ActivateAsync_"></a>
<a id="E2E_WindowScreen_ActivateAsync_System_Threading_CancellationToken_"></a>

### ActivateAsync(CancellationToken)


```csharp
public Task ActivateAsync(CancellationToken cancellationToken = default)
```


Makes this the active screen, the one an engine fixture and the agent act on. Whether it also comes to the front is the engine's: Electron brings
it there.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WindowScreen_CloseAsync_"></a>
<a id="E2E_WindowScreen_CloseAsync_System_Threading_CancellationToken_"></a>

### CloseAsync(CancellationToken)


```csharp
public Task CloseAsync(CancellationToken cancellationToken = default)
```


Closes the screen. Idempotent: a screen that has closed stays as it is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WindowScreen_IsActiveAsync_"></a>
<a id="E2E_WindowScreen_IsActiveAsync_System_Threading_CancellationToken_"></a>

### IsActiveAsync(CancellationToken)


```csharp
public Task<bool> IsActiveAsync(CancellationToken cancellationToken = default)
```


Whether this is the active screen, the one an engine fixture and the agent act on. false once it has closed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WindowScreen_IsClosedAsync_"></a>
<a id="E2E_WindowScreen_IsClosedAsync_System_Threading_CancellationToken_"></a>

### IsClosedAsync(CancellationToken)


```csharp
public Task<bool> IsClosedAsync(CancellationToken cancellationToken = default)
```


Whether the screen has closed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WindowScreen_Members_"></a>
<a id="E2E_WindowScreen_Members__1"></a>

### `Members<T>()`


```csharp
public T Members<T>() where T : class
```


What the engine adds to this screen ([Screen](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Screen)), as `T`, the type it declares: the web and Electron
engines' `url`, `locator`, and `evaluate` on this window. Every call names this screen, whichever one is active. Built on first read
and kept. Throws `UNSUPPORTED_CAPABILITY` when the engine adds none. Upstream's `addMembers` copies them onto the screen; a C# object takes
no members at run time.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Returns:** `T`

<a id="E2E_WindowScreen_TitleAsync_"></a>
<a id="E2E_WindowScreen_TitleAsync_System_Threading_CancellationToken_"></a>

### TitleAsync(CancellationToken)


```csharp
public Task<string> TitleAsync(CancellationToken cancellationToken = default)
```


The title as a user reads it: the document's, or the window's title bar. Throws `ACTION_FAILED` once the screen has closed, and `APP_NOT_OPEN` for the first screen while no app page is open.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
