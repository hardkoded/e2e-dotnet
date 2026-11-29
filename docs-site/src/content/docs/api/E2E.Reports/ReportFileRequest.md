---
title: "ReportFileRequest"
description: "One file a reporter's ReportFilesAsync asks the runner to write (upstream's ReportFile, types.ts; renamed since E2E.ReportFile is the port's report.json writ..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReportFileRequest"
  hidden: true
---

<a id="E2E_Reports_ReportFileRequest"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record ReportFileRequest : IEquatable<ReportFileRequest>
```


One file a reporter's `ReportFilesAsync` asks the runner to write (upstream's `ReportFile`, `types.ts`; renamed since
`E2E.ReportFile` is the port's `report.json` writer). The runner writes it atomically, creating its directory, and its row prints under
the summary when it has a [Label](#E2E_Reports_ReportFileRequest_Label).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReportFileRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Reporter.cs)

## Constructors

<a id="E2E_Reports_ReportFileRequest__ctor_"></a>
<a id="E2E_Reports_ReportFileRequest__ctor_System_String_System_String_System_String_System_String_"></a>

### ReportFileRequest(string, string, string?, string?)


```csharp
public ReportFileRequest(string Path, string Content, string? Label = null, string? Note = null)
```


One file a reporter's `ReportFilesAsync` asks the runner to write (upstream's `ReportFile`, `types.ts`; renamed since
`E2E.ReportFile` is the port's `report.json` writer). The runner writes it atomically, creating its directory, and its row prints under
the summary when it has a [Label](#E2E_Reports_ReportFileRequest_Label).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Where it goes: absolute, or relative to the project root. Never `report.json` itself. |
| `Content` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the file holds. |
| `Label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The summary row's label; its text is the path from the project root. No row without one. |
| `Note` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Printed after the path in the summary row, such as `(one file, 2.1 MB)`. |

## Properties

<a id="E2E_Reports_ReportFileRequest_Content_"></a>
<a id="E2E_Reports_ReportFileRequest_Content"></a>

### Content


```csharp
public string Content { get; init; }
```


What the file holds.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportFileRequest_Label_"></a>
<a id="E2E_Reports_ReportFileRequest_Label"></a>

### Label


```csharp
public string? Label { get; init; }
```


The summary row's label; its text is the path from the project root. No row without one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportFileRequest_Note_"></a>
<a id="E2E_Reports_ReportFileRequest_Note"></a>

### Note


```csharp
public string? Note { get; init; }
```


Printed after the path in the summary row, such as `(one file, 2.1 MB)`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_ReportFileRequest_Path_"></a>
<a id="E2E_Reports_ReportFileRequest_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


Where it goes: absolute, or relative to the project root. Never `report.json` itself.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
