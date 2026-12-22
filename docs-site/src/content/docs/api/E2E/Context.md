---
title: "Context"
description: "One isolated client of the app: a browser context, an app process, a device. Its App, Screen, and Agent are the built-in ones, which a test's own App, Screen..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Context"
  hidden: true
---

<a id="E2E_Context"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class Context : IAsyncDisposable
```


One isolated client of the app: a browser context, an app process, a device. Its [App](#E2E_Context_App), [Screen](#E2E_Context_Screen), and [Agent](#E2E_Context_Agent) are the
built-in ones, which a test's own `App`, `Screen`, and `Agent` are too. Upstream's `Context` (`types.ts`), the `context` fixture
(`run/context.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

**Derived:** [MobileContext](/api/E2E.Mobile/MobileContext/), [WindowContext](/api/E2E/WindowContext/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Constructors

<a id="E2E_Context__ctor_"></a>
<a id="E2E_Context__ctor_E2E_ContextInit_"></a>

### Context(ContextInit)


```csharp
protected Context(ContextInit init)
```


Makes the context an engine's [ContextFactory](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_ContextFactory) builds, over what the harness made for the attempt. .NET-only:
upstream's engine adds its members to the core context with `extend`, which a C# object cannot take at run time.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `init` | [ContextInit](/api/E2E/ContextInit/) |  |

## Properties

<a id="E2E_Context_Agent_"></a>
<a id="E2E_Context_Agent"></a>

### Agent


```csharp
public Agent Agent { get; }
```


Agent steps on this context. Read on first use: acquiring an agent checks its model, which a test that never names one must not pay for.

**Value:** [Agent](/api/E2E/Agent/)

<a id="E2E_Context_App_"></a>
<a id="E2E_Context_App"></a>

### App


```csharp
public App App { get; }
```


App lifecycle of this context.

**Value:** [App](/api/E2E/App/)

<a id="E2E_Context_Metadata_"></a>
<a id="E2E_Context_Metadata"></a>

### Metadata


```csharp
public virtual object? Metadata { get; }
```


Facts about what the context runs on, none of them the platform: a [WebMetadata](/api/E2E/WebMetadata/) on the web. null where the
context's type declares none. Upstream's `context.metadata`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Context_Name_"></a>
<a id="E2E_Context_Name"></a>

### Name


```csharp
public string Name { get; }
```


`default` for the test's own context.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Context_Platform_"></a>
<a id="E2E_Context_Platform"></a>

### Platform


```csharp
public string Platform { get; }
```


The platform of the target the context runs on: `web`, `ios`, `android`, `electron`, `macos`, `windows`. Upstream's
`context.platform`. Upstream's types narrow `context` by it; C# narrows by type, a [WebContext](/api/E2E/WebContext/) on `web`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Context_Screen_"></a>
<a id="E2E_Context_Screen"></a>

### Screen


```csharp
public Screen Screen { get; }
```


The first screen of this context, for the whole test.

**Value:** [Screen](/api/E2E/Screen/)

<a id="E2E_Context_Secrets_"></a>
<a id="E2E_Context_Secrets"></a>

### Secrets


```csharp
public Secrets Secrets { get; }
```


The secrets [Secrets](/api/E2E/PrepareOptions/#E2E_PrepareOptions_Secrets) and [SecretProviders](/api/E2E/PrepareOptions/#E2E_PrepareOptions_SecretProviders) gave `launch()`, by name, for
`Locator.FillAsync` and the agent. A name `launch()` lacks fails with
`SECRET_UNAVAILABLE`, naming `launch({ secrets })`. Upstream's global `secrets.get`, which finds the launch's secrets
itself. .NET-only: tests run side by side in one process, so a launched context holds its own. Only a context `launch()` opened has
them; a test's own context reads [Current](/api/E2E/Secrets/#E2E_Secrets_Current).

**Value:** [Secrets](/api/E2E/Secrets/)

<a id="E2E_Context_Storage_"></a>
<a id="E2E_Context_Storage"></a>

### Storage


```csharp
public ContextStorage Storage { get; }
```


The context's persisted storage: cookies and local storage on a browser, app data on a device. `SetAsync` and
[ClearAsync(CancellationToken)](/api/E2E/ContextStorage/#E2E_ContextStorage_ClearAsync_System_Threading_CancellationToken_) close the app and leave it closed: open it again with `App.OpenAsync()`. Upstream's
`context.storage` (`types/context.ts`), which a test's own context carries as well as a launched one.

**Value:** [ContextStorage](/api/E2E/ContextStorage/)

<a id="E2E_Context_Target_"></a>
<a id="E2E_Context_Target"></a>

### Target


```csharp
public string Target { get; }
```


The name of the config target the context runs on.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Context_CloseAsync_"></a>
<a id="E2E_Context_CloseAsync"></a>

### CloseAsync()


```csharp
public Task CloseAsync()
```


Closes a context [CreateAsync(ContextOptions)](#E2E_Context_CreateAsync_E2E_ContextOptions_) made, and cancels the calls still running on it. Idempotent. On a context
`launch()` opened it closes only that context; the worker ends with the last one open. The test's own context closes
with the test, and throws here. Upstream's `context.close()`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Context_CreateAsync_"></a>
<a id="E2E_Context_CreateAsync_E2E_ContextOptions_"></a>

### CreateAsync(ContextOptions)


```csharp
public Task<Context> CreateAsync(ContextOptions options)
```


Makes another context of the test's target, on a fresh handle of its engine: its steps are in the test's record under its name, its video is among the
test's artifacts, and it closes with the test or through its own [CloseAsync()](#E2E_Context_CloseAsync). Called on a made context, it makes a sibling of the test's own.
With [Session](/api/E2E/ContextOptions/#E2E_ContextOptions_Session) it starts from a saved session the test lists ([E2ESessionsAttribute](/api/E2E/E2ESessionsAttribute/)); with
[Storage](/api/E2E/ContextOptions/#E2E_ContextOptions_Storage) from those bytes, restored when it opens, and [Signal](/api/E2E/ContextOptions/#E2E_ContextOptions_Signal) cancels its opening and
every operation on it. Rejects with
`UNSUPPORTED_CAPABILITY` where nothing would own the context, such as an engine that hosts one context. Upstream's `context.create()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ContextOptions](/api/E2E/ContextOptions/) | The context's [Name](/api/E2E/ContextOptions/#E2E_ContextOptions_Name), and the saved [Session](/api/E2E/ContextOptions/#E2E_ContextOptions_Session) or [Storage](/api/E2E/ContextOptions/#E2E_ContextOptions_Storage) it starts from, and the [Signal](/api/E2E/ContextOptions/#E2E_ContextOptions_Signal) that cancels it. |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Context_DisposeAsync_"></a>
<a id="E2E_Context_DisposeAsync"></a>

### DisposeAsync()


```csharp
public virtual ValueTask DisposeAsync()
```


Closes the context, as [CloseAsync()](#E2E_Context_CloseAsync) does; on a test's own context it does nothing, as it closes with the test. Upstream's `[Symbol.asyncDispose]`.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)

<a id="E2E_Context_Members_"></a>
<a id="E2E_Context_Members__1"></a>

### `Members<T>()`


```csharp
public T Members<T>() where T : class
```


What the engine adds to the `context` ([Context](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Context)), as `T`, the type it declares: the web
engine's `goto` and `url` of the tab shown, an app's own `newPage`. Built on first read and kept. Throws `UNSUPPORTED_CAPABILITY`
when the engine adds none. Upstream's `addMembers` copies them onto the context; a C# object takes no members at run time.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Returns:** `T`
