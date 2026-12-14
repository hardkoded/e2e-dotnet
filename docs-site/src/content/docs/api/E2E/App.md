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


The resolved base URL of the target's app, with the port the run allocated when `app.url` declared port 0 and no trailing
slash, so `$"{BaseUrl}/api/users"` joins with one slash; null when the test declares none. `OpenAsync` still
resolves a relative URL against `app.url` as declared: a base path that ends in `/` is kept, and one without it is replaced.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_App_BackAsync_"></a>
<a id="E2E_App_BackAsync_System_Threading_CancellationToken_"></a>

### BackAsync(CancellationToken)


```csharp
public Task BackAsync(CancellationToken cancellationToken = default)
```


Goes back one entry in the history. With no earlier entry it does nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_App_ClearStateAsync_"></a>
<a id="E2E_App_ClearStateAsync_System_Threading_CancellationToken_"></a>

### ClearStateAsync(CancellationToken)


```csharp
public Task ClearStateAsync(CancellationToken cancellationToken = default)
```


Discards cookies, storage, and history, and reopens the app at [BaseUrl](#E2E_App_BaseUrl). The reopen, which happens when a base URL is set, throws
`APP_UNREACHABLE` when nothing answers, as `OpenAsync` does.
On a device with no `app.bundleId`, throws `UNSUPPORTED_CAPABILITY` until the target's build is installed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_App_OpenAsync_"></a>
<a id="E2E_App_OpenAsync_System_String_System_Threading_CancellationToken_"></a>

### OpenAsync(string?, CancellationToken)


```csharp
public Task OpenAsync(string? url = null, CancellationToken cancellationToken = default)
```


Opens a path or URL as written: the engine's navigate resolves it against the app it drives and enforces its scheme policy.
No URL opens the base URL itself.
Throws `APP_URL_REQUIRED` for a relative URL when the test declares no base URL, and `POLICY_DENIED`
for a malformed URL or a scheme other than `http:` or `https:` (the exact `about:blank` is admitted). Throws
`APP_UNREACHABLE`, naming the URL, when the network refused the navigation because nothing answers there (a refused connection, a
name that does not resolve, an unreachable host, or a connection that timed out); any other failed navigation is `ENGINE_FAILURE`.
On a device with no `app.bundleId`, throws `UNSUPPORTED_CAPABILITY` until the target's build is installed with `Device.InstallAppAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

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

<a id="E2E_App_ScreenshotAsync_"></a>
<a id="E2E_App_ScreenshotAsync_E2E_AppScreenshotOptions_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(AppScreenshotOptions, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(AppScreenshotOptions options, CancellationToken cancellationToken = default)
```


Captures a redacted evidence screenshot: secure fields are masked at the source. The file is an attempt artifact under
`screenshots/`, and the returned path is absolute (upstream's `app.screenshot`, `createApp` in `run/fixtures.ts`).
A screenshot taken while the page navigates captures the document showing.
Throws `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshots, and `POLICY_DENIED` on iOS and Android when a
secure field on screen has no bounds to mask.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [AppScreenshotOptions](/api/E2E/AppScreenshotOptions/) | The part of the screen to keep: the whole page with [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), or the rectangle [Clip](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_Clip) names. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_App_ScreenshotAsync_System_String_E2E_AppScreenshotOptions_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(string? label = null, AppScreenshotOptions? options = null, CancellationToken cancellationToken = default)
```


Captures a redacted evidence screenshot: secure fields are masked at the source. The file is an attempt artifact under
`screenshots/`, and the returned path is absolute (upstream's `app.screenshot`, `createApp` in `run/fixtures.ts`).
A screenshot taken while the page navigates captures the document showing.
Throws `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshots, and `POLICY_DENIED` on iOS and Android when a
secure field on screen has no bounds to mask.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the step and joins the file name. |
| `options` | [AppScreenshotOptions](/api/E2E/AppScreenshotOptions/) | The part of the screen to keep: the whole page with [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), or the rectangle [Clip](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_Clip) names. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_App_ScreenshotAsync_System_String_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(string?, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(string? label, CancellationToken cancellationToken)
```


Captures a redacted evidence screenshot as `ScreenshotAsync` does, of the viewport.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the step and joins the file name. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_App_StartRecordingAsync_"></a>
<a id="E2E_App_StartRecordingAsync_E2E_RecordingOptions_System_Threading_CancellationToken_"></a>

### StartRecordingAsync(RecordingOptions?, CancellationToken)


```csharp
public Task StartRecordingAsync(RecordingOptions? options = null, CancellationToken cancellationToken = default)
```


Starts recording the screen, until [StopRecordingAsync(CancellationToken)](#E2E_App_StopRecordingAsync_System_Threading_CancellationToken_). One recording at a time, and none while the test's
`video` records, since the engine has one recorder: set the test's video to `off`. A recording still running when the
test ends is stopped and kept. Like the test's video, a recording masks nothing. Upstream's `app.startRecording`.
Throws `UNSUPPORTED_CAPABILITY` while the test's video records or when the engine records no video, and
`INVALID_ARGUMENT` when another recording is running.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [RecordingOptions](/api/E2E/RecordingOptions/) | Names the file: `recordings/001-<name>.<ext>`. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the start. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_App_StopRecordingAsync_"></a>
<a id="E2E_App_StopRecordingAsync_System_Threading_CancellationToken_"></a>

### StopRecordingAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<RecordedVideo>> StopRecordingAsync(CancellationToken cancellationToken = default)
```


Stops the recording and returns its videos, in play order: a file (absolute `Path`) under the attempt's `recordings/`,
named `001-<name>.<ext>`, or a link when a hosted browser or device keeps the recording. There is one video, except on
the web when the page was replaced while it recorded (`app.RestartAsync()`, `app.ClearStateAsync()`): then one per page.
The step links each video in the trace. Never empty. Upstream's `app.stopRecording`. Throws `INVALID_ARGUMENT` when no
recording is running and `ENGINE_FAILURE` when the engine wrote no video.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the stop. |

**Returns:** [Task&lt;IReadOnlyList&lt;RecordedVideo&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
