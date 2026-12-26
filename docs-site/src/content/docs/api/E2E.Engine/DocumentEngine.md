---
title: "DocumentEngine"
description: "In-memory page engine for samples and tests that do not need a browser: an Engine<T> whose worker opens a handle over a DocumentWorld for each attempt. Each..."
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


In-memory page engine for samples and tests that do not need a browser: an `Engine<T>` whose
worker opens a handle over a [DocumentWorld](/api/E2E.Engine/DocumentWorld/) for each attempt. Each open builds a fresh page from the
route mapped on the world. Actions mutate that page until the next open. `app.back` rebuilds the previous
route, `app.restart` drops the history and `context.storage.clear` blanks the document, which the next
open builds again. The document engine has no browser, so the `Browser` fixture is unsupported.
.NET-only: upstream has no document engine, so it follows the engine contract v2. .NET-only holder name: C# has no
free functions, and a method cannot take the name of its namespace.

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
public static Engine<object> Create(DocumentWorld world)
```


Creates one document engine over `world`. Each handle its worker opens drives a session of its
own over the world, so attempts and contexts beside each other share nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `world` | [DocumentWorld](/api/E2E.Engine/DocumentWorld/) |  |

**Returns:** `Engine<object>`
