---
title: "DesktopOptions"
description: "Options of the desktop engine: what the engine is given beside the app under test. The app is the target's app (bundleId, appPath, launchArguments); these op..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopOptions"
  hidden: true
---

<a id="E2E_Desktop_DesktopOptions"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record DesktopOptions : IEquatable<DesktopOptions>
```


Options of the desktop engine: what the engine is given beside the app under test. The app is the target's `app`
(`bundleId`, `appPath`, `launchArguments`); these options only say how the engine drives it. Port of upstream's
`DesktopOptions` in `options.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DesktopOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOptions.cs)

## Fields

<a id="E2E_Desktop_DesktopOptions_DefaultMaxDepth"></a>

### DefaultMaxDepth


```csharp
public const int DefaultMaxDepth = 24
```


The default depth of a read.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOptions_DefaultSettleMilliseconds"></a>

### DefaultSettleMilliseconds


```csharp
public const int DefaultSettleMilliseconds = 150
```


The default wait after an action the agent took, in milliseconds.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOptions_MaxDepthLimit"></a>

### MaxDepthLimit


```csharp
public const int MaxDepthLimit = 50
```


The deepest read the engine takes.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Properties

<a id="E2E_Desktop_DesktopOptions_Attach_"></a>
<a id="E2E_Desktop_DesktopOptions_Attach"></a>

### Attach


```csharp
public bool? Attach { get; init; }
```


For an `e2e mcp` session only: `app.open()` attaches to the copy of the app the user already runs, with the user's documents and
accounts, and the end of the session leaves it open. When no copy runs, the engine launches one as usual and quits it at the end. A test
run (`e2e run`, `OpenHost`, `open_session {test}`) refuses this option: a test must start from a copy the engine launched.
Off by default.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_DesktopOptions_MaxDepth_"></a>
<a id="E2E_Desktop_DesktopOptions_MaxDepth"></a>

### MaxDepth


```csharp
public int? MaxDepth { get; init; }
```


How many levels of a window's accessibility tree a read goes down, from 1 to 50. A read cut short at this depth cannot prove a control
absent or the only one, so a locator on such a window reads again until its timeout: raise it for an app nested deeper. Default 24.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOptions_PhysicalInput_"></a>
<a id="E2E_Desktop_DesktopOptions_PhysicalInput"></a>

### PhysicalInput


```csharp
public bool? PhysicalInput { get; init; }
```


Allows physical input: the real pointer and keyboard, which take focus and move the cursor. Off by default: every action goes through the
accessibility API or into the app's own event queue, which leaves the user's pointer and focus alone, and the app stays in the background.
On, `app.open()` brings the app forward, which some apps need before they show a window, keys and typing go through the real
keyboard, and the engine also offers `doubleTap`, `hover`, and point-addressed taps.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_DesktopOptions_Settle_"></a>
<a id="E2E_Desktop_DesktopOptions_Settle"></a>

### Settle


```csharp
public bool Settle { get; init; }
```


False skips the wait (upstream's `settle: false`); [SettleMilliseconds](#E2E_Desktop_DesktopOptions_SettleMilliseconds) is then not used. .NET-only split of the `number | false` union.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_DesktopOptions_SettleMilliseconds_"></a>
<a id="E2E_Desktop_DesktopOptions_SettleMilliseconds"></a>

### SettleMilliseconds


```csharp
public int? SettleMilliseconds { get; init; }
```


How long the engine waits after an action the agent took before the agent observes again, in milliseconds. A test's own steps never wait:
`expect` polls their outcome. Default 150. Upstream's `settle`, whose `false` is [Settle](#E2E_Desktop_DesktopOptions_Settle).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_DesktopOptions_Snapshot_"></a>
<a id="E2E_Desktop_DesktopOptions_Snapshot"></a>

### Snapshot


```csharp
public DesktopSnapshotMode? Snapshot { get; init; }
```


What an observation captures. Default [Full](/api/E2E.Desktop/DesktopSnapshotMode/#E2E_Desktop_DesktopSnapshotMode_Full).

**Value:** `DesktopSnapshotMode?`
