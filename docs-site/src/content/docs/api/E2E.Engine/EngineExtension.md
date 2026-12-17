---
title: "EngineExtension"
description: "What Extend returns (upstream's EngineExtension, engine/index.ts): the platform-specific test APIs and agent tools an engine builds over its handle. .NET-onl..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineExtension"
  hidden: true
---

<a id="E2E_Engine_EngineExtension"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineExtension : IEquatable<EngineExtension>
```


What [Extend](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Extend) returns (upstream's `EngineExtension`, `engine/index.ts`): the platform-specific test
APIs and agent tools an engine builds over its handle. .NET-only shape: the members TypeScript copies flat onto `context` and the
facts `context.metadata` reads are objects the harness reads as `context.Members<T>()` and `context.Metadata<T>()`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineExtension&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Properties

<a id="E2E_Engine_EngineExtension_AgentTools_"></a>
<a id="E2E_Engine_EngineExtension_AgentTools"></a>

### AgentTools


```csharp
public IReadOnlyDictionary<string, AgentTool>? AgentTools { get; init; }
```


Platform-specific tools offered to the agent beside the built-in grammar, by the name the model calls each one. A name a configured agent
tool holds too is `INVALID_CONFIG`.

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineExtension_Aliases_"></a>
<a id="E2E_Engine_EngineExtension_Aliases"></a>

### Aliases


```csharp
public IReadOnlyDictionary<string, object>? Aliases { get; init; }
```


The deprecated top-level fixtures the engine keeps for tests written before its members moved onto `context`: `browser`,
`device`, `electron`, or `desktop` (`DeprecatedContextAliases`). A new engine declares none.

**Value:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Engine_EngineExtension_App_"></a>
<a id="E2E_Engine_EngineExtension_App"></a>

### App


```csharp
public object? App { get; init; }
```


What the engine adds to the test's `app` (upstream's `app`, copied onto `app` by `createApp(..., extension()?.app)`). .NET-only
shape: `app.Members<T>()` reads it, as [Context](#E2E_Engine_EngineExtension_Context) is read by `context.Members<T>()`.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineExtension_Context_"></a>
<a id="E2E_Engine_EngineExtension_Context"></a>

### Context


```csharp
public object? Context { get; init; }
```


What the engine adds to the test's `context`, read as `context.Members<T>()`. Upstream copies these members onto the context and
refuses one named like a core one (`INVALID_CONFIG`, also on a launched context, which it then opens nothing for); a C# object takes no
members at run time, so a member named like a core one sits on this object of its own and shadows nothing, and no check refuses it (#3683).
An expectation surface attached with `Expectable<T>` comes along, so `expect(context)` reaches it.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineExtension_Keyboard_"></a>
<a id="E2E_Engine_EngineExtension_Keyboard"></a>

### Keyboard


```csharp
public Func<Keyboard, EngineScreen, EngineStepFactory, Keyboard>? Keyboard { get; init; }
```


Builds each screen's `screen.Keyboard` from core's (upstream's `keyboard`, applied by `engineScreenExtender`): the function
receives the core [Keyboard](/api/E2E/Keyboard/), the screen it belongs to, and that screen's [EngineStepFactory](/api/E2E.Engine/EngineStepFactory/), and returns the
keyboard the screen exposes. Subclass [Keyboard](/api/E2E/Keyboard/) over the core one to change or add a key. Requires
[Screens](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Screens) where the engine addresses screens.

**Value:** [Func&lt;Keyboard, EngineScreen, EngineStepFactory, Keyboard&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Engine_EngineExtension_Metadata_"></a>
<a id="E2E_Engine_EngineExtension_Metadata"></a>

### Metadata


```csharp
public object? Metadata { get; init; }
```


What `context.metadata` reads: facts about what the context runs on, such as a browser and its version. Properties are read on each
access, so a fact the engine learns late is current.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Engine_EngineExtension_Screen_"></a>
<a id="E2E_Engine_EngineExtension_Screen"></a>

### Screen


```csharp
public Func<Screen, EngineScreen, EngineStepFactory, object>? Screen { get; init; }
```


Members of each screen of the handle, built once per screen. The [EngineStepFactory](/api/E2E.Engine/EngineStepFactory/) there is bound to that screen's id.
Requires [Screens](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Screens). The context's own screen gets [Id](/api/E2E.Engine/EngineScreen/#E2E_Engine_EngineScreen_Id)
[FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen), with [First](/api/E2E.Engine/EngineScreen/#E2E_Engine_EngineScreen_First) set.

**Value:** [Func&lt;Screen, EngineScreen, EngineStepFactory, object&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)
