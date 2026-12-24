---
title: "PrepareOptions"
description: "Settings shared by every client of a runtime: what Prepare is given once. Upstream's PrepareOptions (core/launch.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "PrepareOptions"
  hidden: true
---

<a id="E2E_PrepareOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public record PrepareOptions : IEquatable<PrepareOptions>
```


Settings shared by every client of a runtime: what `Prepare` is given once. Upstream's
`PrepareOptions` (`core/launch.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;PrepareOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [LaunchOptions](/api/E2E/LaunchOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/Launch.cs)

## Properties

<a id="E2E_PrepareOptions_Agents_"></a>
<a id="E2E_PrepareOptions_Agents"></a>

### Agents


```csharp
public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }
```


The agents [Agent](/api/E2E/Context/#E2E_Context_Agent) runs, by name: `default` is the one an agent call without [Agent](/api/E2E/ActOptions/#E2E_ActOptions_Agent) uses. The model
loads on the first agent call, not before. Upstream's `agents`.

**Value:** [IReadOnlyDictionary&lt;string, AgentOptions&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_PrepareOptions_App_"></a>
<a id="E2E_PrepareOptions_App"></a>

### App


```csharp
public LaunchApp? App { get; init; }
```


The app: [Url](/api/E2E/LaunchApp/#E2E_LaunchApp_Url) on a browser; [BundleId](/api/E2E/LaunchApp/#E2E_LaunchApp_BundleId) or [AppPath](/api/E2E/LaunchApp/#E2E_LaunchApp_AppPath) on a device.

**Value:** [LaunchApp](/api/E2E/LaunchApp/)

<a id="E2E_PrepareOptions_AppIdentity_"></a>
<a id="E2E_PrepareOptions_AppIdentity"></a>

### AppIdentity


```csharp
public string? AppIdentity { get; init; }
```


Names the app under test (upstream's `appIdentity`). Recordings and storage are reused only for the same app. Unset, the engine's
`AppIdentity`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_PrepareOptions_ArtifactsDir_"></a>
<a id="E2E_PrepareOptions_ArtifactsDir"></a>

### ArtifactsDir


```csharp
public string? ArtifactsDir { get; init; }
```


Where screenshots, downloads, and recordings are written, from [Cwd](#E2E_PrepareOptions_Cwd). Default: a fresh directory under the system temp directory,
deleted when the last context of a direct launch is disposed of, or when the [PreparedEngine](/api/E2E/PreparedEngine/) is.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_PrepareOptions_Cache_"></a>
<a id="E2E_PrepareOptions_Cache"></a>

### Cache


```csharp
public CacheConfig? Cache { get; init; }
```


The replay cache of `Agent.ActAsync`; default off. Upstream's `cache`, which also takes a bare mode
([ReadWrite](/api/E2E/CacheMode/#E2E_CacheMode_ReadWrite) converts): an unset [Mode](/api/E2E/CacheConfig/#E2E_CacheConfig_Mode) is read-write, or read-only in CI.

**Value:** [CacheConfig](/api/E2E/CacheConfig/)

<a id="E2E_PrepareOptions_Cwd_"></a>
<a id="E2E_PrepareOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The directory upload paths and relative files resolve against, [ArtifactsDir](#E2E_PrepareOptions_ArtifactsDir) included; default the current directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_PrepareOptions_Env_"></a>
<a id="E2E_PrepareOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?>? Env { get; init; }
```


The environment the config and its secrets resolve against; default the process environment. An engine reads the process environment itself.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_PrepareOptions_Environment_"></a>
<a id="E2E_PrepareOptions_Environment"></a>

### Environment


```csharp
public string? Environment { get; init; }
```


What the runtime is: `test`, `staging`, or `production` (upstream's `environment`). Defaults to `test`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_PrepareOptions_Headed_"></a>
<a id="E2E_PrepareOptions_Headed"></a>

### Headed


```csharp
public bool Headed { get; init; }
```


Shows the browser window; default false. Devices ignore it. Upstream's `headed`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_PrepareOptions_OnEvent_"></a>
<a id="E2E_PrepareOptions_OnEvent"></a>

### OnEvent


```csharp
public Action<SessionEvent>? OnEvent { get; init; }
```


What happened outside operations, on any context:



- [SessionEvent.Notice](/api/E2E/SessionEvent.Notice/): progress such as provisioning, downloads, device leases.
- [SessionEvent.Console](/api/E2E/SessionEvent.Console/), [SessionEvent.PageError](/api/E2E/SessionEvent.PageError/), [SessionEvent.Network](/api/E2E/SessionEvent.Network/), [SessionEvent.System](/api/E2E/SessionEvent.System/), [SessionEvent.Navigation](/api/E2E/SessionEvent.Navigation/): what the app did on its own.
- [SessionEvent.Failure](/api/E2E/SessionEvent.Failure/): a failure on a path no call awaited, such as a throwing route handler. The error can fail a call already in progress. Otherwise, the next call into that context fails before it reaches the engine. If the error is still pending at [CloseAsync()](/api/E2E/Context/#E2E_Context_CloseAsync), closing fails.



Every event arrives with the host's secrets redacted, the `App.BasicAuth` password among them. What the listener throws is ignored. Upstream's `onEvent`, which replaces `onNotice`.

**Value:** [Action&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_PrepareOptions_SecretProviders_"></a>
<a id="E2E_PrepareOptions_SecretProviders"></a>

### SecretProviders


```csharp
public IReadOnlyDictionary<string, SecretProvider>? SecretProviders { get; init; }
```


Secrets whose value a function computes, asked on every fill, by name. .NET-only: upstream's `secrets` entry is a string or a
function, and a C# dictionary holds one type, so the functions sit beside [Secrets](#E2E_PrepareOptions_Secrets) as `Runner`'s
`SecretProviders` do. A value given in [Secrets](#E2E_PrepareOptions_Secrets) under the same name is refused.

**Value:** [IReadOnlyDictionary&lt;string, SecretProvider&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_PrepareOptions_Secrets_"></a>
<a id="E2E_PrepareOptions_Secrets"></a>

### Secrets


```csharp
public IReadOnlyDictionary<string, string?>? Secrets { get; init; }
```


Secret values by name, at least 6 characters each. An agent receives one by name only. The values
are redacted from what `Screen.Tree()` and the agent read, and from the errors a context throws.
A null value takes its value from the `E2E_SECRET_<NAME>` variable of the same name
([Env](#E2E_PrepareOptions_Env)): the name uppercased with every character outside A-Z and 0-9, `-` included, replaced by `_`, so `stripe-key` reads `E2E_SECRET_STRIPE_KEY`. Read one with [Secrets](/api/E2E/Context/#E2E_Context_Secrets). A value computed at fill time goes in [SecretProviders](#E2E_PrepareOptions_SecretProviders).

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_PrepareOptions_Timeout_"></a>
<a id="E2E_PrepareOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Default timeout of one operation: an action, a wait, a read, and `App.OpenAsync` or `App.RestartAsync`. Without it an action, a wait,
or a read gets 30 seconds, an app open or restart 120 seconds, and the engine's start 60 seconds. An agent
step has its own, `ActAsync`'s timeout. There is no session deadline.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
