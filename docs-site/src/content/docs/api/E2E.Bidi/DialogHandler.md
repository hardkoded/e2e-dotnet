---
title: "DialogHandler"
description: "What answers dialogs: always accept, always dismiss, or a function that decides. Upstream's DialogHandler."
editUrl: false
prev: false
next: false
sidebar:
  label: "DialogHandler"
  hidden: true
---

<a id="E2E_Bidi_DialogHandler"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class DialogHandler
```


What answers dialogs: always accept, always dismiss, or a function that decides. Upstream's `DialogHandler`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Dialogs.cs)

## Properties

<a id="E2E_Bidi_DialogHandler_Accept_"></a>
<a id="E2E_Bidi_DialogHandler_Accept"></a>

### Accept


```csharp
public static DialogHandler Accept { get; }
```


Accepts every dialog.

**Value:** [DialogHandler](./)

<a id="E2E_Bidi_DialogHandler_Dismiss_"></a>
<a id="E2E_Bidi_DialogHandler_Dismiss"></a>

### Dismiss


```csharp
public static DialogHandler Dismiss { get; }
```


Dismisses every dialog.

**Value:** [DialogHandler](./)

## Operators

<a id="E2E_Bidi_DialogHandler_op_Implicit_"></a>
<a id="E2E_Bidi_DialogHandler_op_Implicit_System_Func_E2E_Bidi_Dialog_System_Threading_Tasks_Task___E2E_Bidi_DialogHandler"></a>

### `implicit operator DialogHandler(Func<Dialog, Task>)`


```csharp
public static implicit operator DialogHandler(Func<Dialog, Task> handler)
```


A handler that runs `handler` for each dialog.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Func&lt;Dialog, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [DialogHandler](./)
