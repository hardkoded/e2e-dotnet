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
public ServiceStartContext(CancellationToken signal)
```


A context for a service that needs no other service.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

<a id="E2E_ServiceStartContext__ctor_System_Threading_CancellationToken_E2E_ServiceValues_"></a>

### ServiceStartContext(CancellationToken, ServiceValues)


```csharp
public ServiceStartContext(CancellationToken Signal, ServiceValues Services)
```


Context passed to a service's [Start](/api/E2E/Service/#E2E_Service_Start) function (upstream's `ServiceStartContext`, `types/services.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancelled when: startup is cancelled, another service fails while this one is still starting, or the service does not yield within [StartupTimeout](/api/E2E/Service/#E2E_Service_StartupTimeout) (60 seconds by default); the code after `yield` does not finish within [ShutdownTimeout](/api/E2E/Service/#E2E_Service_ShutdownTimeout) (10 seconds by default); or Ctrl+C is pressed a second time in `e2e run` or `e2e explore`, during the tests or while services are stopping. Upstream's `signal`, an `AbortSignal`. |
| `Services` | [ServiceValues](/api/E2E/ServiceValues/) | The values of the services in [Needs](/api/E2E/Service/#E2E_Service_Needs), keyed by name (upstream's `services`). A service the start function does not list has no entry. |

## Properties

<a id="E2E_ServiceStartContext_Env_"></a>
<a id="E2E_ServiceStartContext_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?> Env { get; init; }
```


The environment variables of the runner (upstream's `env`): the environment the run resolves against, such as
`E2EFixture.RunEnvironment` when a fixture overrides it; this process's when the run sets none.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ServiceStartContext_Fail_"></a>
<a id="E2E_ServiceStartContext_Fail"></a>

### Fail


```csharp
public Action<Exception> Fail { get; init; }
```


Reports a failure the service cannot recover from after it yielded, such as its process exiting (upstream's `fail`). Ignored before
the yield, after the first report, and once the service stops. `e2e mcp` then starts the service again for the next open. A test run
does not: the targets that depend on the service run no more tests, and their tests fail with `APP_UNREACHABLE`.

**Value:** [Action&lt;Exception&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_ServiceStartContext_Notice_"></a>
<a id="E2E_ServiceStartContext_Notice"></a>

### Notice


```csharp
public Action<string> Notice { get; init; }
```


Emits a one-line progress or diagnostic notice for this service (upstream's `notice`). Keep secrets out of it.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_ServiceStartContext_ProjectRoot_"></a>
<a id="E2E_ServiceStartContext_ProjectRoot"></a>

### ProjectRoot


```csharp
public string ProjectRoot { get; init; }
```


The absolute project root directory (upstream's `projectRoot`). Resolve relative paths against it. Unset, the current directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServiceStartContext_Services_"></a>
<a id="E2E_ServiceStartContext_Services"></a>

### Services


```csharp
public ServiceValues Services { get; init; }
```


The values of the services in [Needs](/api/E2E/Service/#E2E_Service_Needs), keyed by name (upstream's `services`). A service the start function does not
list has no entry.

**Value:** [ServiceValues](/api/E2E/ServiceValues/)

<a id="E2E_ServiceStartContext_Signal_"></a>
<a id="E2E_ServiceStartContext_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Cancelled when: startup is cancelled, another service fails while this one is still starting, or the service does not yield within
[StartupTimeout](/api/E2E/Service/#E2E_Service_StartupTimeout) (60 seconds by default); the code after `yield` does not finish within
[ShutdownTimeout](/api/E2E/Service/#E2E_Service_ShutdownTimeout) (10 seconds by default); or Ctrl+C is pressed a second time in `e2e run` or
`e2e explore`, during the tests or while services are stopping. Upstream's `signal`, an `AbortSignal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)
