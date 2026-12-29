---
title: "MobileTools"
description: "Agent-side tools for device targets. Everything a model plans through beyond the grammar verbs the engine already unlocks (tap, type, scroll, screenshot, tap..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileTools"
  hidden: true
---

<a id="E2E_Mobile_MobileTools"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class MobileTools
```


Agent-side tools for device targets. Everything a model plans through beyond the grammar verbs the engine already
unlocks (tap, type, scroll, screenshot, tap_at, swipe_at) lives here: opening another app and system alerts.
Each tool is scoped to the platforms of the engines it was built from, so a mixed suite never offers it on a browser.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileTools.cs)

## Methods

<a id="E2E_Mobile_MobileTools_Create_"></a>
<a id="E2E_Mobile_MobileTools_Create_E2E_Engine_IEngineDefinition___"></a>

### Create(params IEngineDefinition[])


```csharp
public static IReadOnlyDictionary<string, AgentTool> Create(params IEngineDefinition[] handles)
```


Builds the tool pack for one or more device engines, keyed by tool name, for `AgentOptions.Tools`. Pass every device
engine a config declares: tool names are fixed, so two packs cannot be merged, and each tool is offered only on the
platforms those engines drive. At execution the pack dispatches to the session of the calling attempt, so tests that run in parallel in
one process each drive their own. Mutating tools are recorded as replay gaps by the trace cache. A step that stays within the grammar verbs
replays with no model turn, so prefer the target's `app.bundleId` over `open_app` when a test always starts
in the same app.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handles` | `IEngineDefinition[]` |  |

**Returns:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileTools_FoldTools_"></a>
<a id="E2E_Mobile_MobileTools_FoldTools_E2E_Engine_IEngineDefinition___"></a>

### FoldTools(params IEngineDefinition[])


```csharp
public static IReadOnlyDictionary<string, AgentTool> FoldTools(params IEngineDefinition[] handles)
```


The hinge as an agent tool, for engines that drive a foldable: the iPhone Duo simulator or a foldable Android emulator. Pass it
the same engines as `Create` and merge the two. It is a pack of its own, so a config with no foldable offers no hinge.
Tools are offered by platform: when a device without a hinge shares the foldable's platform, put the pack on a named agent that
the foldable tests select, since that device answers `UNSUPPORTED_CAPABILITY`. Upstream's `foldTools`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handles` | `IEngineDefinition[]` |  |

**Returns:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileTools_TvTools_"></a>
<a id="E2E_Mobile_MobileTools_TvTools_E2E_Engine_IEngineDefinition___"></a>

### TvTools(params IEngineDefinition[])


```csharp
public static IReadOnlyDictionary<string, AgentTool> TvTools(params IEngineDefinition[] handles)
```


The TV remote as an agent tool, for engines that drive an Android TV or an Apple TV: pass it the same engines as
`Create` and merge the two. It is a pack of its own, so a config with no TV offers no remote. Tools are offered by
platform: when a phone target shares the TV's platform, put the pack on a named agent that the TV tests select.
Upstream's `tvTools`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handles` | `IEngineDefinition[]` |  |

**Returns:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileTools_UnstableDeviceSession_"></a>
<a id="E2E_Mobile_MobileTools_UnstableDeviceSession_E2E_Engine_IEngineDefinition___"></a>

### UnstableDeviceSession(params IEngineDefinition[])


```csharp
public static RawDeviceSession UnstableDeviceSession(params IEngineDefinition[] handles)
```


The running attempt's raw driver session, for a custom tool that needs capabilities e2e does not wrap yet: the object a test reads from
[UnstableRaw](/api/E2E.Mobile/Device/#E2E_Mobile_Device_UnstableRaw), with a client bound to the engine's daemon, lease, and session (upstream's `unstable_deviceSession`).
Pass every device engine the config declares. Outside an attempt it throws `INVALID_STATE`. Client calls are not steps, and like
`UnstableRaw` this can change in any release.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handles` | `IEngineDefinition[]` |  |

**Returns:** [RawDeviceSession](/api/E2E.Mobile/RawDeviceSession/)
