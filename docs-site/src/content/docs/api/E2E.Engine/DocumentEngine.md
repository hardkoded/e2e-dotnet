---
title: "DocumentEngine"
description: "In-memory page engine for samples and tests that do not need a browser: a handle factory built by DefineEngine(EngineSpec), its hooks delegating to the sessi..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DocumentEngine"
  hidden: true
---

<a id="E2E_Engine_DocumentEngine"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class DocumentEngine
```


In-memory page engine for samples and tests that do not need a browser: a handle factory
built by [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_), its hooks delegating to the session one
attempt at a time holds over a [DocumentWorld](/api/E2E.Engine/DocumentWorld/). Each open builds a fresh page from
the route mapped on the world. Actions mutate that page until the next open.
`app.back` rebuilds the previous route, `app.restart` drops the history and
`context.storage.clear` blanks the document, which the next open builds again. The document engine
has no browser, so the `Browser` fixture is unsupported. .NET-only holder name:
C# has no free functions, and a method cannot take the name of its namespace.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/DocumentEngine.cs)

## Fields

<a id="E2E_Engine_DocumentEngine_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "1.0.0"
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_DocumentEngine_Name"></a>

### Name


```csharp
public const string Name = "document"
```


The engine's name and platform label. Upstream's `name` and `platform`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Engine_DocumentEngine_Create_"></a>
<a id="E2E_Engine_DocumentEngine_Create_E2E_Engine_DocumentWorld_"></a>

### Create(DocumentWorld)


```csharp
public static EngineHandle Create(DocumentWorld world)
```


Creates one document engine over `world`. The handle serves one attempt at a time: `StartAttempt`
opens the attempt's session over the world, and its hooks answer from that session until `EndAttempt` ends it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `world` | [DocumentWorld](/api/E2E.Engine/DocumentWorld/) |  |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)
