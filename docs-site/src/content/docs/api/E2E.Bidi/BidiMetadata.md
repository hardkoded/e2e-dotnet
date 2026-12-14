---
title: "BidiMetadata"
description: "What context.metadata reads on a bidi target. Upstream's BidiMetadata in packages/bidi/src/fixtures.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiMetadata"
  hidden: true
---

<a id="E2E_Bidi_BidiMetadata"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed record BidiMetadata : IEquatable<BidiMetadata>
```


What `context.metadata` reads on a bidi target. Upstream's `BidiMetadata` in `packages/bidi/src/fixtures.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;BidiMetadata&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Fixtures.cs)

## Constructors

<a id="E2E_Bidi_BidiMetadata__ctor_"></a>
<a id="E2E_Bidi_BidiMetadata__ctor_E2E_Bidi_Install_BrowserName_System_String_"></a>

### BidiMetadata(BrowserName, string)


```csharp
public BidiMetadata(BrowserName Browser, string Version)
```


What `context.metadata` reads on a bidi target. Upstream's `BidiMetadata` in `packages/bidi/src/fixtures.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Browser` | [BrowserName](/api/E2E.Bidi.Install/BrowserName/) | The browser the engine launched: the `bidi({ browser })` value. |
| `Version` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The version the running browser reports. |

## Properties

<a id="E2E_Bidi_BidiMetadata_Browser_"></a>
<a id="E2E_Bidi_BidiMetadata_Browser"></a>

### Browser


```csharp
public BrowserName Browser { get; init; }
```


The browser the engine launched: the `bidi({ browser })` value.

**Value:** [BrowserName](/api/E2E.Bidi.Install/BrowserName/)

<a id="E2E_Bidi_BidiMetadata_Version_"></a>
<a id="E2E_Bidi_BidiMetadata_Version"></a>

### Version


```csharp
public string Version { get; init; }
```


The version the running browser reports.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
