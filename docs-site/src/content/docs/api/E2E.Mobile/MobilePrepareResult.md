---
title: "MobilePrepareResult"
description: "What prepare reports back: the workers the target can use, and what it bound for each."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobilePrepareResult"
  hidden: true
---

<a id="E2E_Mobile_MobilePrepareResult"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobilePrepareResult : IEquatable<MobilePrepareResult>
```


What prepare reports back: the workers the target can use, and what it bound for each.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobilePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Properties

<a id="E2E_Mobile_MobilePrepareResult_Limit_"></a>
<a id="E2E_Mobile_MobilePrepareResult_Limit"></a>

### Limit


```csharp
public int? Limit { get; init; }
```


The most runtimes the target runs at once; one for an attached agent-device session. Upstream's `limit` of `EngineProvisionResult`.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_MobilePrepareResult_ReceiptDir_"></a>
<a id="E2E_Mobile_MobilePrepareResult_ReceiptDir"></a>

### ReceiptDir


```csharp
public string? ReceiptDir { get; init; }
```


The directory the target's workers keep their storage cleanup receipts in, which a replacement worker shares. Upstream's `receiptDir` of each resource `prepare` returns. Null when prepare bound nothing.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobilePrepareResult_ReservedResources_"></a>
<a id="E2E_Mobile_MobilePrepareResult_ReservedResources"></a>

### ReservedResources


```csharp
public IReadOnlyList<string>? ReservedResources { get; init; }
```


The ids of the local devices this prepare bound, normalized as `Reservations` does. Upstream's `reservedResources` of `prepareLocal`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobilePrepareResult_Resources_"></a>
<a id="E2E_Mobile_MobilePrepareResult_Resources"></a>

### Resources


```csharp
public IReadOnlyList<MobileResource>? Resources { get; init; }
```


One resource per bound worker, each with its device and warmed session. Upstream's `resources` of `EngineProvisionResult`. Null when
prepare bound nothing.

**Value:** [IReadOnlyList&lt;MobileResource&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobilePrepareResult_Workers_"></a>
<a id="E2E_Mobile_MobilePrepareResult_Workers"></a>

### Workers


```csharp
public int? Workers { get; init; }
```


The worker cap of the target, one per bound device. Null when prepare bound nothing.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)
