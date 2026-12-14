---
title: "BidiEngine"
description: "The experimental WebDriver BiDi engine for e2e: a browser driven through the W3C WebDriver BiDi protocol, built with the public DefineEngine(EngineSpec), val..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiEngine"
  hidden: true
---

<a id="E2E_Bidi_BidiEngine"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public static class BidiEngine
```


The experimental WebDriver BiDi engine for e2e: a browser driven through the W3C WebDriver BiDi protocol, built with the public
[DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_), validated by the same rules and graded by the same capabilities as any other engine. Firefox
speaks BiDi itself; Chromium speaks it through the chromium-bidi mapper, which this package runs in a child process over the browser's
DevTools endpoint. Core imports nothing from here, and this package imports nothing from another engine and no automation library. It
adds browser members on `context`, a subset of the web engine's with the same names, and `Locator` and `FrameLocator` on
each screen. Port of upstream's `engine.ts` (`bidi()` and `BidiEngine`) and `engine-entry.ts`. .NET-only holder name:
C# has no free functions, and a method cannot take the name of its namespace.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/BidiEngine.cs)

## Fields

<a id="E2E_Bidi_BidiEngine_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.1.0"
```


The version of this engine, as upstream reads its package's.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_BidiEngine_Name"></a>

### Name


```csharp
public const string Name = "bidi"
```


The engine's name. Upstream's `name`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_BidiEngine_Platform"></a>

### Platform


```csharp
public const string Platform = "web"
```


The platform the engine drives. Upstream's `platform`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Bidi_BidiEngine_Create_"></a>
<a id="E2E_Bidi_BidiEngine_Create_E2E_Bidi_BidiOptions_"></a>

### Create(BidiOptions?)


```csharp
public static EngineHandle Create(BidiOptions? options = null)
```


Creates one WebDriver BiDi engine: one browser per worker, launched from a pinned build the engine downloads (or
[ExecutablePath](/api/E2E.Bidi/BidiOptions/#E2E_Bidi_BidiOptions_ExecutablePath)), and one user context per attempt, so every context starts with no cookies, storage, or tabs of
another and runs beside the others on the same browser. Experimental: its `context` members cover navigation, reads,
`EvaluateAsync`, the keyboard and mouse, cookies, the viewport, dialogs, and tabs; routes, the clock, downloads, and video are not
implemented yet. Upstream's `bidi()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [BidiOptions](/api/E2E.Bidi/BidiOptions/) | The engine's options. |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_Bidi_BidiEngine_Validate_"></a>
<a id="E2E_Bidi_BidiEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_"></a>

### Validate(EngineAppDeclaration, EngineValidateOptions)


```csharp
public static EngineValidateResult? Validate(EngineAppDeclaration app, EngineValidateOptions options)
```


A bidi target opens its app at `app.url`, over http(s): it has no installed app, sets no permissions, and reads no local file yet.
Upstream's `validate`. A key an app does not declare is the C# type's: [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) has no unknown key to
refuse.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) |  |
| `options` | [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) |  |

**Returns:** [EngineValidateResult](/api/E2E.Engine/EngineValidateResult/)
