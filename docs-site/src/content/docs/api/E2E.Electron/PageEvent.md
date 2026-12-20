---
title: "PageEvent"
description: "The events of a PageTarget. Upstream's PageEvent."
editUrl: false
prev: false
next: false
sidebar:
  label: "PageEvent"
  hidden: true
---

<a id="E2E_Electron_PageEvent"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public enum PageEvent
```


The events of a [PageTarget](/api/E2E.Electron/PageTarget/). Upstream's `PageEvent`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Page.cs)

## Fields

<a id="E2E_Electron_PageEvent_Close"></a>

### Close


```csharp
Close = 0
```


The page closed.

**Value:** [PageEvent](./)

<a id="E2E_Electron_PageEvent_Crash"></a>

### Crash


```csharp
Crash = 1
```


The page's renderer crashed.

**Value:** [PageEvent](./)

<a id="E2E_Electron_PageEvent_Document"></a>

### Document


```csharp
Document = 3
```


The page has another document.

**Value:** [PageEvent](./)

<a id="E2E_Electron_PageEvent_Load"></a>

### Load


```csharp
Load = 2
```


The current document fired its load event.

**Value:** [PageEvent](./)

<a id="E2E_Electron_PageEvent_Navigate"></a>

### Navigate


```csharp
Navigate = 4
```


The page's main frame went to another document. Upstream's `navigate`.

**Value:** [PageEvent](./)
