---
title: "E2E.Electron.Cdp"
description: "Public types in the `E2E.Electron.Cdp` namespace."
editUrl: false
sidebar:
  label: "E2E.Electron.Cdp"
---

[API reference](/api/)

Public types in the `E2E.Electron.Cdp` namespace.

## Classes

| Type | Summary |
| --- | --- |
| [Connection](/api/E2E.Electron.Cdp/Connection/) | One connection. Sessions are flat (Target.attachToTarget with flatten: true): every target's traffic shares the transport and is routed by its session id. Upstream's Connection. |
| [HeldInput](/api/E2E.Electron.Cdp/HeldInput/) | Keys and mouse buttons screen.keyboard.down and screen.mouse.down hold across an app's windows. Upstream's HeldInput. |
| [Input](/api/E2E.Electron.Cdp/Input/) | Trusted input over Input.: a keyboard, a mouse, and a touchscreen for one page, sharing what screen.keyboard.down and screen.mouse.down hold across the app's windows while keeping a gesture's own chords and presses on its page. Port of upstream's cdp/input.ts; this holder carries its free functions (hasKey). |
| [Keyboard](/api/E2E.Electron.Cdp/Keyboard/) | A page's keyboard. Upstream's Keyboard. |
| [KeyDescription](/api/E2E.Electron.Cdp/KeyDescription/) | One key as a key event describes it. Upstream's KeyDescription. |
| [Keys](/api/E2E.Electron.Cdp/Keys/) | The keys of a US keyboard as Chromium's Input.dispatchKeyEvent takes them, and the editing commands macOS runs only when a key event names them. Characters outside this layout have no key: they are inserted as text. Port of upstream's cdp/keys.ts. |
| [Mouse](/api/E2E.Electron.Cdp/Mouse/) | The page's mouse, in viewport CSS pixels. A press that moves over a draggable element starts an HTML drag, which Chromium carries through from these events alone: the moves after it are its dragover, and the release its drop. Upstream's Mouse. |
| [ProtocolError](/api/E2E.Electron.Cdp/ProtocolError/) | A protocol command's failure: the method that failed and the protocol's own error code. Port of upstream's ProtocolError in cdp/connection.ts. |
| [Session](/api/E2E.Electron.Cdp/Session/) | One flat protocol session: the endpoint itself (an empty id) or an attached target. Upstream's Session. |
| [Touchscreen](/api/E2E.Electron.Cdp/Touchscreen/) | The page's touchscreen, one finger, in viewport CSS pixels. Each event carries the modifiers the keyboard holds, as the mouse's do. A finger that is down is lifted with EndAsync(), or CancelAsync() when the gesture fails, so the app never reads the failed gesture as a tap. Upstream's Touchscreen. |
| [Transports](/api/E2E.Electron.Cdp/Transports/) | The transports: pipeTransport of upstream's dom/src/cdp/connection.ts here, webSocketTransport of electron/src/cdp/websocket.ts in WebSocket.cs. .NET-only holder name: C# has no free functions. Commands and events are untyped JSON, since there is no devtools-protocol typing package. |

## Interfaces

| Type | Summary |
| --- | --- |
| [IInputTarget](/api/E2E.Electron.Cdp/IInputTarget/) | The page input is sent to. Upstream's InputTarget. |
| [ITransport](/api/E2E.Electron.Cdp/ITransport/) | Carries whole protocol messages in both directions. Upstream's Transport. |

## Enums

| Type | Summary |
| --- | --- |
| [Modifier](/api/E2E.Electron.Cdp/Modifier/) | One of the modifier keys. Upstream's Modifier. |
| [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) | A mouse button. Upstream's MouseButton; the wire names are left, right and middle. |
