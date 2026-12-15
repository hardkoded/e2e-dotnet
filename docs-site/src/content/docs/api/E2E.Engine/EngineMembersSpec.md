---
title: "EngineMembersSpec"
description: "What an engine adds to the core context and to each screen, instead of a fixture of its own: url and goto on a browser's screens. Upstream's Engine.members."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineMembersSpec"
  hidden: true
---

<a id="E2E_Engine_EngineMembersSpec"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineMembersSpec : IEquatable<EngineMembersSpec>
```


What an engine adds to the core `context` and to each `screen`, instead of a fixture of its own: `url` and `goto` on a
browser's screens. Upstream's `Engine.members`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineMembersSpec&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Manifest.cs)

## Properties

<a id="E2E_Engine_EngineMembersSpec_Context_"></a>
<a id="E2E_Engine_EngineMembersSpec_Context"></a>

### Context


```csharp
public Delegate? Context { get; init; }
```


Declares what the engine adds to the core `context`.

**Value:** [Delegate](https://learn.microsoft.com/dotnet/api/system.delegate)

<a id="E2E_Engine_EngineMembersSpec_ContextFactory_"></a>
<a id="E2E_Engine_EngineMembersSpec_ContextFactory"></a>

### ContextFactory


```csharp
public Func<ContextInit, Context>? ContextFactory { get; init; }
```


Builds the `context` a test reads, over what the harness made for it, for an engine whose context has a type of its own (a mobile
engine's `MobileContext`). .NET-only: the core cannot construct a type of the engine's assembly, and upstream's `extend` adds the
members to the core context instead. The context it returns reads the engine's members through `Members&lt;T&gt;`.

**Value:** [Func&lt;ContextInit, Context&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineMembersSpec_Screen_"></a>
<a id="E2E_Engine_EngineMembersSpec_Screen"></a>

### Screen


```csharp
public Delegate? Screen { get; init; }
```


Declares what the engine adds to each `screen`; runs once per screen. Requires [Screens](/api/E2E.Engine/EngineSpec/#E2E_Engine_EngineSpec_Screens).

**Value:** [Delegate](https://learn.microsoft.com/dotnet/api/system.delegate)
