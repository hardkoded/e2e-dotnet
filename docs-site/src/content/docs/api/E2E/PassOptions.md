---
title: "PassOptions"
description: "How ToPassAsync retries a block. Upstream's PassOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "PassOptions"
  hidden: true
---

<a id="E2E_PassOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class PassOptions
```


How `ToPassAsync` retries a block. Upstream's `PassOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/PassOptions.cs)

## Properties

<a id="E2E_PassOptions_Intervals_"></a>
<a id="E2E_PassOptions_Intervals"></a>

### Intervals


```csharp
public IReadOnlyList<TimeSpan>? Intervals { get; init; }
```


Pauses between tries. The last pause repeats. In the config's `toPass` default they default to 100, 250, 500 and 1000 milliseconds. On a
call they default to the configured value when a test, suite hook, or hosted session supplies it, else 100, 250, 500 and 1000. Each is a
positive whole number of milliseconds, and the list is not empty (`INVALID_CONFIG` otherwise).

**Value:** [IReadOnlyList&lt;TimeSpan&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_PassOptions_Timeout_"></a>
<a id="E2E_PassOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Timeout. In the config's `toPass` default (`expect.toPass`, or its older spelling `toPass`) it defaults to 0: only the test, hook, or session deadline applies. On a call it defaults to the
configured value when a test, suite hook, or hosted session supplies it, else 0. With none of them active, 0 is `INVALID_CONFIG`
(a cancellation token that can end also bounds it). A negative value is `INVALID_CONFIG`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
