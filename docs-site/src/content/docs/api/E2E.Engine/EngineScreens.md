---
title: "EngineScreens"
description: "Upstream's EngineScreens. Requires Observe: the screens of a handle, each addressable. An engine that declares it honors ScreenId on every call that reads or..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineScreens"
  hidden: true
---

<a id="E2E_Engine_EngineScreens"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineScreens : IEquatable<EngineScreens>
```


Upstream's `EngineScreens`. Requires [Observe](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Observe): the screens of a handle, each addressable. An engine that
declares it honors [ScreenId](/api/E2E.Engine/EngineCall/#E2E_Engine_EngineCall_ScreenId) on every call that reads or acts on a screen.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineScreens&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineScreens_Close_"></a>
<a id="E2E_Engine_EngineScreens_Close"></a>

### Close


```csharp
public Func<EngineScreenTarget, EngineCall, Task>? Close { get; init; }
```


Closes a screen; the engine focuses another when it was focused. Required.

**Value:** [Func&lt;EngineScreenTarget, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineScreens_Focus_"></a>
<a id="E2E_Engine_EngineScreens_Focus"></a>

### Focus


```csharp
public Func<EngineScreenTarget, EngineCall, Task>? Focus { get; init; }
```


Makes a screen the focused one and brings it to the front. Required. Upstream's `focus`.

**Value:** [Func&lt;EngineScreenTarget, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineScreens_List_"></a>
<a id="E2E_Engine_EngineScreens_List"></a>

### List


```csharp
public Func<EngineCall, Task<IReadOnlyList<EngineScreen>>>? List { get; init; }
```


The open screens, in the order they opened. Required.

**Value:** [Func&lt;EngineCall, Task&lt;IReadOnlyList&lt;EngineScreen&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreens_Open_"></a>
<a id="E2E_Engine_EngineScreens_Open"></a>

### Open


```csharp
public Func<EngineCall, Task<EngineScreen>>? Open { get; init; }
```


Opens a blank screen, neither focused nor first. Absent where only the app opens screens.

**Value:** [Func&lt;EngineCall, Task&lt;EngineScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreens_Title_"></a>
<a id="E2E_Engine_EngineScreens_Title"></a>

### Title


```csharp
public Func<EngineCall, Task<string>>? Title { get; init; }
```


Read only the selected screen's title. Defaults to its title in [List](#E2E_Engine_EngineScreens_List). Upstream's `screens.title`.

**Value:** [Func&lt;EngineCall, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineScreens_Url_"></a>
<a id="E2E_Engine_EngineScreens_Url"></a>

### Url


```csharp
public Func<EngineCall, Task<string>>? Url { get; init; }
```


Current URL of the selected screen. Supplying it adds `expect(screen).toHaveURL` and `screen.url()`. Upstream's `screens.url`.

**Value:** [Func&lt;EngineCall, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
