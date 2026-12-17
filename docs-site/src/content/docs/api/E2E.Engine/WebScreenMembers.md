---
title: "WebScreenMembers"
description: "What each screen of a web target adds to PageMembers: the engine's own queries on it, Locator and FrameLocator(string). Read as screen.Members<WebScreenMembe..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebScreenMembers"
  hidden: true
---

<a id="E2E_Engine_WebScreenMembers"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebScreenMembers : PageMembers
```


What each `screen` of a web target adds to [PageMembers](/api/E2E.Engine/PageMembers/): the engine's own queries on it, `Locator` and
[FrameLocator(string)](#E2E_Engine_WebScreenMembers_FrameLocator_System_String_). Read as `screen.Members<WebScreenMembers>()`. Upstream's `WebScreenMembers` (`fixtures.ts`), whose
`screenMembers` (`page-members.ts`) builds them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PageMembers](/api/E2E.Engine/PageMembers/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PageMembers.cs)

## Properties

<a id="E2E_Engine_WebScreenMembers_WebMcp_"></a>
<a id="E2E_Engine_WebScreenMembers_WebMcp"></a>

### WebMcp


```csharp
public WebMcp WebMcp { get; }
```


The tools this tab's page registers through WebMCP, listed and called from test code, even when the tab is in the background. Needs a browser with WebMCP: [WebMcp](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_WebMcp). Upstream's `webMcp`.

**Value:** [WebMcp](/api/E2E.Engine/WebMcp/)

## Methods

<a id="E2E_Engine_WebScreenMembers_FrameLocator_"></a>
<a id="E2E_Engine_WebScreenMembers_FrameLocator_System_String_"></a>

### FrameLocator(string)


```csharp
public FrameScreen FrameLocator(string selector)
```


A screen query scope inside the iframe `selector` names, on this screen's tab. Upstream's `frameLocator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [FrameScreen](/api/E2E/FrameScreen/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty. |

<a id="E2E_Engine_WebScreenMembers_Locator_"></a>
<a id="E2E_Engine_WebScreenMembers_Locator_System_String_E2E_BrowserLocatorOptions_"></a>

### Locator(string, BrowserLocatorOptions?)


```csharp
public Locator Locator(string selector, BrowserLocatorOptions? options = null)
```


A locator for a CSS or XPath selector in this screen's tab, for a control no role, label, text, or test id names. With
[Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) the selector runs from each element that locator matches. Upstream's `locator(selector, { within })`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [BrowserLocatorOptions](/api/E2E/BrowserLocatorOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty, or [Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) belongs to another screen. |
