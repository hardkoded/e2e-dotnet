---
title: "Context"
description: "One isolated client of the app: a browser context, an app process, a device. Its App, Screen, and Agent are the built-in ones, which a test's own App, Screen..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Context"
  hidden: true
---

<a id="E2E_Context"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class Context
```


One isolated client of the app: a browser context, an app process, a device. Its [App](#E2E_Context_App), [Screen](#E2E_Context_Screen), and [Agent](#E2E_Context_Agent) are the
built-in ones, which a test's own `App`, `Screen`, and `Agent` are too. Upstream's `Context` (`types.ts`), the `context` fixture
(`run/context.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [WindowContext](/api/E2E/WindowContext/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_Context_Agent_"></a>
<a id="E2E_Context_Agent"></a>

### Agent


```csharp
public Agent Agent { get; }
```


Agent steps on this context. Read on first use: acquiring an agent checks its model, which a test that never names one must not pay for.

**Value:** [Agent](/api/E2E/Agent/)

<a id="E2E_Context_App_"></a>
<a id="E2E_Context_App"></a>

### App


```csharp
public App App { get; }
```


App lifecycle of this context.

**Value:** [App](/api/E2E/App/)

<a id="E2E_Context_Name_"></a>
<a id="E2E_Context_Name"></a>

### Name


```csharp
public string Name { get; }
```


`default` for the test's own context.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Context_Screen_"></a>
<a id="E2E_Context_Screen"></a>

### Screen


```csharp
public Screen Screen { get; }
```


The first screen of this context, for the whole test.

**Value:** [Screen](/api/E2E/Screen/)

<a id="E2E_Context_Target_"></a>
<a id="E2E_Context_Target"></a>

### Target


```csharp
public string Target { get; }
```


The name of the config target the context runs on.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
