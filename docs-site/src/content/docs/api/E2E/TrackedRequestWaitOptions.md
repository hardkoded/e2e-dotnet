---
title: "TrackedRequestWaitOptions"
description: "Options for WaitForAsync."
editUrl: false
prev: false
next: false
sidebar:
  label: "TrackedRequestWaitOptions"
  hidden: true
---

<a id="E2E_TrackedRequestWaitOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record TrackedRequestWaitOptions : IEquatable<TrackedRequestWaitOptions>
```


Options for `WaitForAsync`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;TrackedRequestWaitOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Properties

<a id="E2E_TrackedRequestWaitOptions_Stage_"></a>
<a id="E2E_TrackedRequestWaitOptions_Stage"></a>

### Stage


```csharp
public TrackedRequestStage Stage { get; init; }
```


When the wait resolves.

**Value:** [TrackedRequestStage](/api/E2E/TrackedRequestStage/)

<a id="E2E_TrackedRequestWaitOptions_Timeout_"></a>
<a id="E2E_TrackedRequestWaitOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long to wait. Defaults to the action timeout, capped by the test deadline; [Zero](https://learn.microsoft.com/dotnet/api/system.timespan.zero) waits until the
test deadline.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
