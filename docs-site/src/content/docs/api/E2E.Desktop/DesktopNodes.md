---
title: "DesktopNodes"
description: "The native driver's snapshot tree projected onto the contract's semantic nodes. The driver speaks one closed role and state vocabulary (the one agent-desktop..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopNodes"
  hidden: true
---

<a id="E2E_Desktop_DesktopNodes"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopNodes
```


The native driver's snapshot tree projected onto the contract's semantic nodes. The driver speaks one closed role and state vocabulary (the one
agent-desktop defined, which the engine was first built on); this maps it onto the ARIA names `screen.getByRole` and the agent use on every
other engine, so `getByRole('textbox')` means the same field in a browser, on a phone, and in a desktop app. .NET-only holder name
(C# has no free functions): upstream's `projectSnapshot` and its tables in `nodes.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Fields

<a id="E2E_Desktop_DesktopNodes_RootId"></a>

### RootId


```csharp
public const string RootId = "root"
```


The observation root's id: one window, the same id across observations, as the contract requires. Upstream's `ROOT_ID`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_DesktopNodes_ProjectSnapshot_"></a>
<a id="E2E_Desktop_DesktopNodes_ProjectSnapshot_E2E_Desktop_RawSnapshot_System_Func_System_String_System_String__E2E_Desktop_ProjectionOptions_"></a>

### `ProjectSnapshot(RawSnapshot, Func<string?, string>, ProjectionOptions?)`


```csharp
public static ProjectedScreen ProjectSnapshot(RawSnapshot raw, Func<string?, string> idFor, ProjectionOptions? options = null)
```


Projects one snapshot. `idFor` turns a node's identity (its parent's id, and its own role and developer id or name) into the id
the harness sees: the caller hands out the same id for the same identity across observations, so a control keeps its id for as long as it
exists, as the contract asks. A node with a look-alike sibling has no identity (null) and gets a new id, which no later snapshot gives out
again. The window is always `root`. Wrappers nothing reads (anonymous groups) are dropped and their children lifted, so the model reads
the controls, not the scaffolding (the driver leaves the window's title-bar buttons out). Every node of a minimized window is hidden:
accessibility still reads its controls, but nothing of it is on screen. Upstream's `projectSnapshot`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `raw` | [RawSnapshot](/api/E2E.Desktop/RawSnapshot/) |  |
| `idFor` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [ProjectionOptions](/api/E2E.Desktop/ProjectionOptions/) |  |

**Returns:** [ProjectedScreen](/api/E2E.Desktop/ProjectedScreen/)

<a id="E2E_Desktop_DesktopNodes_WithStatusItems_"></a>
<a id="E2E_Desktop_DesktopNodes_WithStatusItems_E2E_Desktop_ProjectedScreen_E2E_Desktop_ProjectedScreen_"></a>

### WithStatusItems(ProjectedScreen, ProjectedScreen)


```csharp
public static ProjectedScreen WithStatusItems(ProjectedScreen screen, ProjectedScreen items)
```


A window's screen with the app's status items beside it: their `menubar` is the last child of the window, and their nodes keep
bindings with no window. A read of either cut short cuts the screen short, and a list either left out items of makes the screen one
that did. Upstream's `withStatusItems`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [ProjectedScreen](/api/E2E.Desktop/ProjectedScreen/) |  |
| `items` | [ProjectedScreen](/api/E2E.Desktop/ProjectedScreen/) |  |

**Returns:** [ProjectedScreen](/api/E2E.Desktop/ProjectedScreen/)
