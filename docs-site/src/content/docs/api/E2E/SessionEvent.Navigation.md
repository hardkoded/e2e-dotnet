---
title: "SessionEvent.Navigation"
description: "Where the app went on its own, as one line: navigated to /login. Upstream's { type: 'navigation', line }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.Navigation"
  hidden: true
---

<a id="E2E_SessionEvent_Navigation"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.Navigation : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.Navigation>
```


Where the app went on its own, as one line: `navigated to /login`. Upstream's `{ type: 'navigation', line }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Navigation&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Navigation__ctor_"></a>
<a id="E2E_SessionEvent_Navigation__ctor_System_String_"></a>

### Navigation(string)


```csharp
public Navigation(string Line)
```


Where the app went on its own, as one line: `navigated to /login`. Upstream's `{ type: 'navigation', line }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Line` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line, with the host's secrets redacted. |

## Properties

<a id="E2E_SessionEvent_Navigation_Line_"></a>
<a id="E2E_SessionEvent_Navigation_Line"></a>

### Line


```csharp
public string Line { get; init; }
```


The line, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
