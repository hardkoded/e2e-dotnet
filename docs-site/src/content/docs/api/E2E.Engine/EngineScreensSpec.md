---
title: "EngineScreensSpec"
description: "capability: screens - requires observation. The screens of a session, each addressable on its own: an engine that declares it honors Screen on every call tha..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineScreensSpec"
  hidden: true
---

<a id="E2E_Engine_EngineScreensSpec"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineScreensSpec : IEquatable<EngineScreensSpec>
```


capability: screens - requires observation. The screens of a session, each addressable on its own: an engine that declares it honors
[Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen) on every call that reads or acts on a screen, without making that screen the active one. Every
`id` parameter takes [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) too. An id that names no open screen is `ACTION_FAILED`.
Upstream's `EngineScreens`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineScreensSpec&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Manifest.cs)

## Properties

<a id="E2E_Engine_EngineScreensSpec_Activate_"></a>
<a id="E2E_Engine_EngineScreensSpec_Activate"></a>

### Activate


```csharp
public Func<string, OperationContext, Task>? Activate { get; init; }
```


Makes a screen the active one, and brings it to the front where the platform has a front.

**Value:** [Func&lt;string, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineScreensSpec_Close_"></a>
<a id="E2E_Engine_EngineScreensSpec_Close"></a>

### Close


```csharp
public Func<string, OperationContext, Task>? Close { get; init; }
```


Closes a screen. The engine picks the next active one when it was active.

**Value:** [Func&lt;string, OperationContext, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineScreensSpec_List_"></a>
<a id="E2E_Engine_EngineScreensSpec_List"></a>

### List


```csharp
public Func<OperationContext, Task<IReadOnlyList<EngineScreen>>>? List { get; init; }
```


The open screens, in the order they opened. A session that has shown nothing yet has none.

**Value:** [Func&lt;OperationContext, Task&lt;IReadOnlyList&lt;EngineScreen&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreensSpec_Open_"></a>
<a id="E2E_Engine_EngineScreensSpec_Open"></a>

### Open


```csharp
public Func<OperationContext, Task<EngineScreen>>? Open { get; init; }
```


Opens a blank screen, which becomes neither active nor first. Null where only the app opens screens.

**Value:** [Func&lt;OperationContext, Task&lt;EngineScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreensSpec_Title_"></a>
<a id="E2E_Engine_EngineScreensSpec_Title"></a>

### Title


```csharp
public Func<OperationContext, Task<string>>? Title { get; init; }
```


Reads only the title of the screen the operation names, else the active one. Null reads the title of [List](#E2E_Engine_EngineScreensSpec_List). Upstream's `screens.title`.

**Value:** [Func&lt;OperationContext, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreensSpec_Url_"></a>
<a id="E2E_Engine_EngineScreensSpec_Url"></a>

### Url


```csharp
public Func<OperationContext, Task<string>>? Url { get; init; }
```


Reads the current URL of the screen the operation names, else the active one. Declaring it gives the screens a URL. Upstream's `screens.url`.

**Value:** [Func&lt;OperationContext, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
