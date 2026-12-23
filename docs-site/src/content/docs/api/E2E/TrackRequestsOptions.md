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
Only bodies of up to 512 KiB are kept, 16 MiB per tracker in all until [Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear). Redirects,
other URL schemes, attachments, event streams, and bodies declared above 512 KiB are not captured. A body that was not
kept is read from the browser when asked for, which can fail once the browser has evicted it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
