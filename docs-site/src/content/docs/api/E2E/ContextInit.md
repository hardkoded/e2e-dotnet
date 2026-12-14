---
title: "ContextInit"
description: "What the harness made for one context, handed to an engine's ContextFactory to build the context a test reads. .NET-only: upstream's engine adds members to t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ContextInit"
  hidden: true
---

<a id="E2E_ContextInit"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ContextInit
```


What the harness made for one context, handed to an engine's [ContextFactory](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_ContextFactory) to build the context a test reads. .NET-only:
upstream's engine adds members to the core context with `extend`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_ContextInit_App_"></a>
<a id="E2E_ContextInit_App"></a>

### App


```csharp
public App App { get; }
```


The context's app.

**Value:** [App](/api/E2E/App/)

<a id="E2E_ContextInit_Name_"></a>
<a id="E2E_ContextInit_Name"></a>

### Name


```csharp
public string Name { get; }
```


The context's name, `default` for the test's own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ContextInit_Screen_"></a>
<a id="E2E_ContextInit_Screen"></a>

### Screen


```csharp
public Screen Screen { get; }
```


The context's screen.

**Value:** [Screen](/api/E2E/Screen/)

<a id="E2E_ContextInit_Target_"></a>
<a id="E2E_ContextInit_Target"></a>

### Target


```csharp
public string Target { get; }
```


The name of the config target the context runs on.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
