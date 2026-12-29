---
title: "DesktopScreenMembers"
description: "What this engine adds to each screen of a context: its mouse. Upstream's DesktopScreen adds mouse to the core screen; C# objects take no members at run time,..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopScreenMembers"
  hidden: true
---

<a id="E2E_Desktop_DesktopScreenMembers"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopScreenMembers
```


What this engine adds to each `screen` of a `context`: its mouse. Upstream's `DesktopScreen` adds `mouse` to the core
screen; C# objects take no members at run time, so a test reads it as `screen.Members<DesktopScreenMembers>().Mouse`
(`Members<T>`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopScreenMembers_Mouse_"></a>
<a id="E2E_Desktop_DesktopScreenMembers_Mouse"></a>

### Mouse


```csharp
public DesktopMouse Mouse { get; }
```


Physical pointer input in this window's coordinates. Requires [PhysicalInput](/api/E2E.Desktop/DesktopOptions/#E2E_Desktop_DesktopOptions_PhysicalInput). Upstream's `mouse`.

**Value:** [DesktopMouse](/api/E2E.Desktop/DesktopMouse/)
