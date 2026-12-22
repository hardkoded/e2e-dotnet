---
title: "ProviderRecording"
description: "A recording a provider's service makes of the device it leased, as RecordAsync started it."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProviderRecording"
  hidden: true
---

<a id="E2E_Mobile_ProviderRecording"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public abstract class ProviderRecording
```


A recording a provider's service makes of the device it leased, as `RecordAsync` started it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ProviderRecording.cs)

## Properties

<a id="E2E_Mobile_ProviderRecording_StartedAt_"></a>
<a id="E2E_Mobile_ProviderRecording_StartedAt"></a>

### StartedAt


```csharp
public abstract DateTimeOffset StartedAt { get; }
```


When the recording started. Its first frame is at or just after it.

**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

## Methods

<a id="E2E_Mobile_ProviderRecording_StopAsync_"></a>
<a id="E2E_Mobile_ProviderRecording_StopAsync_E2E_Mobile_ProviderRecordingStopContext_System_Threading_CancellationToken_"></a>

### StopAsync(ProviderRecordingStopContext, CancellationToken)


```csharp
public abstract Task<ProviderRecordingResult> StopAsync(ProviderRecordingStopContext context, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [ProviderRecordingStopContext](/api/E2E.Mobile/ProviderRecordingStopContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ProviderRecordingResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
