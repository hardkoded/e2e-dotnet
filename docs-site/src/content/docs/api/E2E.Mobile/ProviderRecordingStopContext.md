---
title: "ProviderRecordingStopContext"
description: "Handed to StopAsync, once per recording."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProviderRecordingStopContext"
  hidden: true
---

<a id="E2E_Mobile_ProviderRecordingStopContext"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record ProviderRecordingStopContext : IEquatable<ProviderRecordingStopContext>
```


Handed to `StopAsync`, once per recording.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ProviderRecordingStopContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ProviderRecording.cs)

## Properties

<a id="E2E_Mobile_ProviderRecordingStopContext_Dir_"></a>
<a id="E2E_Mobile_ProviderRecordingStopContext_Dir"></a>

### Dir


```csharp
public required string Dir { get; init; }
```


Absolute directory, already created, a recording written as a file goes into.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
