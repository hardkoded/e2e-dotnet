---
title: "TrackRequestsOptions"
description: "Options for context.TrackRequestsAsync."
editUrl: false
prev: false
next: false
sidebar:
  label: "TrackRequestsOptions"
  hidden: true
---

<a id="E2E_TrackRequestsOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record TrackRequestsOptions : IEquatable<TrackRequestsOptions>
```


Options for `context.TrackRequestsAsync`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;TrackRequestsOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Properties

<a id="E2E_TrackRequestsOptions_CaptureBodies_"></a>
<a id="E2E_TrackRequestsOptions_CaptureBodies"></a>

### CaptureBodies


```csharp
public bool CaptureBodies { get; init; }
```


Eagerly buffer bounded `http(s)` response bodies as responses arrive, so the response's `BodyAsync`, `TextAsync`,
and `JsonAsync` keep working after the page navigates or evicts its network buffer. Defaults to `true`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
