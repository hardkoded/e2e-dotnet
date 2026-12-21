---
title: "FormDataEntry"
description: "One entry of the form FormDataAsync(CancellationToken) returns: a text Value, or a File."
editUrl: false
prev: false
next: false
sidebar:
  label: "FormDataEntry"
  hidden: true
---

<a id="E2E_FormDataEntry"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class FormDataEntry
```


One entry of the form [FormDataAsync(CancellationToken)](/api/E2E/Response/#E2E_Response_FormDataAsync_System_Threading_CancellationToken_) returns: a text [Value](#E2E_FormDataEntry_Value), or a [File](#E2E_FormDataEntry_File).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Response.cs)

## Properties

<a id="E2E_FormDataEntry_File_"></a>
<a id="E2E_FormDataEntry_File"></a>

### File


```csharp
public Blob? File { get; }
```


The file, `null` when the entry is text. Its [Type](/api/E2E.Engine/Blob/#E2E_Engine_Blob_Type) is the part's lower-cased `content-type`.

**Value:** [Blob](/api/E2E.Engine/Blob/)

<a id="E2E_FormDataEntry_FileName_"></a>
<a id="E2E_FormDataEntry_FileName"></a>

### FileName


```csharp
public string? FileName { get; }
```


The `filename` of the part (upstream's `File.name`); `null` when the entry is text.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_FormDataEntry_Key_"></a>
<a id="E2E_FormDataEntry_Key"></a>

### Key


```csharp
public string Key { get; }
```


The field name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_FormDataEntry_Value_"></a>
<a id="E2E_FormDataEntry_Value"></a>

### Value


```csharp
public string? Value { get; }
```


The text value; `null` when the entry is a file.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
