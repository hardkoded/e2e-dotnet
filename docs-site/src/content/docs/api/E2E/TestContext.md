---
title: "TestContext"
description: "The fixtures for one test. Call Skip before the first step when a precondition is missing."
editUrl: false
prev: false
next: false
sidebar:
  label: "TestContext"
  hidden: true
---

<a id="E2E_TestContext"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class TestContext
```


The fixtures for one test. Call `Skip` before the first step when a precondition is missing.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Fixtures.cs)

## Properties

<a id="E2E_TestContext_Agent_"></a>
<a id="E2E_TestContext_Agent"></a>

### Agent


```csharp
public required Agent Agent { get; init; }
```


**Value:** [Agent](/api/E2E/Agent/)

<a id="E2E_TestContext_App_"></a>
<a id="E2E_TestContext_App"></a>

### App


```csharp
public required App App { get; init; }
```


**Value:** [App](/api/E2E/App/)

<a id="E2E_TestContext_CancellationToken_"></a>
<a id="E2E_TestContext_CancellationToken"></a>

### CancellationToken


```csharp
public CancellationToken CancellationToken { get; init; }
```


**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_TestContext_Context_"></a>
<a id="E2E_TestContext_Context"></a>

### Context


```csharp
public Context? Context { get; init; }
```


The test's own context: its [App](#E2E_TestContext_App), [Screen](#E2E_TestContext_Screen), and [Agent](#E2E_TestContext_Agent), and on an engine with tabs or windows (a
[WindowContext](/api/E2E/WindowContext/)), its other screens. Upstream's `context` fixture.

**Value:** [Context](/api/E2E/Context/)

<a id="E2E_TestContext_Platform_"></a>
<a id="E2E_TestContext_Platform"></a>

### Platform


```csharp
public required string Platform { get; init; }
```


The engine platform, such as `web` or `document`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_TestContext_Request_"></a>
<a id="E2E_TestContext_Request"></a>

### Request


```csharp
public required APIRequest Request { get; init; }
```


The `request` fixture: HTTP calls from the test, each one a step bounded by the attempt's budget (upstream's `request`
fixture, `run/fixtures.ts`). A path resolves against the target's app URL.

**Value:** [APIRequest](/api/E2E/APIRequest/)

<a id="E2E_TestContext_Screen_"></a>
<a id="E2E_TestContext_Screen"></a>

### Screen


```csharp
public required Screen Screen { get; init; }
```


**Value:** [Screen](/api/E2E/Screen/)

<a id="E2E_TestContext_Services_"></a>
<a id="E2E_TestContext_Services"></a>

### Services


```csharp
public ServiceValues Services { get; init; }
```


The values the config's services yielded, keyed by name (upstream's `services` fixture, `TestFixtures.services`). Empty when the
config has none. A test runs in the process that started the services, so a value is the object the service yielded, not a copy.

**Value:** [ServiceValues](/api/E2E/ServiceValues/)

<a id="E2E_TestContext_Storage_"></a>
<a id="E2E_TestContext_Storage"></a>

### Storage


```csharp
public ContextStorage Storage { get; }
```


The test's persisted storage: cookies and local storage on a browser, app data on a device. `SetAsync` and
[ClearAsync(CancellationToken)](/api/E2E/ContextStorage/#E2E_ContextStorage_ClearAsync_System_Threading_CancellationToken_) close the app and leave it closed: call `App.OpenAsync()` to load it. Upstream's
`context.storage`, on the test's own context, [Context](#E2E_TestContext_Context).

**Value:** [ContextStorage](/api/E2E/ContextStorage/)

## Methods

<a id="E2E_TestContext_Skip_"></a>
<a id="E2E_TestContext_Skip_System_Boolean_System_String_"></a>

### Skip(bool, string)


```csharp
public void Skip(bool condition, string reason)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `condition` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `reason` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
