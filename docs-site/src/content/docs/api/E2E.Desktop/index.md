---
title: "E2E.Desktop"
description: "Public types in the `E2E.Desktop` namespace."
editUrl: false
sidebar:
  label: "E2E.Desktop"
---

[API reference](/api/)

Public types in the `E2E.Desktop` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [ActRequest](/api/E2E.Desktop/ActRequest/) | The options of ActAsync(ActRequest). |
| [DesktopContext](/api/E2E.Desktop/DesktopContext/) | The context of a desktop target: the app, with every window it has open as a screen, and what the desktop does, flat on it: context.CloseAppAsync(), context.Keyboard.PressAsync(). The window calls are left out, since ScreensAsync and WaitForScreenAsync replace them. Each call is a context.&lt;method&gt; step. Upstream's DesktopContext (desktop/fixtures.ts). |
| [DesktopContextMembers](/api/E2E.Desktop/DesktopContextMembers/) | What a desktop target adds to its context, read with context.Members&lt;DesktopContextMembers&gt;(): CloseAppAsync() and Keyboard. The window calls are left out, since the core context's ScreensAsync and WaitForScreenAsync replace them. Each call is a context.&lt;method&gt; step. Upstream's DesktopContext (desktop/fixtures.ts); upstream copies these onto context, which a C# object cannot take at run time. |
| [DesktopEngine](/api/E2E.Desktop/DesktopEngine/) | The desktop engine for e2e: a desktop app's engine, an Engine&lt;T&gt; whose handle declares what it can do and is graded by the members it declares, as any other engine. It drives the target's macOS or Windows app on this machine, one context at a time. A test launches the app with app.open(); every test ends with the app quit. A run that includes this target stops before any test starts on any OS but macOS and Windows. Port of upstream's desktop() in @e2e-dev/desktop (engine.ts). .NET-only holder name: C# has no free functions, and a method cannot take the name of its namespace. |
| [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/) | The desktop engine for e2e: a desktop body that implements the core engine contract, validated by the same rules and graded by the same capabilities as any other engine. It drives the target's macOS or Windows app on this machine, one worker at a time. A test launches the app with app.open(); every test ends with the app quit. A run that includes this target stops before any test starts on any OS but macOS and Windows. Port of upstream's desktop() in @e2e-dev/desktop (engine.ts); the session each attempt gets is DesktopSession. |
| [DesktopFixtures](/api/E2E.Desktop/DesktopFixtures/) | What a context on a DesktopEngineAdapter holds beside Screen and App: nothing of its own, since the app's members are flat on DesktopContext. Read it from context.Members&lt;DesktopFixtures&gt;() after a typed LaunchAsync&lt;T&gt;. Upstream's DesktopFixtures (fixtures.ts). |
| [DesktopKeyboard](/api/E2E.Desktop/DesktopKeyboard/) | The keyboard of the desktop fixture, for whatever has focus in the active window. Upstream's Desktop.keyboard. |
| [DesktopKeys](/api/E2E.Desktop/DesktopKeys/) | The contract's press grammar spelled as a native driver key combo. .NET-only holder name: upstream's toCombo and its tables in keys.ts. |
| [DesktopLaunchArguments](/api/E2E.Desktop/DesktopLaunchArguments/) | A desktop target's app.launchArguments: the shape check at config load, and the object form spelled as macOS user defaults (upstream's desktop/src/launch-arguments.ts: checkLaunchArguments, appleUserDefaults, launchArgumentList). .NET-only holder name: C# has no free functions. |
| [DesktopMetadata](/api/E2E.Desktop/DesktopMetadata/) | What context.Metadata names about a desktop target. Upstream's DesktopMetadata (desktop/fixtures.ts). Each read asks the running driver, and fails with INVALID_STATE once the context has closed. |
| [DesktopNodes](/api/E2E.Desktop/DesktopNodes/) | The native driver's snapshot tree projected onto the contract's semantic nodes. The driver speaks one closed role and state vocabulary (the one agent-desktop defined, which the engine was first built on); this maps it onto the ARIA names screen.getByRole and the agent use on every other engine, so getByRole('textbox') means the same field in a browser, on a phone, and in a desktop app. .NET-only holder name (C# has no free functions): upstream's projectSnapshot and its tables in nodes.ts. |
| [DesktopOperation](/api/E2E.Desktop/DesktopOperation/) | The operation with one deadline: TimeoutMs reads what is left of the budget the call started with, so every call an action makes (a press that focuses first, a type that clears first) shares one budget instead of each getting the whole of it. .NET-only: upstream passes an OperationContext whose signal and timeoutMs this carries, and withDeadline in surface.ts makes the getter; the port's OperationContext holds a TimeSpan and the token comes as an argument. |
| [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) | Options of the desktop engine: what the engine is given beside the app under test. The app is the target's app (bundleId, appPath, launchArguments); these options only say how the engine drives it. Port of upstream's DesktopOptions in options.ts. |
| [DesktopOptionsResolver](/api/E2E.Desktop/DesktopOptionsResolver/) | .NET-only holder name (C# has no free functions): upstream's resolveOptions, hostPlatform, unsupportedPlatform and requireSupportedOS in options.ts. Upstream's DesktopPlatform union is the strings macos and windows. |
| [DesktopSession](/api/E2E.Desktop/DesktopSession/) | One attempt's session with the desktop app, exposed to the runner as the contract's session. .NET-only adapter: upstream's engine hands the harness the DesktopSurface's methods through defineEngine (observe, locate, perform, keyboard, session.restart, artifacts.screenshot), and the port's IEngineSession is that same set as one object. It holds no state of its own: every call goes to its DesktopSurface. |
| [DesktopTargetEngine](/api/E2E.Desktop/DesktopTargetEngine/) | Builds the Engine&lt;T&gt; of a macos config target, for e2e explore and e2e mcp. There is no upstream counterpart: upstream's config holds a live engine handle (desktop()), and the port's e2e.config.json names a platform. The target's app.bundleId and app.appPath reach the engine when a session starts, as for any pinned-app target. |
| [DesktopWorkerData](/api/E2E.Desktop/DesktopWorkerData/) | What Prepare hands the one worker: nothing, since it drives this machine's own screen. .NET-only: upstream's engine has no worker data. |
| [Disposition](/api/E2E.Desktop/Disposition/) | How the driver says whether a call reached the app. Upstream's Disposition. |
| [DriverError](/api/E2E.Desktop/DriverError/) | The error of a failed envelope. Port of upstream's DriverError. |
| [DriverFailure](/api/E2E.Desktop/DriverFailure/) | A failure the driver reported, before translation, for a caller that tries another way when nothing was sent. Port of upstream's DriverFailure. |
| [DriverStatus](/api/E2E.Desktop/DriverStatus/) | What Status() answers. |
| [Envelope&lt;T&gt;](/api/E2E.Desktop/Envelope-1/) | What a driver call resolves with: { ok, data } or { ok, error }. Port of upstream's Envelope. |
| [Launched](/api/E2E.Desktop/Launched/) | The process a launch started. Port of upstream's Launched. |
| [LaunchRequest](/api/E2E.Desktop/LaunchRequest/) | The options of LaunchAsync(LaunchRequest). |
| [MacOsDriver](/api/E2E.Desktop/MacOsDriver/) | The macOS accessibility driver of the desktop engine: accessibility, input, launch, and capture, called in process through P/Invoke into the system frameworks. Port of the e2e-desktop-napi crate (lib.rs), which upstream loads into Node through NAPI-RS. Every call that talks to another process runs on a pool thread, in an autorelease pool, and answers an Envelope&lt;T&gt; ({ ok, data } or { ok, error }), never an exception, so the engine maps each failure onto its error contract. Constructing it on any other operating system throws PlatformNotSupportedException. |
| [MenuClickRequest](/api/E2E.Desktop/MenuClickRequest/) | The options of MenuClickAsync(MenuClickRequest). |
| [MenuLevelRequest](/api/E2E.Desktop/MenuLevelRequest/) | The options of MenuLevelAsync(MenuLevelRequest). |
| [NativeId](/api/E2E.Desktop/NativeId/) | A native name and value pair a node carries, upstream's native_id. |
| [NodeBinding](/api/E2E.Desktop/NodeBinding/) | What an action needs to know about a node, kept beside the node the harness sees. Upstream's NodeBinding. |
| [Nothing](/api/E2E.Desktop/Nothing/) | An empty answer, upstream's Record&lt;string, never&gt;. |
| [OpenWindow](/api/E2E.Desktop/OpenWindow/) | One open window of the app under test, as the desktop fixture's window handles read it. Upstream's OpenWindow. |
| [PointerTarget](/api/E2E.Desktop/PointerTarget/) | The window a point was taken in, which must still take a click at it. Port of upstream's PointerTarget. |
| [Pressed](/api/E2E.Desktop/Pressed/) | What PressAsync(PressRequest) answers. Upstream's Pressed. |
| [PressRequest](/api/E2E.Desktop/PressRequest/) | The options of PressAsync(PressRequest). |
| [ProjectedScreen](/api/E2E.Desktop/ProjectedScreen/) | A snapshot as the engine keeps it: the tree the harness sees, and a binding for every node in it. Upstream's ProjectedScreen. |
| [ProjectionOptions](/api/E2E.Desktop/ProjectionOptions/) | What ProjectSnapshot takes beside the snapshot. Upstream's options bag of projectSnapshot. |
| [RawMenuItem](/api/E2E.Desktop/RawMenuItem/) | One item of an app's menu bar, as MenuBarAsync answers. Port of upstream's RawMenuItem in driver.ts. |
| [RawMenuLevelItem](/api/E2E.Desktop/RawMenuLevelItem/) | One item of one menu, as MenuLevelAsync(MenuLevelRequest) answers: what a path is matched against, with no shortcut and no submenu read. Port of upstream's RawMenuLevelItem. |
| [RawNode](/api/E2E.Desktop/RawNode/) | One node of a driver snapshot. Port of upstream's RawNode. |
| [RawSnapshot](/api/E2E.Desktop/RawSnapshot/) | The data of a driver snapshot. Port of upstream's RawSnapshot. |
| [RawWindow](/api/E2E.Desktop/RawWindow/) | One window of a process, as listWindows answers. Port of upstream's RawWindow. |
| [ReleasedClipboard](/api/E2E.Desktop/ReleasedClipboard/) | What ReleaseClipboardAsync(uint) answers: whether the clipboard went back. Never what it holds. |
| [Reopened](/api/E2E.Desktop/Reopened/) | What ReopenAsync came to. Upstream's Reopened. |
| [ResolvedDesktopOptions](/api/E2E.Desktop/ResolvedDesktopOptions/) | The options with defaults applied, checked once at config load. Port of upstream's ResolvedDesktopOptions. |
| [ResolvedLaunchArguments](/api/E2E.Desktop/ResolvedLaunchArguments/) | Launch arguments after the checks: a list of strings, or an object of argument name to value (upstream's ResolvedLaunchArguments, readonly string[] \| LaunchArgumentValues). Exactly one of List and Values is set. .NET-only holder: C# has no union type. |
| [RunningCopy](/api/E2E.Desktop/RunningCopy/) | A copy of an app that runs now, as RunningCopiesAsync answers: one a session may attach to. Upstream's RunningCopy. |
| [ScreenshotRequest](/api/E2E.Desktop/ScreenshotRequest/) | The options of ScreenshotAsync(ScreenshotRequest). |
| [ScreenshotResult](/api/E2E.Desktop/ScreenshotResult/) | What ScreenshotAsync(ScreenshotRequest) answers. |
| [ScrollTargets](/api/E2E.Desktop/ScrollTargets/) | The first scrollable node along each axis, which the observation root's swipe in that direction scrolls. |
| [SnapshotRequest](/api/E2E.Desktop/SnapshotRequest/) | The options of SnapshotAsync(SnapshotRequest). OffscreenItems reads the items of a long list that are out of view too, after the rest of the window, as far as the node budget and the deadline go; without it they are left out and counted (Elided). |
| [SnapshotWindow](/api/E2E.Desktop/SnapshotWindow/) | The window a snapshot read, upstream's RawSnapshot.window. |
| [StatusItemsRequest](/api/E2E.Desktop/StatusItemsRequest/) | The options of StatusItemsAsync(StatusItemsRequest). OffscreenItems reads the items of a long list in an open menu or popover that are out of view too, as SnapshotRequest does for a window; without it they are left out and counted (Elided). Upstream's StatusItemsOptions. |

## Structs

| Type | Summary |
| --- | --- |
| [Rect](/api/E2E.Desktop/Rect/) | A rectangle in screen points, as the driver reports bounds. Port of upstream's Rect in nodes.ts. |

## Interfaces

| Type | Summary |
| --- | --- |
| [IDesktopDriver](/api/E2E.Desktop/IDesktopDriver/) | What the driver can do: one function per native call. Port of upstream's DesktopDriver in driver.ts, whose native side is the e2e-desktop-napi crate. The implementations are MacOsDriver and WindowsDriver; tests script a fake one. |

## Enums

| Type | Summary |
| --- | --- |
| [DesktopSnapshotMode](/api/E2E.Desktop/DesktopSnapshotMode/) | What an observation captures. .NET-only enum for upstream's 'full' \| 'interactive' string union. |
