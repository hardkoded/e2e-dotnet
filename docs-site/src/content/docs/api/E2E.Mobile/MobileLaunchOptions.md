---
title: "MobileLaunchOptions"
description: "Engine-specific settings of one mobile client, as upstream's MobileLaunchOptions (engine.ts): the overrides of a context or launch, or a launch's settings."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileLaunchOptions"
  hidden: true
---

<a id="E2E_Mobile_MobileLaunchOptions"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileLaunchOptions : IEquatable<MobileLaunchOptions>
```


Engine-specific settings of one mobile client, as upstream's `MobileLaunchOptions` (`engine.ts`): the
`overrides` of a context or launch, or a launch's settings.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileLaunchOptions.cs)

## Properties

<a id="E2E_Mobile_MobileLaunchOptions_Device_"></a>
<a id="E2E_Mobile_MobileLaunchOptions_Device"></a>

### Device


```csharp
public required string Device { get; init; }
```


Select one local device by name, simulator UDID or Android serial for this launch. Omitted, the launch uses the
target's pool. Upstream's `MobileLaunchOptions.device`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
