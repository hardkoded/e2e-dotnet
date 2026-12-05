---
title: "Dialog"
description: "An alert or confirm as a test's handler sees it. Upstream's Dialog."
editUrl: false
prev: false
next: false
sidebar:
  label: "Dialog"
  hidden: true
---

<a id="E2E_Electron_Dialog"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class Dialog
```


An `alert` or `confirm` as a test's handler sees it. Upstream's `Dialog`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Dialogs.cs)

## Properties

<a id="E2E_Electron_Dialog_Message_"></a>
<a id="E2E_Electron_Dialog_Message"></a>

### Message


```csharp
public string Message { get; }
```


The dialog's text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Dialog_Type_"></a>
<a id="E2E_Electron_Dialog_Type"></a>

### Type


```csharp
public DialogType Type { get; }
```


The dialog kind.

**Value:** [DialogType](/api/E2E.Electron/DialogType/)

## Methods

<a id="E2E_Electron_Dialog_AcceptAsync_"></a>
<a id="E2E_Electron_Dialog_AcceptAsync"></a>

### AcceptAsync()


```csharp
public Task AcceptAsync()
```


Accepts the dialog once, as clicking OK does.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Dialog_DismissAsync_"></a>
<a id="E2E_Electron_Dialog_DismissAsync"></a>

### DismissAsync()


```csharp
public Task DismissAsync()
```


Dismisses the dialog once.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
