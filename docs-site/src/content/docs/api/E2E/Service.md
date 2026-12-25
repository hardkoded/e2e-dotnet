---
title: "Service"
description: "A dependency of the app under test (like an email API, an OAuth provider, or a database) started before the tests and stopped at the end of the run (upstream..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Service"
  hidden: true
---

<a id="E2E_Service"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Service
```


A dependency of the app under test (like an email API, an OAuth provider, or a database) started before the tests and stopped at the
end of the run (upstream's `Service`, `types/services.ts`). One instance is shared across the run. Build one with
`DefineService<T>`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Service.cs)

## Properties

<a id="E2E_Service_AutoStart_"></a>
<a id="E2E_Service_AutoStart"></a>

### AutoStart


```csharp
public bool? AutoStart { get; }
```


Whether the service starts on its own (upstream's `autoStart`): `null` means it does (default `true`). When `false`, the service starts only for the targets that list its name in `needs`, and its value is only visible to those targets.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Service_Needs_"></a>
<a id="E2E_Service_Needs"></a>

### Needs


```csharp
public IReadOnlyDictionary<string, Service> Needs { get; }
```


The services this service uses (upstream's `needs`), keyed by the names they have in the config's `services`. Each value is the
same object the config has under that name. They start before this service, even with `autoStart: false`, and stop after it;
[Start](#E2E_Service_Start) gets their values in [Services](/api/E2E/ServiceStartContext/#E2E_ServiceStartContext_Services).

**Value:** [IReadOnlyDictionary&lt;string, Service&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Service_ShutdownTimeout_"></a>
<a id="E2E_Service_ShutdownTimeout"></a>

### ShutdownTimeout


```csharp
public TimeSpan? ShutdownTimeout { get; }
```


How long the code after `yield` gets to finish (default 10 seconds). When the timeout passes, the signal is cancelled and the
runner stops waiting.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Service_Start_"></a>
<a id="E2E_Service_Start"></a>

### Start


```csharp
public Func<ServiceStartContext, IAsyncEnumerable<object>> Start { get; }
```


Starts the dependency and stops it when it is no longer needed: an async iterator that yields the service value once. The config and the
tests receive it. Upstream's `start`, an async generator.

**Value:** [Func&lt;ServiceStartContext, IAsyncEnumerable&lt;object&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Service_StartsOnItsOwn_"></a>
<a id="E2E_Service_StartsOnItsOwn"></a>

### StartsOnItsOwn


```csharp
public bool StartsOnItsOwn { get; }
```


Whether the service starts on its own ([AutoStart](#E2E_Service_AutoStart) is not `false`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Service_StartupTimeout_"></a>
<a id="E2E_Service_StartupTimeout"></a>

### StartupTimeout


```csharp
public TimeSpan? StartupTimeout { get; }
```


How long [Start](#E2E_Service_Start) gets to yield after the services in [Needs](#E2E_Service_Needs) are ready (default 60 seconds). If it times
out, the signal is cancelled and startup fails with `SERVICE_START_FAILED`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
