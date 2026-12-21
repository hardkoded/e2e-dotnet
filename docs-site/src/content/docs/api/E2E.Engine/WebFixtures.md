---
title: "WebFixtures"
description: "What a context on a WebEngine holds beside Screen: App with its BaseUrl always set. Read it from context.Members<WebFixtures>() after a typed Launch.LaunchAs..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebFixtures"
  hidden: true
---

<a id="E2E_Engine_WebFixtures"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebFixtures
```


What a context on a [WebEngine](/api/E2E.Engine/WebEngine/) holds beside `Screen`: [App](#E2E_Engine_WebFixtures_App) with its
[BaseUrl](/api/E2E.Engine/WebApp/#E2E_Engine_WebApp_BaseUrl) always set. Read it from `context.Members<WebFixtures>()` after a typed
`Launch.LaunchAsync<WebFixtures>`. Upstream's `WebFixtures` (`web/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebFixtures.cs)

## Properties

<a id="E2E_Engine_WebFixtures_App_"></a>
<a id="E2E_Engine_WebFixtures_App"></a>

### App


```csharp
public WebApp App { get; }
```


The app, with its base URL always set.

**Value:** [WebApp](/api/E2E.Engine/WebApp/)
