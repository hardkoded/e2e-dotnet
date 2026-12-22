---
title: "ProviderRecordingTarget"
description: "Where the attempt's recording lands and who made it, for StopProviderRecordingAsync."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProviderRecordingTarget"
  hidden: true
---

<a id="E2E_Mobile_ProviderRecordingTarget"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record ProviderRecordingTarget : IEquatable<ProviderRecordingTarget>
```


Where the attempt's recording lands and who made it, for `StopProviderRecordingAsync`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ProviderRecordingTarget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ProviderRecording.cs)

## Properties

<a id="E2E_Mobile_ProviderRecordingTarget_Dir_"></a>
<a id="E2E_Mobile_ProviderRecordingTarget_Dir"></a>

### Dir


```csharp
public required string Dir { get; init; }
```


Absolute directory, the engine's own, that the provider's recording is saved into. The session streams the file from there into
the attempt's folder; the engine keeps it until the handle is disposed.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProviderRecordingTarget_LeaseId_"></a>
<a id="E2E_Mobile_ProviderRecordingTarget_LeaseId"></a>

### LeaseId


```csharp
public required string LeaseId { get; init; }
```


The lease the recording covers, named in error messages.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProviderRecordingTarget_Provider_"></a>
<a id="E2E_Mobile_ProviderRecordingTarget_Provider"></a>

### Provider


```csharp
public required string Provider { get; init; }
```


The provider as error messages name it: `device provider "browserstack"`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
