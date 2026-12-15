---
title: "EngineResults"
description: "Upstream's engine/results.ts (handleShapeProblem): what an engine returns, held to the contract at the seam, so a wrong shape fails where the engine produced..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineResults"
  hidden: true
---

<a id="E2E_Engine_EngineResults"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class EngineResults
```


Upstream's `engine/results.ts` (`handleShapeProblem`): what an engine returns, held to the contract at the seam, so a wrong shape fails
where the engine produced it, not as a missing member later. .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineResults.cs)

## Fields

<a id="E2E_Engine_EngineResults_DeprecatedContextAliases"></a>

### DeprecatedContextAliases


```csharp
public static readonly IReadOnlyList<string> DeprecatedContextAliases
```


The deprecated top-level fixtures an engine may keep, each the object tests read before its members moved onto `context`. Upstream's `DEPRECATED_CONTEXT_ALIASES`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

## Methods

<a id="E2E_Engine_EngineResults_CheckExtension_"></a>
<a id="E2E_Engine_EngineResults_CheckExtension_E2E_Engine_EngineExtension_System_String_"></a>

### CheckExtension(EngineExtension?, string)


```csharp
public static EngineExtension CheckExtension(EngineExtension? value, string engineName)
```


An `Extend` result held to its shape, so a wrong one fails where the engine built it, not as a missing member later: an alias must
be one of [DeprecatedContextAliases](#E2E_Engine_EngineResults_DeprecatedContextAliases), and an object. Upstream's `checkExtension`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [EngineExtension](/api/E2E.Engine/EngineExtension/) |  |
| `engineName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineExtension](/api/E2E.Engine/EngineExtension/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [EngineException](/api/E2E/EngineException/) | `ENGINE_FAILURE`: the result is not a valid extension. |

<a id="E2E_Engine_EngineResults_HandleShapeProblem_"></a>
<a id="E2E_Engine_EngineResults_HandleShapeProblem_E2E_Engine_EngineSessionHandle_"></a>

### HandleShapeProblem(EngineSessionHandle)


```csharp
public static string? HandleShapeProblem(EngineSessionHandle handle)
```


What is wrong with the members an opened handle declares, or null: a member that comes with another (`perform` with `actions`,
`performAt` with `pointerActions`, video's start with its stop) and a group missing a required method. Read once at open, so a
half-declared capability fails there and not at its first use. Upstream's `handleShapeProblem`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handle` | [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
