---
title: "FilePayload"
description: "An uploaded file as setFiles takes it."
editUrl: false
prev: false
next: false
sidebar:
  label: "FilePayload"
  hidden: true
---

<a id="E2E_Electron_InPage_FilePayload"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record FilePayload : IEquatable<FilePayload>
```


An uploaded file as `setFiles` takes it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;FilePayload&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Properties

<a id="E2E_Electron_InPage_FilePayload_Base64_"></a>
<a id="E2E_Electron_InPage_FilePayload_Base64"></a>

### Base64


```csharp
[JsonPropertyName("base64")]
public required string Base64 { get; init; }
```


The file's bytes, in base 64.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_FilePayload_MimeType_"></a>
<a id="E2E_Electron_InPage_FilePayload_MimeType"></a>

### MimeType


```csharp
[JsonPropertyName("mimeType")]
public required string MimeType { get; init; }
```


The file's MIME type.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_InPage_FilePayload_Name_"></a>
<a id="E2E_Electron_InPage_FilePayload_Name"></a>

### Name


```csharp
[JsonPropertyName("name")]
public required string Name { get; init; }
```


The file's name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
