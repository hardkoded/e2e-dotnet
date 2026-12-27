---
title: "App"
description: "Opens and resets the app under test. A relative URL is resolved against BaseUrl; no URL opens the base URL."
editUrl: false
prev: false
next: false
sidebar:
  label: "App"
  hidden: true
---

<a id="E2E_App"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class App
```


Opens and resets the app under test. A relative URL is resolved against
[BaseUrl](#E2E_App_BaseUrl); no URL opens the base URL.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [WebApp](/api/E2E.Engine/WebApp/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Fixtures.cs)

## Properties

<a id="E2E_App_BaseUrl_"></a>
<a id="E2E_App_BaseUrl"></a>

### BaseUrl


```csharp
public string? BaseUrl { get; }
```


The resolved base URL of the target's app, with no trailing
slash, so `$"{BaseUrl}/api/users"` joins with one slash; null when the test declares none. `OpenAsync` still
resolves a relative URL against `app.url` as declared: a base path that ends in `/` is kept, and one without it is replaced.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_App_Errors_"></a>
<a id="E2E_App_Errors"></a>

### Errors


```csharp
public LogStream<AppError> Errors { get; }
```


The errors nothing in the app caught during the attempt, on every screen (upstream's `app.errors`). Needs an engine that declares
[Errors](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Errors); any other fails with `UNSUPPORTED_CAPABILITY`. See `LogStream<T>`.

**Value:** `LogStream<AppError>`

<a id="E2E_App_Logs_"></a>
<a id="E2E_App_Logs"></a>

### Logs


```csharp
public LogStream<LogEntry> Logs { get; }
```


What the app wrote to its console during the attempt, on every screen (upstream's `app.logs`). Reads before `OpenAsync`
and after a screen closes hold what was kept. Needs an engine that declares [Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs); any other fails with
`UNSUPPORTED_CAPABILITY`. See `LogStream<T>`.

**Value:** `LogStream<LogEntry>`

## Methods

<a id="E2E_App_CloseAsync_"></a>
<a id="E2E_App_CloseAsync_System_Threading_CancellationToken_"></a>

### CloseAsync(CancellationToken)


```csharp
public Task CloseAsync(CancellationToken cancellationToken = default)
```


Closes the app and keeps the context: a browser closes every tab while keeping its cookies, storage, routes, and scripts, and a device,
Electron, or desktop app quits. Storage, cookies, and routes stay, and the next `OpenAsync` starts the app fresh. Screen reads then fail with
`APP_NOT_OPEN` and [IsClosedAsync(CancellationToken)](/api/E2E/WindowScreen/#E2E_WindowScreen_IsClosedAsync_System_Threading_CancellationToken_) is true until `OpenAsync` opens the app again on the same first
screen; on the web, `NavigateAsync` opens a fresh tab. Upstream's `app.close`.
Throws `UNSUPPORTED_CAPABILITY` on an engine that cannot close its app.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the close. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_App_Members_"></a>
<a id="E2E_App_Members__1"></a>

### `Members<T>()`


```csharp
public T Members<T>() where T : class
```


What the engine adds to the app ([App](/api/E2E.Engine/EngineExtension/#E2E_Engine_EngineExtension_App)), as `T`, the type it declares. Throws
`UNSUPPORTED_CAPABILITY` when the engine adds none. Upstream's `createApp` copies them onto the app through `addMembers`; a C#
object takes no members at run time.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Returns:** `T`

<a id="E2E_App_OpenAsync_"></a>
<a id="E2E_App_OpenAsync_E2E_AppOpenOptions_System_Threading_CancellationToken_"></a>

### OpenAsync(AppOpenOptions?, CancellationToken)


```csharp
public Task OpenAsync(AppOpenOptions? options = null, CancellationToken cancellationToken = default)
```


Opens the app: its base URL on the web, the pinned app on a device. A running app keeps its page. With
[Restart](/api/E2E/AppOpenOptions/#E2E_AppOpenOptions_Restart) it opens the app again, keeping cookies and storage. To open a path or URL, call
`NavigateAsync`. Upstream's `app.open`.
Throws `APP_URL_REQUIRED` when the test declares no base URL, and `APP_UNREACHABLE`, naming the URL, when the network refused
the navigation because nothing answers there (a refused connection, a name that does not resolve, an unreachable host, or a connection
that timed out); another navigation the web browser fails, such as for a
certificate it does not trust, is `ACTION_FAILED`, where Firefox and WebKit also name what the address answered, such as
`DEPTH_ZERO_SELF_SIGNED_CERT`. A crashed page, a closed target, and a failed open on a device are `ENGINE_FAILURE`. On a device with no `app.bundleId`, throws
`UNSUPPORTED_CAPABILITY` until the target's build is installed with `Device.InstallAppAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [AppOpenOptions](/api/E2E/AppOpenOptions/) | What to open with; see [AppOpenOptions](/api/E2E/AppOpenOptions/). |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the open. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_App_RestartAsync_"></a>
<a id="E2E_App_RestartAsync_System_Threading_CancellationToken_"></a>

### RestartAsync(CancellationToken)


```csharp
public Task RestartAsync(CancellationToken cancellationToken = default)
```


Closes the current document and reopens the app at [BaseUrl](#E2E_App_BaseUrl). Cookies and storage are kept. The reopen, which
happens when a base URL is set, throws `APP_UNREACHABLE` when nothing answers, as `OpenAsync` does.
On a device with no `app.bundleId`, throws `UNSUPPORTED_CAPABILITY` until the target's build is installed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
