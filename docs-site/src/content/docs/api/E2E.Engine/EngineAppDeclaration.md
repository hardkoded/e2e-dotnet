---
title: "EngineAppDeclaration"
description: "The app a target declares, as its engine reads it at config load (upstream's EngineAppDeclaration): the target's app, with the URL the target opens. The harn..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineAppDeclaration"
  hidden: true
---

<a id="E2E_Engine_EngineAppDeclaration"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineAppDeclaration : EngineAppInfo, IEquatable<EngineAppInfo>, IEquatable<EngineAppDeclaration>
```


The app a target declares, as its engine reads it at config load (upstream's `EngineAppDeclaration`): the target's `app`, with the
URL the target opens. The harness has checked the shape of every field before `Validate` sees it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/)

**Implements:** [IEquatable&lt;EngineAppInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineAppDeclaration&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Properties

<a id="E2E_Engine_EngineAppDeclaration_BasicAuth_"></a>
<a id="E2E_Engine_EngineAppDeclaration_BasicAuth"></a>

### BasicAuth


```csharp
public EngineBasicAuth? BasicAuth { get; init; }
```


The target's `app.basicAuth`, as `Validate` sees it: its password is the placeholder
`<withheld>`, so an engine's config error can never echo the credential. Only whether the app sends Basic credentials
is the declaration's to tell; the resolved credentials reach `StartAsync` alone (see
[BasicAuth](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_BasicAuth)), never [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/). Upstream's `EngineAppDeclaration.basicAuth`
at `validate`.

**Value:** [EngineBasicAuth](/api/E2E.Engine/EngineBasicAuth/)

<a id="E2E_Engine_EngineAppDeclaration_LinkBase_"></a>
<a id="E2E_Engine_EngineAppDeclaration_LinkBase"></a>

### LinkBase


```csharp
public string? LinkBase { get; init; }
```


The link base `app.open(path)` joins a path to on a device target, as declared; see `app.linkBase`. Core passes it through
unchecked: the engine that opens links checks it in `Validate`, and one that opens none refuses it there.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineAppDeclaration_Service_"></a>
<a id="E2E_Engine_EngineAppDeclaration_Service"></a>

### Service


```csharp
public string? Service { get; init; }
```


The name of the service whose value holds the URL the target opens, as declared; see `app.service`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineAppDeclaration_Url_"></a>
<a id="E2E_Engine_EngineAppDeclaration_Url"></a>

### Url


```csharp
public string? Url { get; init; }
```


Base URL the target opens, as declared; see `app.url`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
