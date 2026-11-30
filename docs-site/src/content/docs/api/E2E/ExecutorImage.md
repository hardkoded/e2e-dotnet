---
title: "ExecutorImage"
description: "One image of an ExecutorQuestion. Upstream's ExecutorImage."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutorImage"
  hidden: true
---

<a id="E2E_ExecutorImage"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ExecutorImage : IEquatable<ExecutorImage>
```


One image of an [ExecutorQuestion](/api/E2E/ExecutorQuestion/). Upstream's `ExecutorImage`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ExecutorImage&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Constructors

<a id="E2E_ExecutorImage__ctor_"></a>
<a id="E2E_ExecutorImage__ctor_System_Byte___System_String_System_Int32_System_Int32_"></a>

### ExecutorImage(byte[], string, int, int)


```csharp
public ExecutorImage(byte[] Data, string MediaType, int Width, int Height)
```


One image of an [ExecutorQuestion](/api/E2E/ExecutorQuestion/). Upstream's `ExecutorImage`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Data` | [byte\[\]](https://learn.microsoft.com/dotnet/api/system.byte) | The encoded image. |
| `MediaType` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The media type of &lt;code class="paramref"&gt;Data&lt;/code&gt;, such as `image/png`. |
| `Width` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | Width in CSS pixels. |
| `Height` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | Height in CSS pixels. |

## Properties

<a id="E2E_ExecutorImage_Data_"></a>
<a id="E2E_ExecutorImage_Data"></a>

### Data


```csharp
public byte[] Data { get; init; }
```


The encoded image.

**Value:** [byte\[\]](https://learn.microsoft.com/dotnet/api/system.byte)

<a id="E2E_ExecutorImage_Height_"></a>
<a id="E2E_ExecutorImage_Height"></a>

### Height


```csharp
public int Height { get; init; }
```


Height in CSS pixels.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ExecutorImage_MediaType_"></a>
<a id="E2E_ExecutorImage_MediaType"></a>

### MediaType


```csharp
public string MediaType { get; init; }
```


The media type of &lt;code class="paramref"&gt;Data&lt;/code&gt;, such as `image/png`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorImage_Width_"></a>
<a id="E2E_ExecutorImage_Width"></a>

### Width


```csharp
public int Width { get; init; }
```


Width in CSS pixels.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
