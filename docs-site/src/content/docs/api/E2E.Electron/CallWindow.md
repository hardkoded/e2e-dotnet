---
title: "CallWindow"
description: "Where a call goes among the app's windows: the shown one for a call that names no screen, else the one its screen names. CallWindow.None is an app with no op..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CallWindow"
  hidden: true
---

<a id="E2E_Electron_CallWindow"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public abstract record CallWindow : IEquatable<CallWindow>
```


Where a call goes among the app's windows: the shown one for a call that names no screen, else the one its screen names. [CallWindow.None](/api/E2E.Electron/CallWindow.None/) is an
app with no open window, which leaves no first one to have closed: the next to open is both. [CallWindow.Closed](/api/E2E.Electron/CallWindow.Closed/) is a window a call names that is
no longer open, which no other stands in for. What either fails with is the caller's to say. Upstream's `CallWindow`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CallWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [CallWindow.Closed](/api/E2E.Electron/CallWindow.Closed/), [CallWindow.Found](/api/E2E.Electron/CallWindow.Found/), [CallWindow.None](/api/E2E.Electron/CallWindow.None/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Windows.cs)
