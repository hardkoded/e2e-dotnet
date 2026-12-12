---
title: "Reopened"
description: "What ReopenAsync came to. Upstream's Reopened."
editUrl: false
prev: false
next: false
sidebar:
  label: "Reopened"
  hidden: true
---

<a id="E2E_Desktop_Reopened"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record Reopened : IEquatable<Reopened>
```


What `ReopenAsync` came to. Upstream's `Reopened`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Reopened&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_Reopened__ctor_"></a>
<a id="E2E_Desktop_Reopened__ctor_System_Boolean_System_Boolean_"></a>

### Reopened(bool, bool)


```csharp
public Reopened(bool Sent, bool Window)
```


What `ReopenAsync` came to. Upstream's `Reopened`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Sent` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the reopen event was sent: not when the app had a window already. |
| `Window` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the app shows a window now. |

## Properties

<a id="E2E_Desktop_Reopened_Sent_"></a>
<a id="E2E_Desktop_Reopened_Sent"></a>

### Sent


```csharp
public bool Sent { get; init; }
```


Whether the reopen event was sent: not when the app had a window already.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_Reopened_Window_"></a>
<a id="E2E_Desktop_Reopened_Window"></a>

### Window


```csharp
public bool Window { get; init; }
```


Whether the app shows a window now.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
