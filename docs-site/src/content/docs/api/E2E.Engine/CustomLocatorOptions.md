---
title: "CustomLocatorOptions"
description: "What CustomLocator takes beside the screen and the query. Upstream's CustomLocatorOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "CustomLocatorOptions"
  hidden: true
---

<a id="E2E_Engine_CustomLocatorOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record CustomLocatorOptions : IEquatable<CustomLocatorOptions>
```


What `CustomLocator` takes beside the screen and the query. Upstream's `CustomLocatorOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CustomLocatorOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtend.cs)

## Properties

<a id="E2E_Engine_CustomLocatorOptions_Api_"></a>
<a id="E2E_Engine_CustomLocatorOptions_Api"></a>

### Api


```csharp
public string? Api { get; init; }
```


The member named in an `INVALID_LOCATOR`, such as `screen.locator({ within })`; `customLocator` when absent.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_CustomLocatorOptions_Within_"></a>
<a id="E2E_Engine_CustomLocatorOptions_Within"></a>

### Within


```csharp
public Locator? Within { get; init; }
```


A test's locator to run the query from each node of, as a platform chains one selector after another. One from another engine session,
or from another screen than the one given when both name one, is `INVALID_LOCATOR` naming [Api](#E2E_Engine_CustomLocatorOptions_Api).

**Value:** [Locator](/api/E2E/Locator/)
