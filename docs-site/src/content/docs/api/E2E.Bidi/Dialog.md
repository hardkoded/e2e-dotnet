---
title: "Dialog"
description: "A native dialog as a test's handler sees it. Upstream's Dialog in dialogs.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "Dialog"
  hidden: true
---

<a id="E2E_Bidi_Dialog"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class Dialog
```


A native dialog as a test's handler sees it. Upstream's `Dialog` in `dialogs.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Dialogs.cs)

## Properties

<a id="E2E_Bidi_Dialog_DefaultValue_"></a>
<a id="E2E_Bidi_Dialog_DefaultValue"></a>

### DefaultValue


```csharp
public string DefaultValue { get; }
```


The text a prompt shows in its field before anyone types; empty for the other kinds.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_Dialog_Message_"></a>
<a id="E2E_Bidi_Dialog_Message"></a>

### Message


```csharp
public string Message { get; }
```


The dialog's text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_Dialog_Type_"></a>
<a id="E2E_Bidi_Dialog_Type"></a>

### Type


```csharp
public DialogType Type { get; }
```


The native dialog kind, independent of its message.

**Value:** [DialogType](/api/E2E.Engine/DialogType/)

## Methods

<a id="E2E_Bidi_Dialog_AcceptAsync_"></a>
<a id="E2E_Bidi_Dialog_AcceptAsync_System_String_"></a>

### AcceptAsync(string?)


```csharp
public Task AcceptAsync(string? text = null)
```


Accepts the dialog once, with `text` in a prompt's field.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_Dialog_DismissAsync_"></a>
<a id="E2E_Bidi_Dialog_DismissAsync"></a>

### DismissAsync()


```csharp
public Task DismissAsync()
```


Dismisses the dialog once.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
