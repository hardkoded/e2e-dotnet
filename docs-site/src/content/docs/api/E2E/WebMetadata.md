---
title: "WebMetadata"
description: "What Metadata names about the browser a web context runs on. Upstream's WebMetadata (web/browser.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebMetadata"
  hidden: true
---

<a id="E2E_WebMetadata"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record WebMetadata : IEquatable<WebMetadata>
```


What [Metadata](/api/E2E/WebContext/#E2E_WebContext_Metadata) names about the browser a web context runs on. Upstream's `WebMetadata` (`web/browser.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WebMetadata&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/WebContext.cs)

## Constructors

<a id="E2E_WebMetadata__ctor_"></a>
<a id="E2E_WebMetadata__ctor_E2E_Engine_BrowserName_System_String_"></a>

### WebMetadata(BrowserName, string)


```csharp
public WebMetadata(BrowserName Browser, string Version)
```


What [Metadata](/api/E2E/WebContext/#E2E_WebContext_Metadata) names about the browser a web context runs on. Upstream's `WebMetadata` (`web/browser.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Browser` | [BrowserName](/api/E2E.Engine/BrowserName/) | The browser the attempt drives, as [Name](/api/E2E/Browser/#E2E_Browser_Name) reports it. |
| `Version` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The version the running browser reports, as [Version](/api/E2E/Browser/#E2E_Browser_Version) reports it. |

## Properties

<a id="E2E_WebMetadata_Browser_"></a>
<a id="E2E_WebMetadata_Browser"></a>

### Browser


```csharp
public BrowserName Browser { get; init; }
```


The browser the attempt drives, as [Name](/api/E2E/Browser/#E2E_Browser_Name) reports it.

**Value:** [BrowserName](/api/E2E.Engine/BrowserName/)

<a id="E2E_WebMetadata_Version_"></a>
<a id="E2E_WebMetadata_Version"></a>

### Version


```csharp
public string Version { get; init; }
```


The version the running browser reports, as [Version](/api/E2E/Browser/#E2E_Browser_Version) reports it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
