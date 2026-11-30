---
title: "ServiceStartContext"
description: "Context passed to a service's Start function (upstream's ServiceStartContext, types/services.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServiceStartContext"
  hidden: true
---

<a id="E2E_ServiceStartContext"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ServiceStartContext : IEquatable<ServiceStartContext>
```


Context passed to a service's [Start](/api/E2E/Service/#E2E_Service_Start) function (upstream's `ServiceStartContext`, `types/services.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ServiceStartContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Service.cs)

## Constructors

<a id="E2E_ServiceStartContext__ctor_"></a>
<a id="E2E_ServiceStartContext__ctor_System_Threading_CancellationToken_"></a>

### ServiceStartContext(CancellationToken)


```csharp
public ServiceStartContext(CancellationToken Signal)
```


Context passed to a service's [Start](/api/E2E/Service/#E2E_Service_Start) function (upstream's `ServiceStartContext`, `types/services.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancelled in these cases: startup is cancelled, or the service does not yield within [StartupTimeout](/api/E2E/Service/#E2E_Service_StartupTimeout) (60 seconds by default); when the services are no longer needed, the code after `yield` does not finish within [ShutdownTimeout](/api/E2E/Service/#E2E_Service_ShutdownTimeout) (10 seconds by default); and Ctrl+C is pressed a second time in `e2e run` or `e2e explore`. Upstream's `signal`, an `AbortSignal`. |

## Properties

<a id="E2E_ServiceStartContext_Signal_"></a>
<a id="E2E_ServiceStartContext_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Cancelled in these cases: startup is cancelled, or the service does not yield within [StartupTimeout](/api/E2E/Service/#E2E_Service_StartupTimeout) (60 seconds by
default); when the services are no longer needed, the code after `yield` does not finish within [ShutdownTimeout](/api/E2E/Service/#E2E_Service_ShutdownTimeout)
(10 seconds by default); and Ctrl+C is pressed a second time in `e2e run` or `e2e explore`. Upstream's `signal`, an
`AbortSignal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)
