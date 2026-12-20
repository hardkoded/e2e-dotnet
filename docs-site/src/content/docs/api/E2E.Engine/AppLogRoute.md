---
title: "AppLogRoute"
description: "Upstream's AppLogRoute (engine/session-routes.ts): the route AppLog exposes to engine authors. The engine reports from startAttempt on, before any step recor..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppLogRoute"
  hidden: true
---

<a id="E2E_Engine_AppLogRoute"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class AppLogRoute
```


Upstream's `AppLogRoute` (`engine/session-routes.ts`): the route [AppLog](/api/E2E.Engine/ITargetSession/#E2E_Engine_ITargetSession_AppLog) exposes to engine authors. The engine reports
from `startAttempt` on, before any step records; what arrives before a sink is set waits, up to a bound per kind, and each kind has its own buffer so
chatter never crowds out an error. The single implementation is the session's `E2E.AppLogRoute`, which this class delegates to, so the public route
and the one a session routes through hold the same entries (upstream's `WAITING_LIMITS` of 500 per kind and 50 navigations, and `traceOnly`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Surface.cs)

## Fields

<a id="E2E_Engine_AppLogRoute_MaxErrorsAndWarnings"></a>

### MaxErrorsAndWarnings


```csharp
public const int MaxErrorsAndWarnings = 500
```


Errors and warnings held while no sink is set, one buffer per kind (upstream's `WAITING_LIMITS`).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_AppLogRoute_MaxInfo"></a>

### MaxInfo


```csharp
public const int MaxInfo = 500
```


Info entries held while no sink is set, apart from other kinds, so chatter never crowds out an error.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_AppLogRoute_MaxNavigations"></a>

### MaxNavigations


```csharp
public const int MaxNavigations = 50
```


Navigations held while no sink is set, apart from the log lines so neither crowds out the other.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_Engine_AppLogRoute_Navigated_"></a>
<a id="E2E_Engine_AppLogRoute_Navigated_System_String_"></a>

### Navigated(string)


```csharp
public void Navigated(string line)
```


Takes one line saying where the app went; a blank one is dropped.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `line` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Engine_AppLogRoute_Push_"></a>
<a id="E2E_Engine_AppLogRoute_Push_E2E_Engine_AppLogEntry_"></a>

### Push(AppLogEntry)


```csharp
public void Push(AppLogEntry entry)
```


Takes one entry from the engine, checked: a malformed one is dropped.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `entry` | [AppLogEntry](/api/E2E.Engine/AppLogEntry/) |  |

<a id="E2E_Engine_AppLogRoute_Route_"></a>
<a id="E2E_Engine_AppLogRoute_Route_System_Action_E2E_Engine_AppEvent_System_DateTimeOffset__System_Boolean_"></a>

### `Route(Action<AppEvent, DateTimeOffset>?, bool)`


```csharp
public void Route(Action<AppEvent, DateTimeOffset>? sink, bool traceOnly = false)
```


Sends everything from now on, and everything still waiting, to `sink`; null holds it again. With `traceOnly`,
each log entry held from now on is the trace's alone, as what a serial group's session logs between members is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sink` | [Action&lt;AppEvent, DateTimeOffset&gt;](https://learn.microsoft.com/dotnet/api/system.action-2) |  |
| `traceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
