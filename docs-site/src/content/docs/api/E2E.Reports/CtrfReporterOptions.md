---
title: "CtrfReporterOptions"
description: "Options of the built-in ctrf reporter (upstream's CtrfReporterOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "CtrfReporterOptions"
  hidden: true
---

<a id="E2E_Reports_CtrfReporterOptions"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record CtrfReporterOptions : IEquatable<CtrfReporterOptions>
```


Options of the built-in `ctrf` reporter (upstream's `CtrfReporterOptions`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CtrfReporterOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/CtrfReporter.cs)

## Properties

<a id="E2E_Reports_CtrfReporterOptions_OutputFile_"></a>
<a id="E2E_Reports_CtrfReporterOptions_OutputFile"></a>

### OutputFile


```csharp
public string? OutputFile { get; init; }
```


Where the JSON goes, from the project root; `ctrf.json` in the output directory by default.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
