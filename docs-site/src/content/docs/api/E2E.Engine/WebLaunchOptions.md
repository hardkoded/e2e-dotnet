---
title: "WebLaunchOptions"
description: "The per-context overrides a web launch accepts: the settings of WebEngineOptions that one client may change for itself, on LaunchOptions.Overrides or Context..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebLaunchOptions"
  hidden: true
---

<a id="E2E_Engine_WebLaunchOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record WebLaunchOptions : IEquatable<WebLaunchOptions>
```


The per-context overrides a web launch accepts: the settings of [WebEngineOptions](/api/E2E.Engine/WebEngineOptions/) that one client may change for itself, on
`LaunchOptions.Overrides` or `ContextOptions.Overrides`. Upstream's `WebLaunchOptions` (`packages/web/src/options.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WebLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebEngine.LaunchOptions.cs)

## Properties

<a id="E2E_Engine_WebLaunchOptions_DedicatedProcess_"></a>
<a id="E2E_Engine_WebLaunchOptions_DedicatedProcess"></a>

### DedicatedProcess


```csharp
public bool? DedicatedProcess { get; init; }
```


Launches a browser of this client's own, closed with it (true), or shares the worker's (false), instead
of what [DedicatedProcess](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_DedicatedProcess) says. Needs a browser the engine launches.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebLaunchOptions_Locale_"></a>
<a id="E2E_Engine_WebLaunchOptions_Locale"></a>

### Locale


```csharp
public string? Locale { get; init; }
```


This client's locale, in place of [Locale](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_Locale): a BCP 47 tag such as `de-DE`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebLaunchOptions_TimezoneId_"></a>
<a id="E2E_Engine_WebLaunchOptions_TimezoneId"></a>

### TimezoneId


```csharp
public string? TimezoneId { get; init; }
```


This client's IANA time zone, in place of [TimezoneId](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_TimezoneId), such as `Europe/Berlin`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebLaunchOptions_Viewport_"></a>
<a id="E2E_Engine_WebLaunchOptions_Viewport"></a>

### Viewport


```csharp
public WebViewport? Viewport { get; init; }
```


This client's viewport, in place of [Viewport](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_Viewport). Set to null explicitly, it emulates no
size, as `Viewport = null` does on the engine; left out, the engine's viewport stays. A side below 1 is `INVALID_ARGUMENT`.

**Value:** [WebViewport](/api/E2E.Engine/WebViewport/)
