---
title: "RouteOptions"
description: "Options for RouteAsync."
editUrl: false
prev: false
next: false
sidebar:
  label: "RouteOptions"
  hidden: true
---

<a id="E2E_RouteOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record RouteOptions : IEquatable<RouteOptions>
```


Options for `RouteAsync`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RouteOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Browser.cs)

## Properties

<a id="E2E_RouteOptions_Times_"></a>
<a id="E2E_RouteOptions_Times"></a>

### Times


```csharp
public int? Times { get; init; }
```


How many matching requests the route handles. Later ones go to the routes registered before it, or the network.
It must be at least 1.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)
