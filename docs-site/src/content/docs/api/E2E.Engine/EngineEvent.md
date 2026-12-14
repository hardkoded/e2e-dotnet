---
title: "EngineEvent"
description: "One thing the app or the engine did on its own, reported through OnEvent: a notice, a console line, a page error, a failed request, a system line, a navigati..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent"
  hidden: true
---

<a id="E2E_Engine_EngineEvent"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public abstract record EngineEvent : IEquatable<EngineEvent>
```


One thing the app or the engine did on its own, reported through [OnEvent](/api/E2E.Engine/EngineOpenOptions/#E2E_Engine_EngineOpenOptions_OnEvent): a notice, a console line, a page
error, a failed request, a system line, a navigation, a download, a trace snapshot, or a failure no step awaited. Upstream's
`EngineEvent` (`engine/index.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [EngineEvent.Console](/api/E2E.Engine/EngineEvent.Console/), [EngineEvent.Download](/api/E2E.Engine/EngineEvent.Download/), [EngineEvent.Failure](/api/E2E.Engine/EngineEvent.Failure/), [EngineEvent.Navigation](/api/E2E.Engine/EngineEvent.Navigation/), [EngineEvent.Network](/api/E2E.Engine/EngineEvent.Network/), [EngineEvent.Notice](/api/E2E.Engine/EngineEvent.Notice/), [EngineEvent.PageError](/api/E2E.Engine/EngineEvent.PageError/), [EngineEvent.Snapshot](/api/E2E.Engine/EngineEvent.Snapshot/), [EngineEvent.System](/api/E2E.Engine/EngineEvent.System/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)
