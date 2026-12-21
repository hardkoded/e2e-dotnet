---
title: "LogLocation"
description: "Where in the app's code a console entry came from (upstream's LogLocation, types.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "LogLocation"
  hidden: true
---

<a id="E2E_LogLocation"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record LogLocation : IEquatable<LogLocation>
```


Where in the app's code a console entry came from (upstream's `LogLocation`, `types.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LogLocation&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/LogStream.cs)

## Constructors

<a id="E2E_LogLocation__ctor_"></a>
<a id="E2E_LogLocation__ctor_System_String_System_Nullable_System_Int32__System_Nullable_System_Int32__"></a>

### LogLocation(string, int?, int?)


```csharp
public LogLocation(string Url, int? Line = null, int? Column = null)
```


Where in the app's code a console entry came from (upstream's `LogLocation`, `types.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | A URL, a file path, or a runtime name (`https://...`, `file:///...`, `node:...`). |
| `Line` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | 1-based line number, when the engine knows it. |
| `Column` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | 1-based column number, when the engine knows it. |

## Properties

<a id="E2E_LogLocation_Column_"></a>
<a id="E2E_LogLocation_Column"></a>

### Column


```csharp
public int? Column { get; init; }
```


1-based column number, when the engine knows it.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_LogLocation_Line_"></a>
<a id="E2E_LogLocation_Line"></a>

### Line


```csharp
public int? Line { get; init; }
```


1-based line number, when the engine knows it.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_LogLocation_Url_"></a>
<a id="E2E_LogLocation_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


A URL, a file path, or a runtime name (`https://...`, `file:///...`, `node:...`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
