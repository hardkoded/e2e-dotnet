---
title: "CtrfReportOptions"
description: "Options for rendering CTRF reports (upstream's CtrfReportOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "CtrfReportOptions"
  hidden: true
---

<a id="E2E_Reports_CtrfReportOptions"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CtrfReportOptions : IEquatable<CtrfReportOptions>
```


Options for rendering CTRF reports (upstream's `CtrfReportOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CtrfReportOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/CtrfReport.cs)

## Properties

<a id="E2E_Reports_CtrfReportOptions_ArtifactsDir_"></a>
<a id="E2E_Reports_CtrfReportOptions_ArtifactsDir"></a>

### ArtifactsDir


```csharp
public string? ArtifactsDir { get; init; }
```


Where artifact files are, relative to the project root (or `$CI_PROJECT_DIR`). Without it, an artifact that has only a local file is left
out of the attachments, since the file's path would mean nothing to a reader.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_CtrfReportOptions_Redact_"></a>
<a id="E2E_Reports_CtrfReportOptions_Redact"></a>

### Redact


```csharp
public Func<string, string>? Redact { get; init; }
```


The run's redaction ([Redact](/api/E2E.Reports/FinishedRun/#E2E_Reports_FinishedRun_Redact)), applied a second time to every text the file copies from the report, before and after
terminal controls are replaced, since the file is made to be sent to other services. A local link it would change is left out rather than broken.

**Value:** [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
