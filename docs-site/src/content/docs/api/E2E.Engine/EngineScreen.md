---
title: "EngineScreen"
description: "One open screen of a session: a tab, or a window. Upstream's EngineScreen (engine/index.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineScreen"
  hidden: true
---

<a id="E2E_Engine_EngineScreen"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineScreen : IEquatable<EngineScreen>
```


One open screen of a session: a tab, or a window. Upstream's `EngineScreen` (`engine/index.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineScreen&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/SpiContract.cs)

## Constructors

<a id="E2E_Engine_EngineScreen__ctor_"></a>
<a id="E2E_Engine_EngineScreen__ctor_System_String_System_String_System_Boolean_System_Boolean_"></a>

### EngineScreen(string, string, bool, bool)


```csharp
public EngineScreen(string Id, string Title, bool Active, bool First)
```


One open screen of a session: a tab, or a window. Upstream's `EngineScreen` (`engine/index.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Id` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the screen in [Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen) for as long as it is open; never reused within an attempt, and never [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) (`first`), which is not an id: the harness refuses a screen listed under it. |
| `Title` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Its title as a user reads it: a document's title, a window's title bar. Empty when it has none. |
| `Active` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether a call that names no screen goes to it. |
| `First` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names it. |

## Properties

<a id="E2E_Engine_EngineScreen_Active_"></a>
<a id="E2E_Engine_EngineScreen_Active"></a>

### Active


```csharp
public bool Active { get; init; }
```


Whether a call that names no screen goes to it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineScreen_First_"></a>
<a id="E2E_Engine_EngineScreen_First"></a>

### First


```csharp
public bool First { get; init; }
```


Whether [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineScreen_Id_"></a>
<a id="E2E_Engine_EngineScreen_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


Names the screen in [Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen) for as long as it is open; never reused within an attempt, and never
[FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) (`first`), which is not an id: the harness refuses a screen listed under it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineScreen_Location_"></a>
<a id="E2E_Engine_EngineScreen_Location"></a>

### Location


```csharp
public string? Location { get; init; }
```


Where it is, as [Location](/api/E2E.Engine/EngineSnapshot/#E2E_Engine_EngineSnapshot_Location) would say.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineScreen_Title_"></a>
<a id="E2E_Engine_EngineScreen_Title"></a>

### Title


```csharp
public string Title { get; init; }
```


Its title as a user reads it: a document's title, a window's title bar. Empty when it has none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
