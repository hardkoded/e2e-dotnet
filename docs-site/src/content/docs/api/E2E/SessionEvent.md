---
title: "SessionEvent"
description: "What happened outside operations, on a host or any session of it, as OnEvent hears it. Upstream's SessionEvent (engine/session.ts), the engine events other t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent"
  hidden: true
---

<a id="E2E_SessionEvent"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public abstract record SessionEvent : IEquatable<SessionEvent>
```


What happened outside operations, on a host or any session of it, as [OnEvent](/api/E2E/PrepareOptions/#E2E_PrepareOptions_OnEvent) hears it. Upstream's `SessionEvent`
(`engine/session.ts`), the engine events other than a download or a snapshot: [SessionEvent.Notice](/api/E2E/SessionEvent.Notice/), [SessionEvent.Console](/api/E2E/SessionEvent.Console/),
[SessionEvent.PageError](/api/E2E/SessionEvent.PageError/), [SessionEvent.Network](/api/E2E/SessionEvent.Network/), [SessionEvent.System](/api/E2E/SessionEvent.System/), [SessionEvent.Navigation](/api/E2E/SessionEvent.Navigation/), and [SessionEvent.Failure](/api/E2E/SessionEvent.Failure/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [SessionEvent.Console](/api/E2E/SessionEvent.Console/), [SessionEvent.Failure](/api/E2E/SessionEvent.Failure/), [SessionEvent.Navigation](/api/E2E/SessionEvent.Navigation/), [SessionEvent.Network](/api/E2E/SessionEvent.Network/), [SessionEvent.Notice](/api/E2E/SessionEvent.Notice/), [SessionEvent.PageError](/api/E2E/SessionEvent.PageError/), [SessionEvent.System](/api/E2E/SessionEvent.System/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)
