---
title: "WebMcpTool"
description: "A tool a page registered through WebMCP, as the page describes it. Upstream's WebMcpTool (web/src/webmcp.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebMcpTool"
  hidden: true
---

<a id="E2E_Engine_WebMcpTool"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record WebMcpTool : IEquatable<WebMcpTool>
```


A tool a page registered through WebMCP, as the page describes it. Upstream's `WebMcpTool` (`web/src/webmcp.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WebMcpTool&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebMcp.cs)

## Properties

<a id="E2E_Engine_WebMcpTool_Annotations_"></a>
<a id="E2E_Engine_WebMcpTool_Annotations"></a>

### Annotations


```csharp
public WebMcpAnnotations? Annotations { get; init; }
```


Hints the page gives about the tool, when it gave any.

**Value:** [WebMcpAnnotations](/api/E2E.Engine/WebMcpAnnotations/)

<a id="E2E_Engine_WebMcpTool_Description_"></a>
<a id="E2E_Engine_WebMcpTool_Description"></a>

### Description


```csharp
public required string Description { get; init; }
```


What the page says the tool does; empty when it gave none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebMcpTool_InputSchema_"></a>
<a id="E2E_Engine_WebMcpTool_InputSchema"></a>

### InputSchema


```csharp
public JsonElement? InputSchema { get; init; }
```


JSON Schema of the tool's input, when the page gave one.

**Value:** [JsonElement?](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement)

<a id="E2E_Engine_WebMcpTool_Name_"></a>
<a id="E2E_Engine_WebMcpTool_Name"></a>

### Name


```csharp
public required string Name { get; init; }
```


The tool's name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
