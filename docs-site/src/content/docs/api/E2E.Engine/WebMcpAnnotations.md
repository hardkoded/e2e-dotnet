---
title: "WebMcpAnnotations"
description: "Hints a page gives about one of its WebMCP tools."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebMcpAnnotations"
  hidden: true
---

<a id="E2E_Engine_WebMcpAnnotations"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record WebMcpAnnotations : IEquatable<WebMcpAnnotations>
```


Hints a page gives about one of its WebMCP tools.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WebMcpAnnotations&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebMcp.cs)

## Properties

<a id="E2E_Engine_WebMcpAnnotations_Consequential_"></a>
<a id="E2E_Engine_WebMcpAnnotations_Consequential"></a>

### Consequential


```csharp
public bool? Consequential { get; init; }
```


The tool takes a consequential action, such as placing an order.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebMcpAnnotations_ReadOnly_"></a>
<a id="E2E_Engine_WebMcpAnnotations_ReadOnly"></a>

### ReadOnly


```csharp
public bool? ReadOnly { get; init; }
```


The tool changes no state.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_WebMcpAnnotations_UntrustedContent_"></a>
<a id="E2E_Engine_WebMcpAnnotations_UntrustedContent"></a>

### UntrustedContent


```csharp
public bool? UntrustedContent { get; init; }
```


The tool's output may carry third-party content.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
